using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Klarix.Updater.Infrastructure;

// Opening a file that another process may have swapped for something else (the folder /update is shared with
// the app, so a compromised app can plant a FIFO, a link or a foreign file under any name between "look" and
// "open"). Linux only; every other platform (a Windows development build) keeps the plain checks of
// LocalFileSystem.
//
//   open(O_RDONLY | O_NONBLOCK | O_NOFOLLOW | O_CLOEXEC)  never waits for a writer (a FIFO opens at once),
//                                                         never follows a link that appeared in the meantime;
//   fstat on the OPENED handle                            what is judged is the file that is really read,
//                                                         not the name that may point elsewhere by now.
//
// Flag values and the layout of "struct stat" are those of the Linux kernel for x86-64 and aarch64, the two
// platforms the updater image is built for (linux-musl-x64, linux-musl-arm64); on any other architecture
// IsSupported is false and the caller falls back to the plain checks.
internal static class UnixFile
{
    private const int ReadOnly = 0;
    private const int NonBlock = 0x800;        // O_NONBLOCK (04000), same on x86-64 and aarch64
    private const int CloseOnExec = 0x80000;   // O_CLOEXEC  (02000000), same on both
    private const int ENOENT = 2;
    private const int ELOOP = 40;
    private const int ENOTDIR = 20;
    private const uint TypeMask = 0xF000;      // S_IFMT
    private const uint RegularFile = 0x8000;   // S_IFREG

    public static bool IsSupported =>
        OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64;

    // O_NOFOLLOW (x86-64: 0400000, aarch64: 0100000).
    private static int NoFollow => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? 0x8000 : 0x20000;

    // What the handle really is: the type bits, the owner and the size, read from the open file.
    public readonly record struct Facts(bool IsRegular, uint OwnerUid, long Length);

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int Open(byte[] pathUtf8Terminated, int flags);

    [DllImport("libc", EntryPoint = "fstat", SetLastError = true)]
    private static extern int FStat(int fd, byte[] buffer);

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUid();

    public static uint EffectiveUid => GetEffectiveUid();

    // Throws FileNotFoundException (missing), SymlinkRefusedException (the name is a link now) or IOException.
    public static SafeFileHandle OpenNonBlocking(string path)
    {
        var bytes = new byte[System.Text.Encoding.UTF8.GetByteCount(path) + 1];
        System.Text.Encoding.UTF8.GetBytes(path, 0, path.Length, bytes, 0);
        var fd = Open(bytes, ReadOnly | NonBlock | NoFollow | CloseOnExec);
        if (fd >= 0) return new SafeFileHandle((IntPtr)fd, ownsHandle: true);
        var errno = Marshal.GetLastPInvokeError();
        throw errno switch
        {
            ENOENT or ENOTDIR => new FileNotFoundException("File not found: " + Path.GetFileName(path)),
            ELOOP => new SymlinkRefusedException(path),
            _ => new IOException("The file cannot be opened (error " + errno.ToString(System.Globalization.CultureInfo.InvariantCulture) + "): " + Path.GetFileName(path)),
        };
    }

    public static Facts Stat(SafeFileHandle handle)
    {
        var buffer = new byte[256];
        var fd = (int)handle.DangerousGetHandle();
        if (FStat(fd, buffer) != 0)
            throw new IOException("The opened file cannot be examined (error " + Marshal.GetLastPInvokeError().ToString(System.Globalization.CultureInfo.InvariantCulture) + ").");
        // struct stat: x86-64 has st_nlink (8 bytes) before st_mode; aarch64 and the generic layout have st_mode right
        // after st_ino. st_size is at offset 48 in both.
        var arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
        var mode = BitConverter.ToUInt32(buffer, arm ? 16 : 24);
        var uid = BitConverter.ToUInt32(buffer, arm ? 24 : 28);
        var size = BitConverter.ToInt64(buffer, 48);
        return new Facts((mode & TypeMask) == RegularFile, uid, size);
    }
}
