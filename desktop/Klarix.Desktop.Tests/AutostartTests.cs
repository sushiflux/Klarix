using Klarix.Api.Desktop;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

public sealed class AutostartTests
{
    private sealed class FakeStore : IAutostartStore
    {
        public string? Command { get; set; }

        public bool Blocked { get; set; }

        public string? ReadCommand() => Command;

        public void WriteCommand(string command) => Command = command;

        public void RemoveCommand() => Command = null;

        public bool IsDisabledByWindows() => Blocked;
    }

    private const string Installed = @"D:\Profile\x\Local\Klarix\current\Klarix.exe";

    [Fact]
    public void The_command_is_the_quoted_path_and_the_autostart_argument()
    {
        Assert.Equal("\"C:\\Program Files\\Klarix\\Klarix.exe\" --autostart", Autostart.CommandFor(@"C:\Program Files\Klarix\Klarix.exe"));
        Assert.Equal("--autostart", Autostart.Argument);
    }

    [Fact]
    public void It_is_off_by_default_and_on_after_switching_it_on()
    {
        var store = new FakeStore();
        var autostart = new Autostart(store, () => Installed);
        Assert.Equal(new AutostartState(false, false), autostart.GetState());
        Assert.Equal(new AutostartState(true, false), autostart.Set(true));
        Assert.Equal(Autostart.CommandFor(Installed), store.Command);
        Assert.Equal(new AutostartState(false, false), autostart.Set(false));
        Assert.Null(store.Command);
    }

    [Fact]
    public void Switching_off_without_an_entry_is_harmless()
    {
        Assert.Equal(new AutostartState(false, false), new Autostart(new FakeStore(), () => Installed).Set(false));
        Assert.Equal(new AutostartState(false, false), new Autostart(new FakeStore(), () => null).Set(false));
    }

    [Fact]
    public void A_copy_that_was_not_installed_cannot_switch_it_on_and_writes_nothing()
    {
        var store = new FakeStore();
        var autostart = new Autostart(store, () => null);
        Assert.False(autostart.CanBeEnabled);
        Assert.Throws<InvalidOperationException>(() => autostart.Set(true));
        Assert.Null(store.Command);
        Assert.True(new Autostart(store, () => Installed).CanBeEnabled);
    }

    [Fact]
    public void An_entry_that_windows_switched_off_shows_as_off_with_the_hint()
    {
        var store = new FakeStore { Command = Autostart.CommandFor(Installed), Blocked = true };
        Assert.Equal(new AutostartState(false, true), new Autostart(store, () => Installed).GetState());
    }

    [Fact]
    public void A_blocked_marker_without_an_entry_is_just_off()
    {
        Assert.Equal(new AutostartState(false, false), new Autostart(new FakeStore { Blocked = true }, () => Installed).GetState());
    }

    [Fact]
    public void A_stale_entry_is_pointed_at_the_current_program_and_no_entry_stays_none()
    {
        var store = new FakeStore { Command = Autostart.CommandFor(@"D:\old\Klarix.exe") };
        new Autostart(store, () => Installed).RepairIfStale();
        Assert.Equal(Autostart.CommandFor(Installed), store.Command);

        var none = new FakeStore();
        new Autostart(none, () => Installed).RepairIfStale();
        Assert.Null(none.Command);

        var current = new FakeStore { Command = Autostart.CommandFor(Installed).ToLowerInvariant() };
        new Autostart(current, () => Installed).RepairIfStale();
        Assert.Equal(Autostart.CommandFor(Installed).ToLowerInvariant(), current.Command);
    }

    [Fact]
    public void An_uninstalled_copy_never_rewrites_an_entry()
    {
        var store = new FakeStore { Command = "\"X:\\elsewhere\\Klarix.exe\" --autostart" };
        new Autostart(store, () => null).RepairIfStale();
        Assert.Equal("\"X:\\elsewhere\\Klarix.exe\" --autostart", store.Command);
    }

    [Theory]
    [InlineData(new byte[] { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x03, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 0x07, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 0x01 }, true)]
    [InlineData(new byte[0], false)]
    public void The_startup_approved_marker_is_read_by_its_first_byte(byte[] value, bool disabled) =>
        Assert.Equal(disabled, RegistryAutostartStore.IsDisabledMarker(value));

    [Fact]
    public void The_registry_names_are_the_windows_ones()
    {
        Assert.Equal(@"Software\Microsoft\Windows\CurrentVersion\Run", RegistryAutostartStore.RunKey);
        Assert.Equal(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", RegistryAutostartStore.ApprovedKey);
        Assert.Equal("Klarix", RegistryAutostartStore.ValueName);
    }

    [Fact]
    public void The_test_file_store_round_trips_and_a_damaged_file_counts_as_empty()
    {
        using var temp = new TempFolder();
        var file = temp.File("autostart.test.json");
        var store = new FileAutostartStore(file);
        Assert.Null(store.ReadCommand());
        store.WriteCommand("cmd");
        Assert.Equal("cmd", new FileAutostartStore(file).ReadCommand());
        Assert.False(store.IsDisabledByWindows());
        store.RemoveCommand();
        Assert.Null(store.ReadCommand());
        File.WriteAllText(file, "{ not json");
        Assert.Null(store.ReadCommand());
    }

    [Fact]
    public void A_test_run_never_touches_the_real_registry()
    {
        // The state a test run uses lives in a file; the registry store is only built from the real program
        using var temp = new TempFolder();
        var autostart = new Autostart(new FileAutostartStore(temp.File("a.json")), () => Installed);
        autostart.Set(true);
        Assert.True(autostart.GetState().Enabled);
        Assert.True(File.Exists(temp.File("a.json")));
    }
}
