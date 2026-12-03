using System.Diagnostics;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Import;

// 250,000 transactions move in under 60 s. Local only (KLARIX_TEST_PERF=1): the time depends on the machine,
// and in CI it would only make the run slower. The source is the fake, so this measures Klarix's side (copy, checksums,
// verification, publish), not the network or PostgreSQL.
public class ImportPerformanceTests
{
    private const int Transactions = 250_000;

    [Fact]
    public async Task Moving_250000_transactions_takes_less_than_a_minute()
    {
        if (Environment.GetEnvironmentVariable("KLARIX_TEST_PERF") != "1")
            Assert.Skip("KLARIX_TEST_PERF is not set: the performance check runs only locally.");

        using var dir = new TempDir();
        var source = ImportFlowTests.Sample();
        var day = new DateTime(2020, 1, 1, 8, 0, 0, DateTimeKind.Unspecified);
        for (var i = 0; i < Transactions; i++)
        {
            var id = 100 + i;
            source.Add("Transactions", ("Id", id), ("UserId", 1), ("Amount", -(id % 9973) / 100m), ("Description", "Kartenzahlung Markt " + (id % 517)),
                ("Date", day.AddMinutes(id * 7)), ("CategoryId", id % 3 == 0 ? 1 : null), ("Type", id % 2), ("Notes", ""), ("AccountId", 1),
                ("IsBankSynced", true), ("EndToEndReference", "E2E-" + id), ("RecipientIban", "DE02120300000000202051"));
        }

        using var harness = new ImportHarness(dir.Path, source);
        var watch = Stopwatch.StartNew();
        Assert.True(await harness.StartAsync(), harness.AllText);
        watch.Stop();

        TestContext.Current.SendDiagnosticMessage($"{Transactions} transactions moved in {watch.Elapsed.TotalSeconds:0.0} s");
        Assert.Equal(Transactions + 2, harness.Record()!.Tables.Single(t => t.Name == "Transactions").Rows);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), $"took {watch.Elapsed.TotalSeconds:0.0} s");
    }
}
