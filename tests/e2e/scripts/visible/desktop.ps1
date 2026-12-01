<#
  Desktop helper of the visible browser mode of the end-to-end suite (see tests\e2e\README.md, "Watching the browser"). Windows PowerShell 5.1
  compatible; console output is ASCII-only JSON or short German lines.

  -Action monitor               which monitor the browser windows get: the one in E2E_MONITOR (a device name such as \\.\DISPLAY2) when it exists
                                and is not the primary monitor, else the largest landscape monitor that is not the primary one (the largest other one when none
                                is landscape). Exits with 3 when there is no monitor besides the primary one: then nothing may ever open.
  -Action foreground            the window that has the focus (read-only)
  -Action windows -ProcessId N  the visible top-level windows of process N and its children: style bits, monitor, taskbar button (read-only)
  -Action start -CommandLine C -Directory D
                                starts a process through WMI (Win32_Process.Create) and prints its pid: the new process is a child of the WMI host, not of the
                                caller, so it does not hold the caller's right to take the foreground
  -Action agent                 the watcher of a run (see below); runs until the stop file exists

  The agent has two jobs and one message loop:
    1. Foreground guard (read-only): logs every change of the foreground window; a change to a window of the run's own processes (the browser
       tree and the stack processes listed in -RootsFile) is a violation: it is written to the state file and the stop file is created, which
       makes the runner end the whole run. Reading the foreground never activates anything.
    2. Window tamer: every visible top-level window of the browser tree gets WS_EX_NOACTIVATE (a click never activates it) and WS_EX_TOOLWINDOW
       (no taskbar button) and is placed at the top-left corner of the chosen monitor (never larger than the monitor), always with
       SWP_NOACTIVATE. Nothing here calls SetForegroundWindow, SetActiveWindow, SetFocus or ShowWindow with an activating flag.
  All coordinates are physical pixels (the helper is per-monitor DPI aware).
#>
param(
    [Parameter(Mandatory = $true)][ValidateSet('monitor', 'foreground', 'windows', 'agent', 'start')][string]$Action,
    [int]$ProcessId = 0,
    # start
    [string]$CommandLine = '',
    [string]$Directory = '',
    [string]$Named = '',
    # agent: files and layout
    [string]$StateFile = '',
    [string]$LogFile = '',
    [string]$StopFile = '',
    [string]$RootsFile = '',
    [int]$Cols = 1,
    [int]$Rows = 1,
    # agent: the guard ends when this process (the runner) is gone, so it never outlives a crashed run
    [int]$RunnerPid = 0,
    [int]$Seconds = 7200
)

$ErrorActionPreference = 'Stop'

$source = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static class E2eDesktop
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);
    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int x; public int y; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX { public int Size; public RECT Monitor; public RECT Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32 { public uint Size; public uint Usage; public uint ProcessId; public IntPtr DefaultHeapId; public uint ModuleId; public uint Threads; public uint ParentProcessId; public int PriClassBase; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile; }

    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG msg, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern uint MsgWaitForMultipleObjects(uint count, IntPtr[] handles, bool all, uint ms, uint mask);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32First(IntPtr snapshot, ref PROCESSENTRY32 entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool Process32Next(IntPtr snapshot, ref PROCESSENTRY32 entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    private const int GwlExStyle = -20;
    private const long WsExNoActivate = 0x08000000L, WsExToolWindow = 0x00000080L, WsExAppWindow = 0x00040000L;
    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010, SwpFrameChanged = 0x0020, SwpAsyncWindowPos = 0x4000;
    private const uint EventSystemForeground = 0x0003, EventObjectCreate = 0x8000, EventObjectShow = 0x8002, EventObjectLocationChange = 0x800B;
    private const int GwlStyle = -16;
    private const long WsCaption = 0x00C00000L;
    private const uint WineventOutOfContext = 0x0000, WineventSkipOwnProcess = 0x0002;
    private const int SwHide = 0, SwShowNa = 8;

    // ── Monitors ─────────────────────────────────────────────────────────────────────────────────────────────────────

    public class Mon { public double Scale = 1.0; public string Device; public bool Primary; public int X, Y, W, H, WorkX, WorkY, WorkW, WorkH; }

    public static void SetAware() { SetProcessDpiAwarenessContext(new IntPtr(-4)); } // per-monitor v2

    public static List<Mon> Monitors()
    {
        var list = new List<Mon>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate (IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data)
        {
            var info = new MONITORINFOEX();
            info.Size = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (GetMonitorInfo(monitor, ref info))
            {
                var m = new Mon();
                m.Device = info.Device; m.Primary = (info.Flags & 1) != 0;
                m.X = info.Monitor.Left; m.Y = info.Monitor.Top; m.W = info.Monitor.Right - info.Monitor.Left; m.H = info.Monitor.Bottom - info.Monitor.Top;
                m.WorkX = info.Work.Left; m.WorkY = info.Work.Top; m.WorkW = info.Work.Right - info.Work.Left; m.WorkH = info.Work.Bottom - info.Work.Top;
                uint dx, dy;
                if (GetDpiForMonitor(monitor, 0, out dx, out dy) == 0 && dx > 0) m.Scale = dx / 96.0;
                list.Add(m);
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// The monitor for the browser windows; null with a reason when there is none (only the primary monitor). Never the primary monitor.
    public static Mon Pick(string named, out string note)
    {
        note = null;
        var all = Monitors();
        var others = all.FindAll(delegate (Mon m) { return !m.Primary; });
        if (others.Count == 0) return null;
        Mon auto = null;
        var landscape = others.FindAll(delegate (Mon m) { return m.WorkW > m.WorkH; });
        var pool = landscape.Count > 0 ? landscape : others;
        foreach (var m in pool) if (auto == null || (long)m.WorkW * m.WorkH > (long)auto.WorkW * auto.WorkH) auto = m;
        if (!string.IsNullOrEmpty(named))
        {
            Mon found = all.Find(delegate (Mon m) { return string.Equals(m.Device, named, StringComparison.OrdinalIgnoreCase); });
            if (found == null) note = "E2E_MONITOR names a monitor that does not exist; the automatic choice is used";
            else if (found.Primary) note = "E2E_MONITOR names the primary monitor, which is never used; the automatic choice is used";
            else return found;
        }
        return auto;
    }

    public static string MonitorJson(string named)
    {
        string note;
        var m = Pick(named, out note);
        if (m == null) return null;
        return "{\"device\":\"" + m.Device.Replace("\\", "\\\\") + "\",\"x\":" + m.WorkX + ",\"y\":" + m.WorkY + ",\"width\":" + m.WorkW + ",\"height\":" + m.WorkH + ",\"scale\":" + m.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture) +
               ",\"note\":" + (note == null ? "null" : "\"" + note + "\"") + "}";
    }

    // ── Windows ──────────────────────────────────────────────────────────────────────────────────────────────────────

    private static long ExStyle(IntPtr hwnd) { return GetWindowLongPtr(hwnd, GwlExStyle).ToInt64(); }
    private static string Text(IntPtr hwnd) { var sb = new StringBuilder(256); GetWindowText(hwnd, sb, sb.Capacity); return sb.ToString(); }
    private static string ClassOf(IntPtr hwnd) { var sb = new StringBuilder(128); GetClassName(hwnd, sb, sb.Capacity); return sb.ToString(); }
    private static string Ascii(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text ?? string.Empty)
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c >= 0x20 && c <= 0x7E) sb.Append(c);
            else sb.Append('?');
        }
        return sb.ToString();
    }

    public static string ForegroundJson()
    {
        var hwnd = GetForegroundWindow();
        uint pid = 0;
        if (hwnd != IntPtr.Zero) GetWindowThreadProcessId(hwnd, out pid);
        return "{\"hwnd\":\"" + hwnd.ToInt64() + "\",\"pid\":" + pid + ",\"className\":\"" + (hwnd == IntPtr.Zero ? "" : Ascii(ClassOf(hwnd))) + "\",\"title\":\"" + (hwnd == IntPtr.Zero ? "" : Ascii(Text(hwnd))) + "\"}";
    }

    /// pid -> parent pid of every process (one snapshot).
    private static Dictionary<uint, uint> ParentMap()
    {
        var map = new Dictionary<uint, uint>();
        IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return map;
        var entry = new PROCESSENTRY32();
        entry.Size = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
        if (Process32First(snapshot, ref entry))
        {
            do { map[entry.ProcessId] = entry.ParentProcessId; } while (Process32Next(snapshot, ref entry));
        }
        CloseHandle(snapshot);
        return map;
    }

    /// The roots and every process below them.
    private static HashSet<uint> Tree(IEnumerable<uint> roots)
    {
        var map = ParentMap();
        var tree = new HashSet<uint>(roots);
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var pair in map) if (!tree.Contains(pair.Key) && tree.Contains(pair.Value) && pair.Key != pair.Value) { tree.Add(pair.Key); grew = true; }
        }
        return tree;
    }

    private static List<IntPtr> VisibleTopLevel(HashSet<uint> pids)
    {
        var found = new List<IntPtr>();
        EnumWindows(delegate (IntPtr hwnd, IntPtr lParam)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pids.Contains(pid) && IsWindowVisible(hwnd)) found.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool OnPrimary(IntPtr hwnd)
    {
        var info = new MONITORINFOEX();
        info.Size = Marshal.SizeOf(typeof(MONITORINFOEX));
        IntPtr monitor = MonitorFromWindow(hwnd, 2);
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) && (info.Flags & 1) != 0;
    }

    private static string Bool(bool value) { return value ? "true" : "false"; }

    public static string WindowsJson(uint rootPid)
    {
        var items = new List<string>();
        foreach (var hwnd in VisibleTopLevel(Tree(new uint[] { rootPid })))
        {
            long style = ExStyle(hwnd);
            bool owner = GetWindow(hwnd, 4) != IntPtr.Zero;
            RECT r; GetWindowRect(hwnd, out r);
            bool taskbar = (style & WsExAppWindow) != 0 || (!owner && (style & WsExToolWindow) == 0);
            items.Add("{\"hwnd\":\"" + hwnd.ToInt64() + "\",\"className\":\"" + Ascii(ClassOf(hwnd)) + "\",\"noActivate\":" + Bool((style & WsExNoActivate) != 0) +
                ",\"taskbarButton\":" + Bool(taskbar) + ",\"minimized\":" + Bool(IsIconic(hwnd)) + ",\"onPrimaryMonitor\":" + Bool(OnPrimary(hwnd)) +
                ",\"left\":" + r.Left + ",\"top\":" + r.Top + ",\"right\":" + r.Right + ",\"bottom\":" + r.Bottom + "}");
        }
        return "[" + string.Join(",", items.ToArray()) + "]";
    }

    // ── The agent ────────────────────────────────────────────────────────────────────────────────────────────────────

    private static StreamWriter log;
    private static string stateFile, stopFile, rootsFile;
    private static HashSet<uint> runTree = new HashSet<uint>();   // browser tree plus stack processes: a foreground window of these is a violation
    private static HashSet<uint> browserTree = new HashSet<uint>(); // windows of these are tamed
    private static List<uint> browserRoots = new List<uint>();
    private static List<uint> stackRoots = new List<uint>();
    private static DateTime rootsStamp = DateTime.MinValue;
    private static IntPtr lastForeground = new IntPtr(-1);
    private static long foregroundChanges, ownChanges;
    private static string violation = null;
    private static IntPtr currentHwnd = IntPtr.Zero; private static uint currentPid = 0; private static string currentClass = "", currentTitle = "";
    private static Mon target;
    private static int slots, cols, rows;
    private static readonly Dictionary<uint, int> slotOf = new Dictionary<uint, int>();   // browser process -> tile
    private static readonly HashSet<IntPtr> seen = new HashSet<IntPtr>();
    private static long tamed, onPrimaryAtFirstSight, placedCount, preTamed, frames;
    // The audit: browser frames whose style was READ back as unactivatable and without taskbar button, and frames that are not (right now)
    private static readonly HashSet<IntPtr> confirmed = new HashSet<IntPtr>();
    private static int unsafeFrames;
    private static DateTime unsafeSince = DateTime.MinValue;
    private static string lastTamedInfo = "";
    private static WinEventProc keepAlive;

    private static void Log(string line)
    {
        log.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + line);
        log.Flush();
    }

    private static string Name(uint pid)
    {
        try { return Process.GetProcessById((int)pid).ProcessName; } catch (Exception) { return "?"; }
    }

    private static void WriteState()
    {
        string json = "{\"heartbeat\":" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ",\"hwnd\":\"" + currentHwnd.ToInt64() + "\",\"pid\":" + currentPid +
            ",\"className\":\"" + Ascii(currentClass) + "\",\"title\":\"" + Ascii(currentTitle) + "\",\"changes\":" + foregroundChanges + ",\"ownChanges\":" + ownChanges +
            ",\"violation\":" + (violation == null ? "null" : "\"" + Ascii(violation) + "\"") + ",\"frames\":" + frames + ",\"protectedFrames\":" + confirmed.Count + ",\"unsafeFrames\":" + unsafeFrames + ",\"preTamed\":" + preTamed + ",\"tamed\":" + tamed + ",\"firstSightOnPrimary\":" + onPrimaryAtFirstSight +
            ",\"placements\":" + placedCount + ",\"slots\":" + slotOf.Count + "}";
        string temp = stateFile + ".tmp";
        File.WriteAllText(temp, json);
        // replaced in one step, so a reader never sees a missing or half-written file
        if (File.Exists(stateFile)) File.Replace(temp, stateFile, null); else File.Move(temp, stateFile);
    }

    private static void ReadRoots()
    {
        try
        {
            if (!File.Exists(rootsFile)) return;
            var stamp = File.GetLastWriteTimeUtc(rootsFile);
            if (stamp == rootsStamp) return;
            rootsStamp = stamp;
            string text = File.ReadAllText(rootsFile).Trim();
            // two lines: "browser <pid> <pid>" and "stack <pid> <pid>"
            browserRoots.Clear(); stackRoots.Clear();
            foreach (var line in text.Split('\n'))
            {
                var parts = line.Trim().Split(' ');
                if (parts.Length < 2) continue;
                for (int i = 1; i < parts.Length; i++)
                {
                    uint pid;
                    if (!uint.TryParse(parts[i], out pid)) continue;
                    if (parts[0] == "browser") browserRoots.Add(pid); else if (parts[0] == "stack") stackRoots.Add(pid);
                }
            }
            Log("Wurzelprozesse gelesen: Browser [" + string.Join(",", browserRoots.ConvertAll<string>(delegate (uint p) { return p.ToString(); }).ToArray()) + "], Stack [" +
                string.Join(",", stackRoots.ConvertAll<string>(delegate (uint p) { return p.ToString(); }).ToArray()) + "]");
        }
        catch (Exception e) { Log("Wurzeldatei nicht lesbar: " + e.Message); }
    }

    private static void RefreshTrees()
    {
        browserTree = Tree(browserRoots);
        var all = new List<uint>(browserRoots);
        all.AddRange(stackRoots);
        runTree = Tree(all);
    }

    private static void CheckForeground(string source)
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == lastForeground) return;
        lastForeground = hwnd;
        uint pid = 0;
        if (hwnd != IntPtr.Zero) GetWindowThreadProcessId(hwnd, out pid);
        currentHwnd = hwnd; currentPid = pid;
        currentClass = hwnd == IntPtr.Zero ? "" : ClassOf(hwnd);
        currentTitle = hwnd == IntPtr.Zero ? "" : Text(hwnd);
        foregroundChanges++;
        // a window can belong to a process that started a moment ago and is not in the cached tree yet
        bool own = pid != 0 && (runTree.Contains(pid) || Tree(browserRoots.Count + stackRoots.Count == 0 ? new List<uint>() : MergeRoots()).Contains(pid));
        Log((own ? "VERSTOSS " : "") + "VORDERGRUND (" + source + "): " + Name(pid) + " PID " + pid + " hwnd 0x" + hwnd.ToInt64().ToString("X") + " Klasse \"" + currentClass + "\" Titel \"" + currentTitle + "\"");
        if (own)
        {
            ownChanges++;
            if (violation == null)
            {
                violation = "the foreground window changed to a window of the test run: " + Name(pid) + " (pid " + pid + ", class " + currentClass + ")";
                File.WriteAllText(stopFile, violation);
            }
        }
        WriteState();
    }

    private static List<uint> MergeRoots() { var l = new List<uint>(browserRoots); l.AddRange(stackRoots); return l; }

    // The tile of slot i on the target monitor: the grid (columns x rows) is decided by the runner, which also chose the scale factor so that a window fits its tile.
    private static void TileRect(int slot, out int x, out int y, out int w, out int h)
    {
        int cellW = target.WorkW / cols, cellH = target.WorkH / rows;
        int index = slot % (cols * rows);
        x = target.WorkX + (index % cols) * cellW;
        y = target.WorkY + (index / cols) * cellH;
        w = cellW; h = cellH;
    }

    private static int SlotFor(uint pid)
    {
        int slot;
        if (slotOf.TryGetValue(pid, out slot)) return slot;
        // a free tile: the lowest number no living browser process holds
        var living = new HashSet<uint>(browserTree);
        var gone = new List<uint>();
        foreach (var pair in slotOf) if (!living.Contains(pair.Key)) gone.Add(pair.Key);
        foreach (var pid2 in gone) slotOf.Remove(pid2);
        var used = new HashSet<int>(slotOf.Values);
        slot = 0;
        while (used.Contains(slot)) slot++;
        slotOf[pid] = slot;
        return slot;
    }

    private static void Tame(IntPtr hwnd)
    {
        uint pid;
        GetWindowThreadProcessId(hwnd, out pid);
        RECT r; GetWindowRect(hwnd, out r);
        // only real browser frames: popups, tooltips and helper windows are small or already tool windows
        if (r.Right - r.Left < 200 || r.Bottom - r.Top < 150 || GetWindow(hwnd, 4) != IntPtr.Zero || IsIconic(hwnd)) return;
        if ((GetWindowLongPtr(hwnd, GwlStyle).ToInt64() & WsCaption) != WsCaption) return;
        if (!ClassOf(hwnd).StartsWith("Chrome_WidgetWin")) return;

        bool firstSight = seen.Add(hwnd);
        if (firstSight) frames++;
        if (firstSight && OnPrimary(hwnd)) { onPrimaryAtFirstSight++; Log("ACHTUNG: Fenster 0x" + hwnd.ToInt64().ToString("X") + " (PID " + pid + ") wurde zuerst auf dem Hauptbildschirm gesehen: " + r.Left + "," + r.Top + " " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top)); }

        long style = ExStyle(hwnd);
        long want = (style | WsExNoActivate | WsExToolWindow) & ~WsExAppWindow;
        bool styleChanged = want != style;
        if (styleChanged)
        {
            SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(want));
            // the taskbar learns about a changed button only when the window is hidden and shown again; SW_SHOWNA never activates
            ShowWindow(hwnd, SwHide);
            ShowWindow(hwnd, SwShowNa);
            tamed++;
            Log("Fenster 0x" + hwnd.ToInt64().ToString("X") + " (PID " + pid + ") ohne Aktivierung und ohne Taskleistenknopf: Stil 0x" + style.ToString("X8") + " -> 0x" + want.ToString("X8"));
        }

        // The size is whatever the browser asks for (viewport plus frame); the tile only moves and, when the tile is smaller, clips it.
        // The window is moved by its top-left corner and never made larger than its tile, so it stays inside the chosen monitor.
        int slot = SlotFor(pid);
        int x, y, w, h;
        TileRect(slot, out x, out y, out w, out h);
        int curW = r.Right - r.Left, curH = r.Bottom - r.Top;
        int newW = Math.Min(curW, w), newH = Math.Min(curH, h);
        if (r.Left != x || r.Top != y || curW != newW || curH != newH)
        {
            SetWindowPos(hwnd, IntPtr.Zero, x, y, newW, newH, SwpNoZOrder | SwpNoActivate | SwpAsyncWindowPos);
            placedCount++;
            string info = "tile " + slot + " at " + x + "," + y + " " + newW + "x" + newH;
            if (info != lastTamedInfo) { Log("Fenster 0x" + hwnd.ToInt64().ToString("X") + " -> " + info + " (war " + r.Left + "," + r.Top + " " + curW + "x" + curH + ")"); lastTamedInfo = info; }
        }
    }

    private static DateTime runnerChecked = DateTime.MinValue; private static bool runnerUp = true;
    private static bool RunnerAlive(int pid)
    {
        if ((DateTime.Now - runnerChecked).TotalMilliseconds < 1000) return runnerUp;
        runnerChecked = DateTime.Now;
        try { Process.GetProcessById(pid); runnerUp = true; } catch (Exception) { runnerUp = false; }
        return runnerUp;
    }

    // A browser frame that was just created and is not visible yet: no taskbar button and no activation from its very first moment, and already at
    // its tile, so it never appears anywhere else. Popups, menus and tooltips (no caption, owned, or tool windows) are left alone.
    private static void PreTame(IntPtr hwnd)
    {
        if (!ClassOf(hwnd).StartsWith("Chrome_WidgetWin") || GetWindow(hwnd, 4) != IntPtr.Zero || IsWindowVisible(hwnd)) return;
        long style = GetWindowLongPtr(hwnd, GwlStyle).ToInt64();
        long ex = ExStyle(hwnd);
        if ((style & WsCaption) != WsCaption || (ex & WsExToolWindow) != 0) return;
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr((ex | WsExNoActivate | WsExToolWindow) & ~WsExAppWindow));
        int x, y, w, h;
        TileRect(SlotFor(WindowPid(hwnd)), out x, out y, out w, out h);
        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpAsyncWindowPos);
        preTamed++;
        Log("Fenster 0x" + hwnd.ToInt64().ToString("X") + " vor dem Anzeigen vorbereitet (Kachel bei " + x + "," + y + ")");
    }

    private static uint WindowPid(IntPtr hwnd) { uint pid; GetWindowThreadProcessId(hwnd, out pid); return pid; }

    // Does not trust the work of Tame/PreTame: reads the style of every visible browser frame back. A frame that can be activated or has a taskbar button
    // and stays so for more than half a second is a violation: the stop file ends the run before a click, a key or the user's own switching could give it
    // the focus. Counts the confirmed frames, so the report says how many windows were really made safe.
    private static void Audit()
    {
        int bad = 0;
        int before = confirmed.Count;
        foreach (var hwnd in VisibleTopLevel(browserTree))
        {
            RECT r; GetWindowRect(hwnd, out r);
            if (r.Right - r.Left < 200 || r.Bottom - r.Top < 150 || GetWindow(hwnd, 4) != IntPtr.Zero || IsIconic(hwnd)) continue;
            if ((GetWindowLongPtr(hwnd, GwlStyle).ToInt64() & WsCaption) != WsCaption || !ClassOf(hwnd).StartsWith("Chrome_WidgetWin")) continue;
            long ex = ExStyle(hwnd);
            bool ok = (ex & WsExNoActivate) != 0 && (ex & WsExToolWindow) != 0 && (ex & WsExAppWindow) == 0;
            if (ok) confirmed.Add(hwnd); else bad++;
        }
        bool changed = bad != unsafeFrames || confirmed.Count != before;
        unsafeFrames = bad;
        if (bad == 0) unsafeSince = DateTime.MinValue;
        else if (unsafeSince == DateTime.MinValue) unsafeSince = DateTime.Now;
        else if ((DateTime.Now - unsafeSince).TotalMilliseconds > 600 && violation == null)
        {
            violation = "a browser window of the run can be activated or has a taskbar button (" + bad + " window(s) without WS_EX_NOACTIVATE / WS_EX_TOOLWINDOW)";
            File.WriteAllText(stopFile, violation);
            Log("VERSTOSS: " + violation);
            changed = true;
        }
        if (changed) WriteState();
    }

    private static void TameAll()
    {
        if (browserTree.Count == 0) return;
        foreach (var hwnd in VisibleTopLevel(browserTree)) Tame(hwnd);
    }

    private static void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            if (ev == EventSystemForeground) { CheckForeground("Hook"); return; }
            // a window of the browser appears or moves/resizes (Playwright resizes it to the viewport right after it shows): put it back at once
            if (idObject != 0 || hwnd == IntPtr.Zero) return;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (ev == EventObjectCreate)
            {
                if (browserTree.Contains(pid) && GetAncestor(hwnd, 2) == hwnd) PreTame(hwnd);
                return;
            }
            if (!browserTree.Contains(pid) && ev == EventObjectShow) { RefreshTrees(); }
            if (browserTree.Contains(pid) && IsWindowVisible(hwnd) && GetAncestor(hwnd, 2) == hwnd) Tame(hwnd);
        }
        catch (Exception e) { Log("Fehler im Hook: " + e.Message); }
    }

    public static int Run(string state, string logPath, string stop, string roots, string named, int columns, int rowCount, int seconds, int runnerPid)
    {
        SetAware();
        stateFile = state; stopFile = stop; rootsFile = roots; cols = Math.Max(1, columns); rows = Math.Max(1, rowCount); slots = cols * rows;
        string note;
        target = Pick(named, out note);
        log = new StreamWriter(logPath, true, new UTF8Encoding(false));
        if (target == null) { Log("Kein zweiter Bildschirm: Abbruch"); return 3; }
        Log("Waechter gestartet (PID " + Process.GetCurrentProcess().Id + "), Bildschirm " + target.Device + " " + target.WorkW + "x" + target.WorkH + " bei " + target.WorkX + "," + target.WorkY + ", " + cols + "x" + rows + " Kacheln" + (note == null ? "" : ", Hinweis: " + note));
        keepAlive = OnEvent;
        IntPtr h1 = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, keepAlive, 0, 0, WineventOutOfContext | WineventSkipOwnProcess);
        IntPtr h2 = SetWinEventHook(EventObjectShow, EventObjectShow, IntPtr.Zero, keepAlive, 0, 0, WineventOutOfContext | WineventSkipOwnProcess);
        IntPtr h4 = SetWinEventHook(EventObjectCreate, EventObjectCreate, IntPtr.Zero, keepAlive, 0, 0, WineventOutOfContext | WineventSkipOwnProcess);
        IntPtr h3 = SetWinEventHook(EventObjectLocationChange, EventObjectLocationChange, IntPtr.Zero, keepAlive, 0, 0, WineventOutOfContext | WineventSkipOwnProcess);
        Log("Hooks " + (h1 != IntPtr.Zero && h2 != IntPtr.Zero && h3 != IntPtr.Zero && h4 != IntPtr.Zero ? "aktiv" : "FEHLGESCHLAGEN"));
        CheckForeground("Start");
        var end = DateTime.Now.AddSeconds(seconds);
        MSG msg;
        int tick = 0;
        while (DateTime.Now < end && !File.Exists(stopFile) && (runnerPid <= 0 || RunnerAlive(runnerPid)))
        {
            MsgWaitForMultipleObjects(0, null, false, 25, 0x04FF);
            while (PeekMessage(out msg, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref msg); DispatchMessage(ref msg); }
            CheckForeground("Abfrage");
            ReadRoots();
            if (tick % 4 == 0) { RefreshTrees(); TameAll(); Audit(); }
            if (tick % 8 == 0) WriteState();
            tick++;
        }
        UnhookWinEvent(h1); UnhookWinEvent(h2); UnhookWinEvent(h3); UnhookWinEvent(h4);
        WriteState();
        Log("Waechter beendet: " + foregroundChanges + " Vordergrundwechsel, davon " + ownChanges + " durch den Testlauf, " + tamed + " Fenster gezaehmt, " + onPrimaryAtFirstSight + " zuerst auf dem Hauptbildschirm gesehen");
        log.Dispose();
        return 0;
    }
}
'@

if ($Action -eq 'start') {
    # No console at all (DETACHED_PROCESS; WMI refuses CREATE_NO_WINDOW) and a hidden show state: a console window of the new process would be a window of its own that could
    # come to the front; the default terminal application of Windows 11 would even open a full terminal window for it
    $startup = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{ ShowWindow = [uint16]0; CreateFlags = [uint32]0x00000008 }
    $created = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $CommandLine; CurrentDirectory = $Directory; ProcessStartupInformation = $startup }
    if ($created.ReturnValue -ne 0) { [Console]::Error.WriteLine('Win32_Process.Create ist fehlgeschlagen, Code ' + $created.ReturnValue); exit 4 }
    Write-Output $created.ProcessId
    exit 0
}

Add-Type -TypeDefinition $source
[E2eDesktop]::SetAware()

switch ($Action) {
    'monitor' {
        $json = [E2eDesktop]::MonitorJson($Named)
        if ($null -eq $json) {
            [Console]::Error.WriteLine('Es ist nur ein Bildschirm angeschlossen: der sichtbare Browser wuerde auf dem Hauptbildschirm oeffnen. Es wird nichts gestartet.')
            exit 3
        }
        Write-Output $json
    }
    'foreground' { Write-Output ([E2eDesktop]::ForegroundJson()) }
    'windows' { Write-Output ([E2eDesktop]::WindowsJson([uint32]$ProcessId)) }
    'agent' {
        foreach ($required in @('StateFile', 'LogFile', 'StopFile', 'RootsFile')) {
            if (-not (Get-Variable $required -ValueOnly)) { throw "-$required fehlt." }
        }
        $code = [E2eDesktop]::Run($StateFile, $LogFile, $StopFile, $RootsFile, $Named, $Cols, $Rows, $Seconds, $RunnerPid)
        exit $code
    }
}
