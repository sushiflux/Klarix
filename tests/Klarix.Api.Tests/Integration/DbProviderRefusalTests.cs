using System.Diagnostics;
using Klarix.Api.Data;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Integration;

// Klarix runs on PostgreSQL only. An old configuration that still asks for SQL Server (or any value nobody understands) must
// stop the start with exit code 1 and one specific line; it must never fall back to PostgreSQL silently.
public class DbProviderRefusalTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("postgres")]
    [InlineData("Postgres")]
    [InlineData("POSTGRESQL")]
    [InlineData(" postgresql ")]
    public void PostgreSQL_settings_are_accepted(string? value)
    {
        Assert.Null(DbProviders.StartupProblem(value));
    }

    [Theory]
    [InlineData("mssql")]
    [InlineData("MSSQL")]
    [InlineData("MsSql")]
    [InlineData("sqlserver")]
    [InlineData("SqlServer")]
    [InlineData(" SQLSERVER ")]
    public void SQL_Server_in_any_spelling_is_refused_with_a_specific_message(string value)
    {
        var problem = DbProviders.StartupProblem(value);

        Assert.NotNull(problem);
        Assert.StartsWith(DbProviders.RefusalPrefix + "SQL Server wird nicht mehr unterstützt", problem);
        Assert.Contains($"DB_PROVIDER={value.Trim()}", problem);
        Assert.Contains("PostgreSQL", problem);
        Assert.DoesNotContain('\n', problem);
    }

    [Theory]
    [InlineData("mysql")]
    [InlineData("pg")]
    [InlineData("sqlite")]
    public void An_unknown_provider_is_refused_instead_of_falling_back(string value)
    {
        var problem = DbProviders.StartupProblem(value);

        Assert.NotNull(problem);
        Assert.StartsWith(DbProviders.RefusalPrefix + $"DB_PROVIDER={value} ist kein gültiger Wert", problem);
    }

    [Fact]
    public void The_value_shown_in_the_log_line_cannot_forge_further_lines()
    {
        var problem = DbProviders.StartupProblem("x\n[Klarix] gefälschte Zeile" + new string('y', 100))!;

        Assert.DoesNotContain('\n', problem);
        Assert.DoesNotContain('\r', problem);
        Assert.Contains("x?[Klarix]", problem);
        Assert.DoesNotContain(new string('y', 100), problem);
    }

    [Fact]
    public void The_backend_assembly_has_no_SQL_Server_provider_left()
    {
        var references = typeof(DbProviders).Assembly.GetReferencedAssemblies().Select(a => a.Name ?? "").ToList();
        Assert.DoesNotContain(references, n => n.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) ||
                                               n.Contains("SqlClient", StringComparison.OrdinalIgnoreCase));
        Assert.Null(typeof(DbProviders).Assembly.GetType("Klarix.Api.Data.SqlServerAppDbContext"));
        Assert.Empty(Directory.GetFiles(AppContext.BaseDirectory, "Microsoft.Data.SqlClient*.dll"));
        Assert.Empty(Directory.GetFiles(AppContext.BaseDirectory, "Microsoft.EntityFrameworkCore.SqlServer*.dll"));
    }

    // The real executable in its own process: Environment.ExitCode is process-wide, so an in-process host would hand the
    // exit code to the test runner. Production and Development both refuse (the check runs before the secrets check).
    [Theory]
    [InlineData("mssql", "Production")]
    [InlineData("SqlServer", "Production")]
    [InlineData("MSSQL", "Development")]
    public async Task The_real_backend_stops_with_exit_code_1_and_one_line(string value, string environment)
    {
        using var data = new TempDir();
        var dll = Path.Combine(AppContext.BaseDirectory, "Klarix.Api.dll");
        Assert.True(File.Exists(dll), $"Klarix.Api.dll not found next to the tests: {dll}");

        var psi = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet")
        {
            WorkingDirectory = data.Path,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add(dll);
        // Inherited settings of the developer's shell must not change the outcome.
        foreach (var key in new[] { "DB_HOST", "DB_PORT", "DB_NAME", "DB_USER", "DB_PASSWORD", "ConnectionStrings__DefaultConnection", "ASPNETCORE_URLS" })
            psi.Environment.Remove(key);
        psi.Environment["DB_PROVIDER"] = value;
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
        psi.Environment["DATA_PATH"] = data.Path;
        psi.Environment["Jwt__Secret"] = TestConfig.RandomSecret();
        psi.Environment["Encryption__Key"] = TestConfig.RandomSecret();

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"The backend did not stop within 60 s with DB_PROVIDER={value}: it must refuse the start at once.");
        }

        var errorLines = (await stderr).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var output = await stdout;

        Assert.Equal(1, process.ExitCode);
        // ASCII-only fragments: the console encoding of a redirected child process differs between platforms.
        var line = Assert.Single(errorLines);
        Assert.StartsWith("[Klarix] Start abgebrochen: SQL Server wird nicht mehr unterst", line);
        Assert.Contains($"DB_PROVIDER={value}", line);
        Assert.Contains("PostgreSQL", line);
        Assert.DoesNotContain("Now listening", output);
        Assert.Empty(Directory.GetDirectories(data.Path));   // stopped before the data folder (keys) was prepared
    }
}
