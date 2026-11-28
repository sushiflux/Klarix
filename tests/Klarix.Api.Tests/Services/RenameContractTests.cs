using Klarix.Api.Data;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Npgsql;

namespace Klarix.Api.Tests.Services;

// Defaults and labels around the product rename that need no database. As in
// RenameTransitionTests, the old names are literals on purpose: they are what installations in the field carry.
public class RenameContractTests
{
    // ---------- database name ----------

    [Fact]
    public void Without_DB_NAME_the_database_keeps_its_original_name()
    {
        // Installations that never set DB_NAME keep their data in this database, and the start would create a missing
        // one: a changed default would silently open an empty database.
        var connection = PostgresConnection.FromSettings(TestConfig.Of(("DB_HOST", "db.internal"), ("DB_USER", "u"), ("DB_PASSWORD", "p")));

        Assert.NotNull(connection);
        Assert.Equal(LegacyNames.LegacyDefaultDatabaseName, new NpgsqlConnectionStringBuilder(connection).Database);
    }

    [Fact]
    public void DB_NAME_wins_over_the_default()
    {
        var connection = PostgresConnection.FromSettings(TestConfig.Of(("DB_HOST", "db.internal"), ("DB_NAME", "klarix")));

        Assert.Equal("klarix", new NpgsqlConnectionStringBuilder(connection).Database);
    }

    [Fact]
    public void Without_DB_HOST_the_connection_comes_from_the_connection_string_setting()
    {
        Assert.Null(PostgresConnection.FromSettings(TestConfig.Of(("DB_NAME", "klarix"))));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("abc")]
    [InlineData("-5")]
    public void An_invalid_DB_PORT_is_refused_with_its_value(string port)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            PostgresConnection.FromSettings(TestConfig.Of(("DB_HOST", "db.internal"), ("DB_PORT", port))));

        Assert.Contains(port, ex.Message);
    }

    [Fact]
    public void A_password_with_special_characters_stays_one_value()
    {
        var connection = PostgresConnection.FromSettings(TestConfig.Of(("DB_HOST", "db.internal"), ("DB_PASSWORD", "a;b=c\"d' Database=other")));

        var parsed = new NpgsqlConnectionStringBuilder(connection);
        Assert.Equal("a;b=c\"d' Database=other", parsed.Password);
        Assert.Equal(LegacyNames.LegacyDefaultDatabaseName, parsed.Database);
    }

    // ---------- authenticator entry ----------

    [Fact]
    public void The_authenticator_entry_is_labelled_Klarix_and_the_secret_is_untouched()
    {
        var secret = TestSecrets.TotpSecret();
        var uri = TwoFactorService.OtpAuthUri("anna.b", secret);

        Assert.Equal($"otpauth://totp/Klarix:anna.b?secret={secret}&issuer=Klarix&digits=6&period=30", uri);
    }

    [Fact]
    public void The_user_name_in_the_authenticator_entry_is_escaped()
    {
        var secret = TestSecrets.TotpSecret();
        var uri = TwoFactorService.OtpAuthUri("a b&c", secret);

        Assert.Equal($"otpauth://totp/Klarix:a%20b%26c?secret={secret}&issuer=Klarix&digits=6&period=30", uri);
    }

    // ---------- update repository ----------

    [Fact]
    public void The_update_check_asks_the_Klarix_repository_by_default()
    {
        Assert.Equal("sushiflux/Klarix", UpdateCheckService.DefaultRepository);
        Assert.Equal("sushiflux/Klarix", UpdateCheckService.ResolveRepository(null));
        Assert.Equal("sushiflux/Klarix", UpdateCheckService.ResolveRepository(""));
    }

    [Theory]
    [InlineData("someone/else", "someone/else")]
    [InlineData("not a repository", "sushiflux/Klarix")]
    [InlineData("a/b/c", "sushiflux/Klarix")]
    public void UPDATE_REPOSITORY_wins_when_it_has_the_owner_slash_name_shape(string configured, string expected)
    {
        Assert.Equal(expected, UpdateCheckService.ResolveRepository(configured));
    }

    // ---------- frontend folder ----------

    [Fact]
    public void The_frontend_folder_next_to_the_backend_is_called_klarix_frontend()
    {
        using var root = new TempDir();
        var backend = Directory.CreateDirectory(Path.Combine(root.Path, "backend")).FullName;

        // Nothing there yet: the new name is the answer (the start then reports a missing frontend as before).
        Assert.Equal(Path.Combine(root.Path, "klarix-frontend"), FrontendFolder.Resolve(backend));
    }

    [Fact]
    public void An_installation_that_only_has_the_old_frontend_folder_keeps_using_it()
    {
        using var root = new TempDir();
        var backend = Directory.CreateDirectory(Path.Combine(root.Path, "backend")).FullName;
        var old = Directory.CreateDirectory(Path.Combine(root.Path, LegacyNames.LegacyFrontendFolder)).FullName;

        Assert.Equal(old, FrontendFolder.Resolve(backend));
    }

    [Fact]
    public void When_both_frontend_folders_exist_the_new_one_wins()
    {
        using var root = new TempDir();
        var backend = Directory.CreateDirectory(Path.Combine(root.Path, "backend")).FullName;
        Directory.CreateDirectory(Path.Combine(root.Path, LegacyNames.LegacyFrontendFolder));
        var current = Directory.CreateDirectory(Path.Combine(root.Path, "klarix-frontend")).FullName;

        Assert.Equal(current, FrontendFolder.Resolve(backend));
    }
}
