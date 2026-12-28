<#
  Win32 helper of the desktop end-to-end suite (tests\e2e-desktop). Windows PowerShell 5.1 compatible; it never activates or moves a window and
  only the actions restore and close change one; output is ASCII-only JSON.

  -Action monitors
      Prints the monitors as JSON: [{device, primary, left, top, right, bottom}] in physical pixels, and "chosen": the monitor the program's
      window must use (E2E_MONITOR when it exists and is not the primary one, else the largest landscape monitor that is not the primary
      one, else the largest other one). Exit code 3 when there is no monitor besides the primary one: then nothing may ever open.

  -Action restore -Hwnd 0x...
      Shows a minimised window again in its last size and position WITHOUT activating it (ShowWindow SW_SHOWNOACTIVATE),
      which is what a click on its taskbar button does for a person; the test windows have no taskbar button, so the suite does it.

  -Action texts -Hwnd 0x...
      Prints the texts of all controls inside a window of the program as a JSON list (the program's own dialogs are no web pages).

  -Action close -Hwnd 0x...
      Asks a window of the program to close (WM_CLOSE), like its close button; nothing is activated or clicked.

  -Action watch -StateFile S -LogFile L -RootsFile R -StopFile X
      Runs until the stop file exists. Every 20 ms it reads the foreground window; every change is appended to the log file as one JSON line
      {"t":<ms since epoch>,"hwnd":"0x..","pid":N,"exe":"..","title":"..","own":true|false}. "own" means: the window belongs to the program's
      process tree (the PIDs in the roots file, written by the suite, plus every process whose parent is a live member of the tree, which covers msedgewebview2.exe). Every 100 ms it
      writes the state file (atomically): {"t":..,"foreground":{..},"windows":[..]} where "windows" holds the top-level windows of the
      process tree (hwnd, pid, exe, class, title, visible, iconic, zoomed, exStyle, rect, monitor device name), and "tree" lists the live
      processes of that tree ({pid, ppid, exe}).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][ValidateSet('monitors', 'watch', 'restore', 'texts', 'close')][string]$Action,
    [string]$StateFile,
    [string]$LogFile,
    [string]$RootsFile,
    [string]$StopFile,
    [string]$PreferredMonitor = '',
    [string]$Hwnd = ''
)

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class KlarixWin
{
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32
    {
        public int dwSize;
        public int cntUsage;
        public int th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public int th32ModuleID;
        public int cntThreads;
        public int th32ParentProcessID;
        public int pcPriClassBase;
        public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint msg, IntPtr w, StringBuilder l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int index);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr m, ref MONITORINFOEX info);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);

    public static void Init() { SetProcessDPIAware(); }

    // SW_SHOWNOACTIVATE (4): restores a minimised window in its last size and position, does not activate it
    public static bool RestoreNoActivate(string hwnd)
    {
        return ShowWindow(new IntPtr(Convert.ToInt64(hwnd.Replace("0x", ""), 16)), 4);
    }

    static IntPtr Handle(string hwnd) { return new IntPtr(Convert.ToInt64(hwnd.Replace("0x", ""), 16)); }

    // WM_GETTEXT with a time limit: GetWindowText does not read the controls of another process
    public static string TextsJson(string hwnd)
    {
        var texts = new List<string>();
        EnumChildWindows(Handle(hwnd), delegate(IntPtr child, IntPtr l)
        {
            var sb = new StringBuilder(32768);
            IntPtr length;
            if (SendMessageTimeoutW(child, 0x000D, new IntPtr(sb.Capacity), sb, 2, 2000, out length) != IntPtr.Zero && sb.Length > 0) texts.Add("\"" + Esc(sb.ToString()) + "\"");
            return true;
        }, IntPtr.Zero);
        return "[" + string.Join(",", texts.ToArray()) + "]";
    }

    public static bool Close(string hwnd) { return PostMessageW(Handle(hwnd), 0x0010, IntPtr.Zero, IntPtr.Zero); }

    static string Esc(string s)
    {
        if (s == null) return "";
        var sb = new StringBuilder();
        foreach (char c in s)
        {
            if (c == '"') sb.Append("\\\"");
            else if (c == '\\') sb.Append("\\\\");
            else if (c < 32 || c > 126) sb.Append("\\u" + ((int)c).ToString("x4"));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    static string Text(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetWindowTextW(h, sb, sb.Capacity);
        return sb.ToString();
    }

    static string ClassName(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetClassNameW(h, sb, sb.Capacity);
        return sb.ToString();
    }

    class Monitor { public string Device; public bool Primary; public RECT Rect; }

    static List<Monitor> Monitors()
    {
        var list = new List<Monitor>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr hdc, IntPtr r, IntPtr d)
        {
            var info = new MONITORINFOEX();
            info.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (GetMonitorInfoW(m, ref info)) list.Add(new Monitor { Device = info.szDevice, Primary = (info.dwFlags & 1) != 0, Rect = info.rcMonitor });
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static string MonitorOf(IntPtr h)
    {
        IntPtr m = MonitorFromWindow(h, 0);
        if (m == IntPtr.Zero) return "";
        var info = new MONITORINFOEX();
        info.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
        return GetMonitorInfoW(m, ref info) ? info.szDevice : "";
    }

    public static string MonitorsJson(string preferred, out int exitCode)
    {
        var list = Monitors();
        string chosen = null;
        if (!string.IsNullOrEmpty(preferred))
        {
            foreach (var m in list) if (!m.Primary && string.Equals(m.Device, preferred, StringComparison.OrdinalIgnoreCase)) chosen = m.Device;
        }
        if (chosen == null)
        {
            long best = -1; bool bestLandscape = false;
            foreach (var m in list)
            {
                if (m.Primary) continue;
                int w = m.Rect.Right - m.Rect.Left, h = m.Rect.Bottom - m.Rect.Top;
                bool landscape = w > h;
                long area = (long)w * h;
                // landscape monitors first, then the larger area; the first one in Windows' order wins a tie
                if (best < 0 || (landscape && !bestLandscape) || (landscape == bestLandscape && area > best)) { chosen = m.Device; best = area; bestLandscape = landscape; }
            }
        }
        var sb = new StringBuilder();
        sb.Append("{\"monitors\":[");
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            if (i > 0) sb.Append(",");
            sb.Append("{\"device\":\"" + Esc(m.Device) + "\",\"primary\":" + (m.Primary ? "true" : "false") + ",\"left\":" + m.Rect.Left + ",\"top\":" + m.Rect.Top + ",\"right\":" + m.Rect.Right + ",\"bottom\":" + m.Rect.Bottom + "}");
        }
        sb.Append("],\"chosen\":" + (chosen == null ? "null" : "\"" + Esc(chosen) + "\"") + "}");
        exitCode = chosen == null ? 3 : 0;
        return sb.ToString();
    }

    // pid -> parent pid and pid -> exe name of every process right now
    static void Snapshot(Dictionary<int, int> parents, Dictionary<int, string> names)
    {
        IntPtr snap = CreateToolhelp32Snapshot(2, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return;
        try
        {
            var e = new PROCESSENTRY32();
            e.dwSize = Marshal.SizeOf(typeof(PROCESSENTRY32));
            if (!Process32FirstW(snap, ref e)) return;
            do
            {
                parents[e.th32ProcessID] = e.th32ParentProcessID;
                names[e.th32ProcessID] = e.szExeFile;
            } while (Process32NextW(snap, ref e));
        }
        finally { CloseHandle(snap); }
    }

    // The program's processes are tracked from the moment they are seen: a root (the PID the suite started) joins while it is alive, a process joins when
    // its parent is a LIVE member, and a member stays until it ends. A PID that is reused later by an unrelated process never joins by number.
    static bool InTree(int pid, HashSet<int> members, Dictionary<int, int> parents)
    {
        return members.Contains(pid);
    }

    // When each live process started (FILETIME), read once per process number and dropped when the number disappears. 0 = not readable.
    static readonly Dictionary<int, long> Created = new Dictionary<int, long>();

    static long CreationTime(int pid)
    {
        long value;
        if (Created.TryGetValue(pid, out value)) return value;
        value = 0;
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h != IntPtr.Zero)
        {
            long exited, kernel, user;
            if (!GetProcessTimes(h, out value, out exited, out kernel, out user)) value = 0;
            CloseHandle(h);
        }
        Created[pid] = value;
        return value;
    }

    // The process table only knows the parent's number, and Windows reuses numbers: a process whose parent has long ended (the number now belongs to
    // somebody else) looks like that somebody's child. A real child never started before its parent.
    static bool StartedAfter(int child, int parent)
    {
        long c = CreationTime(child), p = CreationTime(parent);
        return c == 0 || p == 0 || c >= p;
    }

    // roots file: "N" = the suite started process N, "-N" = process N has ended (its number may be reused by anything)
    static void UpdateMembers(HashSet<int> members, string rootsFile, HashSet<int> ended, Dictionary<int, int> parents)
    {
        members.RemoveWhere(delegate(int p) { return !parents.ContainsKey(p); });
        var gone = new List<int>();
        foreach (var known in Created.Keys) if (!parents.ContainsKey(known)) gone.Add(known);
        foreach (var g in gone) Created.Remove(g);
        var started = new List<int>();
        try
        {
            foreach (var line in File.ReadAllLines(rootsFile))
            {
                int n;
                if (!int.TryParse(line.Trim(), out n) || n == 0) continue;
                if (n < 0) ended.Add(-n); else started.Add(n);
            }
        }
        catch (IOException) { }
        foreach (var r in started) if (!ended.Contains(r) && parents.ContainsKey(r)) members.Add(r);
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var kv in parents)
            {
                if (kv.Key != kv.Value && !members.Contains(kv.Key) && members.Contains(kv.Value) && StartedAfter(kv.Key, kv.Value)) { members.Add(kv.Key); grew = true; }
            }
        }
    }

    static string WindowJson(IntPtr h, int pid, Dictionary<int, string> names, bool own)
    {
        RECT r;
        GetWindowRect(h, out r);
        string exe;
        if (!names.TryGetValue(pid, out exe)) exe = "";
        return "{\"hwnd\":\"0x" + h.ToInt64().ToString("x") + "\",\"pid\":" + pid + ",\"exe\":\"" + Esc(exe) + "\",\"class\":\"" + Esc(ClassName(h)) +
            "\",\"title\":\"" + Esc(Text(h)) + "\",\"own\":" + (own ? "true" : "false") + ",\"visible\":" + (IsWindowVisible(h) ? "true" : "false") +
            ",\"iconic\":" + (IsIconic(h) ? "true" : "false") + ",\"zoomed\":" + (IsZoomed(h) ? "true" : "false") +
            ",\"exStyle\":" + (uint)GetWindowLongW(h, -20) + ",\"left\":" + r.Left + ",\"top\":" + r.Top + ",\"right\":" + r.Right + ",\"bottom\":" + r.Bottom +
            ",\"monitor\":\"" + Esc(MonitorOf(h)) + "\"}";
    }

    static string ForegroundJson(HashSet<int> roots, Dictionary<int, int> parents, Dictionary<int, string> names, out IntPtr handle, out bool own)
    {
        handle = GetForegroundWindow();
        own = false;
        if (handle == IntPtr.Zero) return "{\"hwnd\":\"0x0\",\"pid\":0,\"exe\":\"\",\"class\":\"\",\"title\":\"\",\"own\":false}";
        uint pid;
        GetWindowThreadProcessId(handle, out pid);
        own = InTree((int)pid, roots, parents);
        return WindowJson(handle, (int)pid, names, own);
    }

    static long NowMs() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }

    public static void Watch(string stateFile, string logFile, string rootsFile, string stopFile)
    {
        var parents = new Dictionary<int, int>();
        var names = new Dictionary<int, string>();
        var roots = new HashSet<int>();
        var ended = new HashSet<int>();
        IntPtr last = new IntPtr(-1);
        long lastState = 0, lastSnap = 0;
        string tmp = stateFile + ".tmp";
        while (!File.Exists(stopFile))
        {
            long now = NowMs();
            // The process table is only needed when the foreground changes or the state is written, but it is cheap: refresh every 100 ms
            if (now - lastSnap >= 100)
            {
                parents.Clear(); names.Clear();
                Snapshot(parents, names);
                UpdateMembers(roots, rootsFile, ended, parents);
                lastSnap = now;
            }
            IntPtr fg = GetForegroundWindow();
            if (fg != last)
            {
                // A window of a process that started after the last table: read the table again before deciding whose window it is
                uint fgPid;
                GetWindowThreadProcessId(fg, out fgPid);
                if (fg != IntPtr.Zero && !roots.Contains((int)fgPid))
                {
                    parents.Clear(); names.Clear();
                    Snapshot(parents, names);
                    UpdateMembers(roots, rootsFile, ended, parents);
                    lastSnap = now;
                }
                IntPtr h; bool own;
                string json = ForegroundJson(roots, parents, names, out h, out own);
                File.AppendAllText(logFile, "{\"t\":" + now + "," + json.Substring(1) + "\n");
                last = fg;
            }
            if (now - lastState >= 100)
            {
                IntPtr h; bool own;
                string fgJson = ForegroundJson(roots, parents, names, out h, out own);
                var wins = new List<string>();
                EnumWindows(delegate(IntPtr w, IntPtr l)
                {
                    uint pid;
                    GetWindowThreadProcessId(w, out pid);
                    if (InTree((int)pid, roots, parents)) wins.Add(WindowJson(w, (int)pid, names, true));
                    return true;
                }, IntPtr.Zero);
                var tree = new List<string>();
                foreach (var kv in names)
                {
                    if (InTree(kv.Key, roots, parents)) tree.Add("{\"pid\":" + kv.Key + ",\"ppid\":" + parents[kv.Key] + ",\"exe\":\"" + Esc(kv.Value) + "\"}");
                }
                string state = "{\"t\":" + now + ",\"foreground\":" + fgJson + ",\"windows\":[" + string.Join(",", wins.ToArray()) + "],\"tree\":[" + string.Join(",", tree.ToArray()) + "]}";
                try
                {
                    File.WriteAllText(tmp, state);
                    if (File.Exists(stateFile)) File.Delete(stateFile);
                    File.Move(tmp, stateFile);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                lastState = now;
            }
            Thread.Sleep(20);
        }
    }
}
'@

[KlarixWin]::Init()

if ($Action -eq 'monitors') {
    $code = 0
    $json = [KlarixWin]::MonitorsJson($PreferredMonitor, [ref]$code)
    Write-Output $json
    exit $code
}

if ($Action -eq 'restore') {
    if (-not $Hwnd) { throw 'restore needs -Hwnd' }
    [void][KlarixWin]::RestoreNoActivate($Hwnd)
    exit 0
}

if ($Action -eq 'texts') {
    if (-not $Hwnd) { throw 'texts needs -Hwnd' }
    Write-Output ([KlarixWin]::TextsJson($Hwnd))
    exit 0
}

if ($Action -eq 'close') {
    if (-not $Hwnd) { throw 'close needs -Hwnd' }
    if (-not [KlarixWin]::Close($Hwnd)) { throw "the window $Hwnd could not be asked to close" }
    exit 0
}

if (-not ($StateFile -and $LogFile -and $RootsFile -and $StopFile)) { throw 'watch needs -StateFile -LogFile -RootsFile -StopFile' }
[KlarixWin]::Watch($StateFile, $LogFile, $RootsFile, $StopFile)
