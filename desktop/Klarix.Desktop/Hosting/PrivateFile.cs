using System.ComponentModel;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Klarix.Desktop.Hosting;

/// <summary>Small files the program writes: replaced in one step through a temporary file, optionally readable by the own Windows user only (and not by its low-integrity processes).</summary>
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
            WriteOwnerOnly(temp, content);
        }
        else
        {
            File.WriteAllBytes(temp, content);
        }
        File.Move(temp, file, overwrite: true);
    }

    public static void WriteAtomic(string file, string content, bool ownerOnly = false) => WriteAtomic(file, new UTF8Encoding(false).GetBytes(content), ownerOnly);

    /// <summary>
    /// Creates <paramref name="file"/> in one step, readable by the own user only, and never replaces one that is there: throws <see cref="IOException"/>
    /// then, also when another process was faster by a moment. The temporary file has a name of its own, so two processes never share it.
    /// </summary>
    public static void CreateNew(string file, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var temp = $"{file}.{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}.tmp";
        try
        {
            WriteOwnerOnly(temp, content);
            File.Move(temp, file, overwrite: false);
        }
        catch
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the first error is the one that counts */ }
            throw;
        }
    }

    private static void WriteOwnerOnly(string temp, byte[] content)
    {
        // Created with the ACL in place: there is no moment where the file exists with the inherited rights of the folder
        using var stream = new FileInfo(temp).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, OwnerOnlySecurity());
        // The label survives the move that follows; without one the file would only have the one its folder hands down, if any
        TryLabel(temp);
        stream.Write(content);
    }

    private static void TryLabel(string file)
    {
        try { IntegrityLabel.Set(file, directory: false); }
        catch (Win32Exception) { /* a drive without Windows rights: DataFolderProtection says so in the log */ }
    }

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
