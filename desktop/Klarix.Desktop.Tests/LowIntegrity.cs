using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Klarix.Desktop.Tests;

/// <summary>Runs code as the same Windows user with low integrity, the way a sandboxed process sees the files.</summary>
internal static partial class LowIntegrity
{
    private const uint MaximumAllowed = 0x02000000;
    private const int SecurityImpersonation = 2;
    private const int TokenImpersonation = 2;
    private const int TokenIntegrityLevel = 25;
    private const uint GroupIntegrity = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    private struct SidAndAttributes
    {
        public nint Sid;
        public uint Attributes;
    }

    public static T Run<T>(Func<T> action)
    {
        using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query | TokenAccessLevels.Duplicate);
        if (!DuplicateTokenEx(identity.AccessToken, MaximumAllowed, 0, SecurityImpersonation, TokenImpersonation, out var token)) throw new Win32Exception();
        using (token)
        {
            var sid = new SecurityIdentifier("S-1-16-4096");
            var bytes = new byte[sid.BinaryLength];
            sid.GetBinaryForm(bytes, 0);
            var pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var label = new SidAndAttributes { Sid = pinned.AddrOfPinnedObject(), Attributes = GroupIntegrity };
                if (!SetTokenInformation(token, TokenIntegrityLevel, ref label, Marshal.SizeOf<SidAndAttributes>() + bytes.Length)) throw new Win32Exception();
            }
            finally
            {
                pinned.Free();
            }
            return WindowsIdentity.RunImpersonated(token, action);
        }
    }

    public static bool CanRead(string file) => Allowed(() => File.ReadAllBytes(file));

    public static bool CanList(string folder) => Allowed(() => Directory.GetFileSystemEntries(folder));

    private static bool Allowed<T>(Func<T> access) => Run(() =>
    {
        try
        {
            access();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    });

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DuplicateTokenEx(SafeAccessTokenHandle token, uint access, nint attributes, int impersonationLevel, int type, out SafeAccessTokenHandle duplicate);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetTokenInformation(SafeAccessTokenHandle token, int kind, ref SidAndAttributes value, int length);
}
