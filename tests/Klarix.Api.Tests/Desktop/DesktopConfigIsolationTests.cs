using System.Globalization;
using Klarix.Api.Data.Sqlite;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Klarix.Api.Versioning;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Klarix.Api.Tests.Desktop;

// In desktop mode no environment variable and no command-line argument reaches the app configuration: the program is
// started with a hostile environment and hostile arguments, and none of them may change what it does.
[Collection(DesktopCollection.Name)]
public sealed class DesktopConfigIsolationTests(DesktopConfigIsolationTests.App app) : IClassFixture<DesktopConfigIsolationTests.App>
{
    public sealed class App : DesktopApp
    {
        public string ForeignData { get; } = Path.Combine(Path.GetTempPath(), "klarix-tests-foreign-" + Guid.NewGuid().ToString("N"));
        public int UrlsPort { get; } = FreePort();
        public int KestrelPort { get; } = FreePort();

        private Dictionary<string, string> Hostile() => new()
        {
            ["ConnectionStrings__DefaultConnection"] = "Data Source=" + Path.Combine(ForeignData, "fremd.db"),
            ["DB_PROVIDER"] = "mssql",
            ["DB_HOST"] = "192.0.2.1",
            ["DATA_PATH"] = ForeignData,
            ["BACKUP_PATH"] = ForeignData,
            ["Frontend__Path"] = ForeignData,
            ["Jwt__Secret"] = TestConfig.RandomSecret(),
            ["Encryption__Key"] = TestConfig.RandomSecret(),
            ["UPDATE_REPOSITORY"] = "fremd/klarix-test",
            ["UPDATE_API_BASE"] = "http://192.0.2.10/api",
            [UpdateCheckService.AllowHttpSourceVariable] = "1",
            ["KLARIX_CHANNEL"] = "release",
            ["ALLOWED_HOSTS"] = "rebind.example",
            ["TRUSTED_PROXIES"] = "0.0.0.0/0",
            [FinTsAddressGuard.AllowPrivateHostsKey] = "true",
            [DatabaseStartup.NewDatabaseVariable] = "1",
            ["HOST_OS"] = "Unraid",
            ["DOTNET_RUNNING_IN_CONTAINER"] = "true",
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["DOTNET_ENVIRONMENT"] = "Development",
            ["ASPNETCORE_URLS"] = $"http://0.0.0.0:{UrlsPort.ToString(CultureInfo.InvariantCulture)}",
            ["ASPNETCORE_PREFERHOSTINGURLS"] = "true",
            ["Kestrel__Endpoints__Fremd__Url"] = $"http://0.0.0.0:{KestrelPort.ToString(CultureInfo.InvariantCulture)}",
        };

        protected override string[] Args =>
        [
            "--urls", $"http://0.0.0.0:{UrlsPort.ToString(CultureInfo.InvariantCulture)}",
            "--UPDATE_REPOSITORY=fremd/aus-argumenten",
            "--DATA_PATH=" + ForeignData,
            "import",
        ];

        public override async ValueTask InitializeAsync()
        {
            var hostile = Hostile();
            var previous = hostile.Keys.ToDictionary(k => k, Environment.GetEnvironmentVariable);
            try
            {
                foreach (var (k, v) in hostile) Environment.SetEnvironmentVariable(k, v);
                await base.InitializeAsync();
            }
            finally
            {
                foreach (var (k, v) in previous) Environment.SetEnvironmentVariable(k, v);
            }
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            if (Directory.Exists(ForeignData)) Directory.Delete(ForeignData, recursive: true);
        }
    }

    [Fact]
    public void Only_the_shipped_file_and_the_programs_values_are_configuration_sources()
    {
        var providers = ((IConfigurationRoot)app.App.Configuration).Providers.ToList();
        Assert.All(providers, p => Assert.True(p is JsonConfigurationProvider or MemoryConfigurationProvider, p.GetType().FullName));
        Assert.DoesNotContain(providers, p => p.GetType().Name.Contains("Environment", StringComparison.Ordinal));
        Assert.DoesNotContain(providers, p => p.GetType().Name.Contains("CommandLine", StringComparison.Ordinal));
    }

    [Fact]
    public void Environment_variables_change_nothing()
    {
        var config = app.App.Configuration;
        Assert.True(string.IsNullOrEmpty(config.GetConnectionString("DefaultConnection")));
        Assert.Null(config["DB_PROVIDER"]);
        Assert.Null(config["DB_HOST"]);
        Assert.Null(config["UPDATE_REPOSITORY"]);
        Assert.Null(config["UPDATE_API_BASE"]);
        Assert.Null(config[UpdateCheckService.AllowHttpSourceVariable]);
        Assert.Null(config["BACKUP_PATH"]);
        Assert.Equal(app.DataPath, config["DATA_PATH"]);
        Assert.Equal(app.FrontendPath, config["Frontend:Path"]);
        Assert.Equal("nightly", config["KLARIX_CHANNEL"]);
        Assert.Equal("", config["ALLOWED_HOSTS"]);
        Assert.Equal("", config["TRUSTED_PROXIES"]);

        Assert.Equal(Environments.Production, app.App.Environment.EnvironmentName);
        Assert.False(UpdateCheckService.AllowsHttpSource(config));
        Assert.Equal(UpdateCheckService.ResolveApiBase(new ConfigurationBuilder().Build()), UpdateCheckService.ResolveApiBase(config));
        Assert.False(app.App.Services.GetRequiredService<FinTsAddressGuard>().AllowPrivateHosts);
        Assert.Equal("nightly", app.App.Services.GetRequiredService<VersionService>().ChannelName);

        // The database is the program's, in the program's data folder.
        Assert.True(File.Exists(Path.Combine(app.DataPath, DatabaseLocation.FileName)));
        Assert.False(Directory.Exists(app.ForeignData) && Directory.EnumerateFileSystemEntries(app.ForeignData).Any());
    }

    [Fact]
    public async Task The_update_platform_comes_from_the_edition_and_not_from_the_environment()
    {
        // A container sign in the environment of the user's account (or Unraid's host variable) must not make the program a
        // Docker or Unraid install: the variables are set while the status is read, not only while the app starts.
        using var client = app.Client(await app.AdminTokenAsync());
        var hostile = new[] { ("HOST_OS", "Unraid"), ("DOTNET_RUNNING_IN_CONTAINER", "true"), ("UPDATE_REPOSITORY", "fremd/klarix-test") };
        var previous = hostile.ToDictionary(h => h.Item1, h => Environment.GetEnvironmentVariable(h.Item1));
        try
        {
            foreach (var (name, value) in hostile) Environment.SetEnvironmentVariable(name, value);
            var status = await (await client.GetAsync("/api/updates", TestContext.Current.CancellationToken)).JsonAsync();

            Assert.Equal("windows-desktop", status.GetProperty("platform").GetString());
            Assert.Equal("none", status.GetProperty("install").GetProperty("mode").GetString());   // this copy is not installed: no updates
            Assert.Equal("ghcr.io/sushiflux/klarix", status.GetProperty("image").GetString());     // the repository of the product, not the variable
            Assert.True(!status.TryGetProperty("command", out var command) || command.ValueKind == System.Text.Json.JsonValueKind.Null);
            Assert.Equal("nightly", status.GetProperty("checkChannel").GetString());
        }
        finally
        {
            foreach (var (name, value) in previous) Environment.SetEnvironmentVariable(name, value);
        }
    }

    [Fact]
    public void Listen_addresses_from_the_environment_are_ignored()
    {
        var addresses = app.App.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
        Assert.Equal([$"http://127.0.0.1:{app.Port}"], addresses);
    }
}
