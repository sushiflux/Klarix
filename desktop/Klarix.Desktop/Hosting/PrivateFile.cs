using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Klarix.Desktop.Hosting;

/// <summary>Small files the program writes: replaced in one step through a temporary file, optionally readable by the own Windows user only.</summary>
internal static class PrivateFile
{
    /// <summary>Writes <paramref name="content"/> to <paramref name="file"/> (temporary file, then move); with <paramref name="ownerOnly"/> the file carries an explicit ACL for the current user.</summary>
    public static void WriteAtomic(string file, byte[] content, bool ownerOnly)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var temp = file + ".tmp";
        File.Delete(temp);
        if (ownerOnly)
        {
            // Created with the ACL in place: there is no moment where the file exists with the inherited rights of the folder
            using var stream = new FileInfo(temp).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, OwnerOnlySecurity());
            stream.Write(content);
        }
        else
        {
            File.WriteAllBytes(temp, content);
        }
        File.Move(temp, file, overwrite: true);
    }

    public static void WriteAtomic(string file, string content, bool ownerOnly = false) => WriteAtomic(file, new UTF8Encoding(false).GetBytes(content), ownerOnly);

    /// <summary>Only the Windows account that runs the program, no inherited entries from the data folder.</summary>
    internal static FileSecurity OwnerOnlySecurity()
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        var me = WindowsIdentity.GetCurrent().User!;
        security.SetOwner(me);
        security.AddAccessRule(new FileSystemAccessRule(me, FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }
}
