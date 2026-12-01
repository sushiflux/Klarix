using Klarix.Updater.Infrastructure;

namespace Klarix.Updater.Tests.Fakes;

// Records every child process (program, argument list, environment) and answers with a scripted result.
public sealed class FakeProcessRunner : IProcessRunner
{
    public List<ProcessSpec> Started { get; } = [];
    public Func<ProcessSpec, ProcessResult> Answer { get; set; } = _ => new ProcessResult(0, "", "", false);

    public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken cancellationToken = default)
    {
        Started.Add(spec);
        return Task.FromResult(Answer(spec));
    }
}
