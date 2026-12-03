using System.Text.Json;
using Klarix.Desktop.Hosting;

namespace Klarix.Desktop.Tests;

/// <summary>The names the program shows and the folders it uses against the repository's single source of the brand (<c>branding/branding.json</c>).</summary>
[Collection("Process state")]
public sealed class BrandAndPathsTests
{
    private static JsonElement Branding => Support.ReadJson(Support.RepositoryFile("branding.json"));

    [Fact]
    public void Name_publisher_and_repository_are_the_brand_files()
    {
        Assert.Equal(Brand.ProductName, Branding.GetProperty("name").GetString());
        Assert.Equal(Brand.Company, Branding.GetProperty("publisher").GetString());
        Assert.Equal(Brand.RepositoryUrl, Branding.GetProperty("repository").GetString());
    }

    [Fact]
    public void The_app_user_model_id_is_publisher_dot_name()
    {
        Assert.Equal("SushiFlux.Klarix", Brand.AppUserModelId);
        Assert.Equal(Brand.AppUserModelId, $"{Branding.GetProperty("publisher").GetString()}.{Branding.GetProperty("name").GetString()}");
    }

    [Fact]
    public void The_standard_data_folder_is_the_publisher_folder_never_velopacks_own()
    {
        var local = Path.Combine(Path.GetTempPath(), "fake-local-app-data");
        var folder = DesktopPaths.StandardDataDirectory(local);
        Assert.Equal(Path.Combine(local, "SushiFlux", "Klarix"), folder);
        // Velopack installs the program into %LOCALAPPDATA%\Klarix; data and program never share a folder
        Assert.NotEqual(Path.Combine(local, "Klarix"), folder);
    }

    [Fact]
    public void Every_file_lies_in_the_data_folder_with_the_contract_names()
    {
        var paths = new DesktopPaths(@"C:\Data\Klarix");
        Assert.Equal(@"C:\Data\Klarix\keys\klarix-secrets.dat", paths.SecretsFile);
        Assert.Equal(@"C:\Data\Klarix\webview", paths.WebViewDirectory);
        Assert.Equal(@"C:\Data\Klarix\logs", paths.LogDirectory);
        Assert.Equal(@"C:\Data\Klarix\backups", paths.BackupDirectory);
        Assert.Equal(@"C:\Data\Klarix\window.json", paths.WindowStateFile);
        Assert.Equal(@"C:\Data\Klarix\port.json", paths.PortFile);
        Assert.Equal(@"C:\Data\Klarix\program.json", paths.ProgramSettingsFile);
        Assert.Equal(@"C:\Data\Klarix\autostart.test.json", paths.AutostartTestFile);
    }

    [Theory]
    [InlineData(@"D:\Profile\x\Local\SushiFlux\Klarix", true)]
    [InlineData(@"D:\Profile\x\Local\SushiFlux\Klarix\keys", true)]
    [InlineData(@"d:\profile\X\local\sushiflux\klarix\", true)]
    [InlineData(@"D:\Profile\x\Local\SushiFlux", true)]
    [InlineData(@"D:\Profile\x\Local\SushiFluxOther\Klarix", false)]
    [InlineData(@"D:\Profile\x\Local\Klarix", false)]
    [InlineData(@"D:\Profile\x\Local\Temp\klarix-desktop-tests\a1", false)]
    [InlineData(@"D:\Profile\x\Local\SushiFlux\..\Temp\a", false)]
    public void A_test_data_folder_may_never_be_the_real_one(string folder, bool inside) =>
        Assert.Equal(inside, DesktopPaths.IsInsideRealDataRoot(folder, @"D:\Profile\x\Local"));

    [Fact]
    public void The_override_variable_wins_and_is_made_absolute()
    {
        var before = Environment.GetEnvironmentVariable(DesktopPaths.DataDirectoryVariable);
        try
        {
            Environment.SetEnvironmentVariable(DesktopPaths.DataDirectoryVariable, null);
            Assert.Null(DesktopPaths.DataDirectoryOverride());
            Environment.SetEnvironmentVariable(DesktopPaths.DataDirectoryVariable, "   ");
            Assert.Null(DesktopPaths.DataDirectoryOverride());
            Environment.SetEnvironmentVariable(DesktopPaths.DataDirectoryVariable, @"  relative\folder ");
            var resolved = DesktopPaths.Resolve(new DesktopOptions(false, false, false)).DataDirectory;
            Assert.True(Path.IsPathRooted(resolved));
            Assert.EndsWith(@"relative\folder", resolved);
        }
        finally
        {
            Environment.SetEnvironmentVariable(DesktopPaths.DataDirectoryVariable, before);
        }
    }

    [Fact]
    public void An_unwritable_data_folder_is_the_data_01_error()
    {
        using var temp = new TempFolder();
        // A file where the folder should be
        File.WriteAllText(temp.File("blocked"), "x");
        var ex = Assert.Throws<HostException>(() => new DesktopPaths(Path.Combine(temp.File("blocked"), "inside")).EnsureWritable());
        Assert.Equal(HostErrorCode.DataFolderNotWritable, ex.ErrorCode);
        new DesktopPaths(temp.File("fine")).EnsureWritable();
        Assert.True(Directory.Exists(temp.File("fine")));
    }
}
