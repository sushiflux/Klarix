using Klarix.Api.Hosting;

// Docker, Unraid and development. The Windows program builds the same app in-process (desktop/Klarix.Desktop).
try
{
    var app = await KlarixHost.BuildAsync(new KlarixHostOptions(), args);
    await app.RunAsync();
    return 0;
}
catch (KlarixStartupException ex)
{
    // A refusal that was already logged (database start sequence, database commands) is not printed twice.
    if (!ex.AlreadyReported) Console.Error.WriteLine($"[Klarix] {ex.Message}");
    return ex.ExitCode;
}
