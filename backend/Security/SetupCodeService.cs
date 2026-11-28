using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Klarix.Api.Security;

// First-admin setup code. While no user exists, a one-time code sits in a file only the app's own
// account can read; whoever registers with that code becomes the first administrator. That keeps
// "first come, first served" out of a fresh installation that is already reachable on the network.
// The log names the file, never the code. After a successful setup the file is deleted; if it is
// lost while still no user exists, the next start writes a new one.
public sealed class SetupCodeService(DataPaths paths, ILogger<SetupCodeService> logger)
{
    public const string FileName = "setup-code.txt";

    private static readonly char[] Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".ToCharArray();

    public string FilePath => Path.Combine(paths.DataRoot, FileName);

    // Called once at startup after migrations.
    public void EnsureForSetup(bool setupRequired)
    {
        if (!setupRequired)
        {
            // An installation that already has users must not keep an old code lying around.
            TryDelete();
            return;
        }

        if (File.Exists(FilePath))
        {
            Restrict(FilePath);
            logger.LogWarning("Ersteinrichtung offen: Der Setup-Code steht in {Path}. Nur damit lässt sich das erste Administratorkonto anlegen.", FilePath);
            return;
        }

        var code = NewCode();
        Directory.CreateDirectory(paths.DataRoot);
        WriteRestricted(FilePath, code + Environment.NewLine);
        logger.LogWarning("Ersteinrichtung offen: Neuer Setup-Code wurde in {Path} geschrieben. Nur damit lässt sich das erste Administratorkonto anlegen.", FilePath);
    }

    public bool IsAvailable => File.Exists(FilePath);

    public bool Verify(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate) || !File.Exists(FilePath)) return false;
        string stored;
        try { stored = File.ReadAllText(FilePath); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Setup-Code-Datei {Path} ist nicht lesbar.", FilePath);
            return false;
        }

        var a = Encoding.ASCII.GetBytes(Normalize(stored));
        var b = Encoding.ASCII.GetBytes(Normalize(candidate));
        return a.Length > 0 && CryptographicOperations.FixedTimeEquals(a, b);
    }

    public void Consume() => TryDelete();

    private void TryDelete()
    {
        try
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Setup-Code-Datei {Path} konnte nicht gelöscht werden.", FilePath);
        }
    }

    // Users type the code from a file; ignore grouping dashes, spaces and case.
    private static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }

    // 160 random bits as 32 Base32 characters, grouped in fours for readability.
    private static string NewCode()
    {
        var bytes = RandomNumberGenerator.GetBytes(20);
        var sb = new StringBuilder(40);
        int buffer = 0, bits = 0, written = 0;
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                if (written > 0 && written % 4 == 0) sb.Append('-');
                sb.Append(Base32Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
                written++;
            }
        }
        return sb.ToString();
    }

    private static void WriteRestricted(string path, string content)
    {
        if (OperatingSystem.IsWindows())
        {
            var security = OwnerOnlySecurity();
            using var fs = new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.FullControl,
                FileShare.None, 4096, FileOptions.None, security);
            var data = Encoding.UTF8.GetBytes(content);
            fs.Write(data, 0, data.Length);
            return;
        }

        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        };
        using (var fs = new FileStream(path, options))
        using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
            w.Write(content);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private static void Restrict(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                new FileInfo(path).SetAccessControl(OwnerOnlySecurity());
            else
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch
        {
            // Best effort for a file that already existed (e.g. created by the operator).
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static FileSecurity OwnerOnlySecurity()
    {
        // Explicit DACL with the account the app runs as (service/app-pool identity) and, read-only,
        // the local Administrators group, no inherited entries from the data folder. Under IIS
        // the app pool owns the file, so the person installing the server (an administrator)
        // could not read the code otherwise.
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        var me = WindowsIdentity.GetCurrent().User!;
        security.SetOwner(me);
        security.AddAccessRule(new FileSystemAccessRule(me, FileSystemRights.FullControl, AccessControlType.Allow));
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        if (!admins.Equals(me))
            security.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.Read, AccessControlType.Allow));
        return security;
    }
}

// Data folder shared by DataProtection keys and the setup code (DATA_PATH, default /data in
// production, backend/.data in Development).
public sealed record DataPaths(string DataRoot);
