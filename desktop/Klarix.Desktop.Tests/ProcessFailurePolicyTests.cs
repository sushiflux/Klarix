using Klarix.Desktop.Ui;
using Microsoft.Web.WebView2.Core;

namespace Klarix.Desktop.Tests;

/// <summary>Contract 3.4 as a decision: which failed WebView2 process closes the program, which reloads, which is only logged.</summary>
public sealed class ProcessFailurePolicyTests
{
    private static readonly DateTime T0 = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Only_the_browser_process_is_fatal()
    {
        Assert.Equal(ProcessFailureAction.Fatal, new ProcessFailurePolicy().Decide(CoreWebView2ProcessFailedKind.BrowserProcessExited, T0));
    }

    [Theory]
    [InlineData(CoreWebView2ProcessFailedKind.GpuProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.UtilityProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.SandboxHelperProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.FrameRenderProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.UnknownProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.PpapiPluginProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.PpapiBrokerProcessExited)]
    public void Every_other_kind_is_only_logged_however_often_it_repeats(CoreWebView2ProcessFailedKind kind)
    {
        var policy = new ProcessFailurePolicy();
        for (var i = 0; i < 20; i++) Assert.Equal(ProcessFailureAction.LogOnly, policy.Decide(kind, T0.AddSeconds(i)));
    }

    [Theory]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessExited)]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)]
    public void The_render_process_is_reloaded_a_few_times_then_the_page_counts_as_broken(CoreWebView2ProcessFailedKind kind)
    {
        var policy = new ProcessFailurePolicy();
        for (var i = 0; i < ProcessFailurePolicy.MaxReloads; i++) Assert.Equal(ProcessFailureAction.Reload, policy.Decide(kind, T0.AddSeconds(i)));
        Assert.Equal(ProcessFailureAction.Fatal, policy.Decide(kind, T0.AddSeconds(ProcessFailurePolicy.MaxReloads)));
    }

    [Fact]
    public void Reloads_older_than_the_window_do_not_count_and_other_kinds_do_not_use_the_budget()
    {
        var policy = new ProcessFailurePolicy();
        for (var i = 0; i < ProcessFailurePolicy.MaxReloads; i++) Assert.Equal(ProcessFailureAction.Reload, policy.Decide(CoreWebView2ProcessFailedKind.RenderProcessExited, T0));
        // A GPU reset in between neither reloads nor changes the count
        Assert.Equal(ProcessFailureAction.LogOnly, policy.Decide(CoreWebView2ProcessFailedKind.GpuProcessExited, T0));
        Assert.Equal(ProcessFailureAction.Reload, policy.Decide(CoreWebView2ProcessFailedKind.RenderProcessExited, T0 + ProcessFailurePolicy.Window + TimeSpan.FromSeconds(1)));
    }
}
