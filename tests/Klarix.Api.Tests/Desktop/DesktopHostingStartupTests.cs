using Klarix.Api.Desktop;
using Klarix.Api.Hosting;
using Klarix.Api.Tests.Desktop;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

// A hosting startup assembly is code that the web host runs while it is being built. The probe counts its runs; it does
// nothing else.
[assembly: HostingStartup(typeof(ProbeHostingStartup))]

namespace Klarix.Api.Tests.Desktop;

public sealed class ProbeHostingStartup : IHostingStartup
{
    private static int _runs;

    public static int Runs => Volatile.Read(ref _runs);

    public void Configure(IWebHostBuilder builder) => Interlocked.Increment(ref _runs);
}

// No hosting startup assembly named in the user's environment (ASPNETCORE_HOSTINGSTARTUPASSEMBLIES) may add code to the
// Windows program. Environment variables are process-wide: this class does not run in parallel with other classes that start
// an app.
[Collection(DesktopCollection.Name)]
public sealed class DesktopHostingStartupTests
{
    private const string AssembliesVariable = "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES";
    private const string PreventVariable = "ASPNETCORE_PREVENTHOSTINGSTARTUP";

    private static DesktopHostSettings Settings(string folder) => new()
    {
        DataDirectory = folder,
        FrontendPath = Path.Combine(folder, "wwwroot"),
        Port = 51234,
        AccessToken = new string('a', DesktopGuard.TokenLength),
        BuildChannel = "nightly",
        InstallationChannel = "nightly",
        EncryptionKey = Support.TestConfig.RandomSecret(),
        JwtSecret = Support.TestConfig.RandomSecret(),
        Host = new FakeDesktopHost(),
    };

    [Fact]
    public void A_hosting_startup_named_in_the_environment_runs_for_the_server_but_not_for_the_program()
    {
        var assembly = typeof(ProbeHostingStartup).Assembly.GetName().Name;
        var previousAssemblies = Environment.GetEnvironmentVariable(AssembliesVariable);
        var previousPrevent = Environment.GetEnvironmentVariable(PreventVariable);
        try
        {
            Environment.SetEnvironmentVariable(AssembliesVariable, assembly);
            Environment.SetEnvironmentVariable(PreventVariable, null);

            // Control: the same builder without the program's isolation does run the probe, so the test can see a failure.
            var before = ProbeHostingStartup.Runs;
            _ = WebApplication.CreateBuilder();
            Assert.True(ProbeHostingStartup.Runs > before, "the probe is expected to run for an ordinary builder");

            before = ProbeHostingStartup.Runs;
            _ = DesktopConfiguration.CreateBuilder(Settings(Path.GetTempPath()));
            Assert.Equal(before, ProbeHostingStartup.Runs);

            // The switch was only set for that call.
            Assert.Null(Environment.GetEnvironmentVariable(PreventVariable));
        }
        finally
        {
            Environment.SetEnvironmentVariable(AssembliesVariable, previousAssemblies);
            Environment.SetEnvironmentVariable(PreventVariable, previousPrevent);
        }
    }

    [Fact]
    public void The_environment_keeps_a_value_the_user_set_for_the_switch()
    {
        var previous = Environment.GetEnvironmentVariable(PreventVariable);
        try
        {
            Environment.SetEnvironmentVariable(PreventVariable, "false");
            _ = DesktopConfiguration.CreateBuilder(Settings(Path.GetTempPath()));
            Assert.Equal("false", Environment.GetEnvironmentVariable(PreventVariable));
        }
        finally
        {
            Environment.SetEnvironmentVariable(PreventVariable, previous);
        }
    }
}
