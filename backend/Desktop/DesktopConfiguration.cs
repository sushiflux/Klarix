using System.Globalization;
using Klarix.Api.Hosting;
using Klarix.Api.Security;
using Microsoft.Extensions.FileProviders;

namespace Klarix.Api.Desktop;

// The app configuration of the Windows program: the shipped appsettings.json plus the values the program hands over, and
// nothing else. Environment variables and command-line arguments of the program never reach it, so a variable left over in
// the user's environment (a connection string, an update source, a test switch, a listen address of another app) cannot
// change what the program does; hosting startup assemblies named in the environment are not loaded either.
public static class DesktopConfiguration
{
    public static readonly string[] BuildChannels = ["dev", "nightly", "release"];
    public static readonly string[] InstallationChannels = ["nightly", "release"];

    // Programming errors of the host are ArgumentExceptions: they never depend on what a user did.
    public static void Validate(DesktopHostSettings s)
    {
        ArgumentNullException.ThrowIfNull(s.Host, nameof(s.Host));
        RequireFullPath(s.DataDirectory, nameof(s.DataDirectory));
        RequireFullPath(s.FrontendPath, nameof(s.FrontendPath));
        RequirePort(s.Port, nameof(s.Port));
        if (s.DevFrontendPort is { } dev)
        {
            RequirePort(dev, nameof(s.DevFrontendPort));
            if (dev == s.Port) throw new ArgumentException("DevFrontendPort must differ from Port.", nameof(s.DevFrontendPort));
        }
        if (!DesktopGuard.IsWellFormedToken(s.AccessToken))
            throw new ArgumentException($"AccessToken must be {DesktopGuard.TokenLength} lower-case hex characters.", nameof(s.AccessToken));
        if (!BuildChannels.Contains(s.BuildChannel, StringComparer.Ordinal))
            throw new ArgumentException("BuildChannel must be dev, nightly or release.", nameof(s.BuildChannel));
        if (!InstallationChannels.Contains(s.InstallationChannel, StringComparer.Ordinal))
            throw new ArgumentException("InstallationChannel must be nightly or release.", nameof(s.InstallationChannel));
        if (s.TestUpdateSource is { } source && !IsAllowedTestSource(source))
            throw new ArgumentException("TestUpdateSource must be a plain http address on 127.0.0.1 or an absolute local folder.", nameof(s.TestUpdateSource));
    }

    // http://127.0.0.1:<port>/... without user info or query, or file:///<drive>:/... (no UNC share, no device path).
    public static bool IsAllowedTestSource(Uri source)
    {
        if (!source.IsAbsoluteUri) return false;
        if (source.Scheme == Uri.UriSchemeHttp)
            return source.Host == "127.0.0.1" && string.IsNullOrEmpty(source.UserInfo) && string.IsNullOrEmpty(source.Query) &&
                   string.IsNullOrEmpty(source.Fragment);
        if (source.Scheme == Uri.UriSchemeFile)
        {
            if (source.IsUnc || !string.IsNullOrEmpty(source.Host)) return false;
            var local = source.LocalPath;
            return Path.IsPathFullyQualified(local) && !local.StartsWith(@"\\", StringComparison.Ordinal) &&
                   !local.StartsWith("//", StringComparison.Ordinal);
        }
        return false;
    }

    // The environment variable that switches off every hosting startup assembly (IHostingStartup).
    private const string PreventHostingStartupVariable = "ASPNETCORE_PREVENTHOSTINGSTARTUP";
    private static readonly object CreateGate = new();

    public static WebApplicationBuilder CreateBuilder(DesktopHostSettings s)
    {
        var options = new WebApplicationOptions
        {
            Args = [],
            // The API assembly, not the program's exe: controllers are discovered from it.
            ApplicationName = typeof(KlarixHost).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = s.DevFrontendPort is null ? Environments.Production : Environments.Development,
        };

        // The builder reads the ASPNETCORE_ variables and runs the hosting startup assemblies they name (ASPNETCORE_HOSTINGSTARTUPASSEMBLIES)
        // inside its constructor, before any configuration source can be replaced, and there is no option to turn that off. A
        // variable left in the user's environment (by development tooling, for example) would so add code to the program. The
        // switch is therefore set for the duration of that one call and put back afterwards; the gate keeps two builders from
        // restoring each other's value.
        WebApplicationBuilder builder;
        lock (CreateGate)
        {
            var previous = Environment.GetEnvironmentVariable(PreventHostingStartupVariable);
            Environment.SetEnvironmentVariable(PreventHostingStartupVariable, "true");
            try
            {
                builder = WebApplication.CreateBuilder(options);
            }
            finally
            {
                Environment.SetEnvironmentVariable(PreventHostingStartupVariable, previous);
            }
        }

        // Drop every source the default builder added (environment variables, command line, user secrets, the
        // environment-specific appsettings file) and start again from the shipped file and the program's values.
        IConfigurationBuilder configuration = builder.Configuration;
        configuration.Sources.Clear();
        configuration.AddJsonFile(new PhysicalFileProvider(AppContext.BaseDirectory), "appsettings.json", optional: true, reloadOnChange: false);
        configuration.AddInMemoryCollection(Values(s, builder.Environment));
        return builder;
    }

    // The whole program-specific configuration.
    public static Dictionary<string, string?> Values(DesktopHostSettings s, IHostEnvironment environment)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            // Host settings as the builder already applied them (kept identical, so nothing reads a changed value).
            [HostDefaults.ApplicationKey] = environment.ApplicationName,
            [HostDefaults.ContentRootKey] = environment.ContentRootPath,
            [HostDefaults.EnvironmentKey] = environment.EnvironmentName,
            // Listening is set in code (127.0.0.1 and the port only); no address from anywhere else.
            [WebHostDefaults.ServerUrlsKey] = "",
            [WebHostDefaults.HttpPortsKey] = "",
            [WebHostDefaults.HttpsPortsKey] = "",
            [WebHostDefaults.PreferHostingUrlsKey] = "false",
            // No hosting startup assemblies (see CreateBuilder).
            [WebHostDefaults.PreventHostingStartupKey] = "true",

            ["DATA_PATH"] = s.DataDirectory,
            ["Frontend:Path"] = s.FrontendPath,
            ["Encryption:Key"] = s.EncryptionKey,
            ["Jwt:Secret"] = s.JwtSecret,
            ["KLARIX_CHANNEL"] = s.BuildChannel,
            // The window guard replaces the Host allowlist; there is no reverse proxy in front of the program.
            ["ALLOWED_HOSTS"] = "",
            ["TRUSTED_PROXIES"] = "",
            [FinTsAddressGuard.AllowPrivateHostsKey] = "false",
        };
        if (!string.IsNullOrEmpty(s.PreviousEncryptionKey)) values["Encryption:PreviousKey"] = s.PreviousEncryptionKey;
        return values;
    }

    private static void RequireFullPath(string? path, string name)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException($"{name} must be an absolute path.", name);
    }

    private static void RequirePort(int port, string name)
    {
        if (port is < 1 or > 65535)
            throw new ArgumentException($"{name} must be between 1 and 65535, was {port.ToString(CultureInfo.InvariantCulture)}.", name);
    }
}
