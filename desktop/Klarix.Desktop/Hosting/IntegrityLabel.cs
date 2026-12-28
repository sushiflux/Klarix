using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Klarix.Desktop.Hosting;

/// <summary>
/// Windows' mandatory integrity label. Without one, Windows treats a file as "medium, no write up": a process of the same user that runs
/// with low integrity (a sandboxed browser or document viewer process) cannot change it, but it can read it. The label written here also forbids
/// reading and executing. .NET's file security classes do not know this part of a security descriptor, hence the direct Windows calls;
/// setting it needs no administrator rights, only full control of the object.
/// </summary>
internal static partial class IntegrityLabel
{
    /// <summary>What a label forbids to processes below medium integrity.</summary>
    internal enum Policy
    {
        /// <summary>Changing, reading and executing.</summary>
        NoAccess,
        /// <summary>Changing only: Windows' own default, written explicitly so a folder does not inherit a stricter one.</summary>
        NoWrite,
    }

    private const int FileObject = 1;
    private const int KernelObject = 6;
    private const uint LabelSecurityInformation = 0x10;
    private const uint SddlRevision = 1;

    /// <summary>Labels a file or folder; what lies in a folder and has no label of its own inherits it, now and later. Throws <see cref="Win32Exception"/>.</summary>
    public static void Set(string path, bool directory, Policy policy = Policy.NoAccess) =>
        WithAcl($"S:({Ace(directory, policy)})", acl => SetNamedSecurityInfo(path, FileObject, LabelSecurityInformation, 0, 0, 0, acl));

    /// <summary>Labels a named pipe through its handle, which must have been opened with the right to change the owner. Throws <see cref="Win32Exception"/>.</summary>
    public static void Set(SafeHandle pipe) =>
        WithAcl("S:(ML;;NWNR;;;ME)", acl => SetSecurityInfo(pipe, KernelObject, LabelSecurityInformation, 0, 0, 0, acl));

    /// <summary>The label of a file or folder in Windows' text form (SDDL), empty when it carries none. Throws <see cref="Win32Exception"/>.</summary>
    public static string Read(string path)
    {
        ThrowOnError(GetNamedSecurityInfo(path, FileObject, LabelSecurityInformation, 0, 0, 0, 0, out var descriptor));
        try
        {
            if (!ConvertSecurityDescriptorToStringSecurityDescriptor(descriptor, SddlRevision, LabelSecurityInformation, out var text, out _)) throw new Win32Exception();
            try { return Marshal.PtrToStringUni(text) ?? string.Empty; }
            finally { LocalFree(text); }
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    /// <summary>True when the object carries the label itself (not inherited), for a folder including the inheritance to its content.</summary>
    public static bool IsSet(string path, bool directory, Policy policy = Policy.NoAccess) =>
        Read(path).Contains($"({Ace(directory, policy)})", StringComparison.Ordinal);

    /// <summary>True when processes below medium integrity can neither read nor change the object, by its own or an inherited label.</summary>
    public static bool KeepsLowIntegrityOut(string path) => Read(path).Contains(";NWNRNX;;;ME)", StringComparison.Ordinal);

    private static string Ace(bool directory, Policy policy) =>
        $"ML;{(directory ? "OICI" : string.Empty)};{(policy == Policy.NoAccess ? "NWNRNX" : "NW")};;;ME";

    private static void WithAcl(string sddl, Func<nint, int> apply)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor(sddl, SddlRevision, out var descriptor, out _)) throw new Win32Exception();
        try
        {
            if (!GetSecurityDescriptorSacl(descriptor, out _, out var acl, out _)) throw new Win32Exception();
            ThrowOnError(apply(acl));
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    private static void ThrowOnError(int error)
    {
        if (error != 0) throw new Win32Exception(error);
    }

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint revision, out nint descriptor, out uint size);

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertSecurityDescriptorToStringSecurityDescriptorW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertSecurityDescriptorToStringSecurityDescriptor(nint descriptor, uint revision, uint information, out nint sddl, out uint length);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSecurityDescriptorSacl(nint descriptor, [MarshalAs(UnmanagedType.Bool)] out bool present, out nint acl, [MarshalAs(UnmanagedType.Bool)] out bool defaulted);

    [LibraryImport("advapi32.dll", EntryPoint = "SetNamedSecurityInfoW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetNamedSecurityInfo(string name, int type, uint information, nint owner, nint group, nint dacl, nint sacl);

    [LibraryImport("advapi32.dll", EntryPoint = "GetNamedSecurityInfoW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetNamedSecurityInfo(string name, int type, uint information, nint owner, nint group, nint dacl, nint sacl, out nint descriptor);

    [LibraryImport("advapi32.dll")]
    private static partial int SetSecurityInfo(SafeHandle handle, int type, uint information, nint owner, nint group, nint dacl, nint sacl);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
