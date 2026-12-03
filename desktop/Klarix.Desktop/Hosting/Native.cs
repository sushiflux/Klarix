using System.Runtime.InteropServices;

namespace Klarix.Desktop.Hosting;

/// <summary>The few Windows calls the program needs besides WinForms.</summary>
internal static partial class Native
{
    private const uint AttachParentProcess = 0xFFFFFFFF;

    public const int WM_NCCALCSIZE = 0x0083;
    public const int WM_GETMINMAXINFO = 0x0024;
    public const int WM_SETICON = 0x0080;
    public const int ICON_SMALL = 0;
    public const int ICON_BIG = 1;
    public const int SM_CXICON = 11;
    public const int SM_CXSMICON = 49;
    public const int SM_CXSIZEFRAME = 32;
    public const int SM_CYSIZEFRAME = 33;
    public const int SM_CXPADDEDBORDER = 92;
    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    public const int DWMWA_BORDER_COLOR = 34;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NcCalcSizeParams
    {
        public Rect Proposed, Source, Destination;
        public nint WindowPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MinMaxInfo
    {
        public Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AllowSetForegroundWindow(int processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(nint hwnd);

    // ShowWindow command: show the window in its most recent size and position without activating it.
    internal const int SwShowNoActivate = 4;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ShowWindow(nint hwnd, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsZoomed(nint hwnd);

    [LibraryImport("user32.dll")]
    internal static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    internal static partial nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(uint processId);

    [LibraryImport("uxtheme.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int SetWindowTheme(nint hwnd, string subAppName, string? subIdList);

    [LibraryImport("dwmapi.dll")]
    internal static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int SetCurrentProcessExplicitAppUserModelID(string appId);

    /// <summary>
    /// The program is a windowed exe without a console. A command-line run (<c>--smoke</c>) attaches to the console it was started from so its
    /// result is readable there; when the output is redirected (CI, <c>Start-Process -RedirectStandardOutput</c>) nothing needs to be done.
    /// </summary>
    internal static void AttachToParentConsole()
    {
        if (Console.IsOutputRedirected || !AttachConsole(AttachParentProcess)) return;
        try
        {
            // A windowed exe starts without standard handles: write to the attached console's output device explicitly
            Console.SetOut(new StreamWriter(new FileStream("CONOUT$", FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // No console to write to: the exit code still tells the result
        }
    }

    /// <summary>The window's title bar follows dark or light (Windows 10 2004 and newer, Windows 11).</summary>
    internal static void UseDarkTitleBar(nint handle, bool dark)
    {
        var value = dark ? 1 : 0;
        if (DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) != 0)
        {
            DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref value, sizeof(int));
        }
    }
}
