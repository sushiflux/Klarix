namespace Klarix.Api.Hosting;

// A start that Klarix refuses on purpose (unusable database provider, missing secrets, a database the start sequence
// will not open) or that ends in a one-shot command (import, restore) instead of a running app. The host decides what to
// do with it: the console entry point prints the message and exits with ExitCode, the Windows program shows its own dialog.
public sealed class KlarixStartupException : Exception
{
    public KlarixStartupException(string code, string message, int exitCode = 1, bool alreadyReported = false)
        : base(message)
    {
        Code = code;
        ExitCode = exitCode;
        AlreadyReported = alreadyReported;
    }

    // Stable identifier of the refusal (for tests and for hosts that map it to their own text).
    public string Code { get; }

    // Process exit code of the console entry point (1 for every refusal, the command's own code for a finished command).
    public int ExitCode { get; }

    // True when the reason was already written to the log or the console (database start sequence, database commands);
    // the entry point must not print the message a second time.
    public bool AlreadyReported { get; }
}
