using Klarix.Api.Data;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Security;

// StartupLogGate is one static flag for the whole process. Every integration test that starts the app runs
// Program.cs, which opens and closes the gate around the database migration. Run in parallel with those
// tests, the assertions below see the gate of another test's start-up and fail at random. A collection
// without parallelization runs after all parallel collections have finished, so nothing else touches the gate.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class StartupLogGateCollection
{
    public const string Name = "StartupLogGate";
}

[Collection(StartupLogGateCollection.Name)]
public class StartupLogGateTests
{
    [Fact]
    public void The_start_up_gate_hides_connection_errors_only_while_the_database_is_migrated()
    {
        try
        {
            Assert.True(StartupLogGate.Allow(LogLevel.Error), "outside the migration an error is logged");

            StartupLogGate.Begin();
            Assert.False(StartupLogGate.Allow(LogLevel.Error), "the expected first connection error is hidden");
            Assert.True(StartupLogGate.Allow(LogLevel.Critical), "a critical line is never hidden");
            Assert.True(StartupLogGate.Allow(LogLevel.Warning));
            Assert.False(StartupLogGate.Allow(LogLevel.Information), "the configured Warning floor still applies");
        }
        finally
        {
            StartupLogGate.End();
        }

        Assert.True(StartupLogGate.Allow(LogLevel.Error));
    }
}
