using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.Logging;

namespace Klarix.Api.Tests.Security;

// Every user name exists only once: look-alikes (fullwidth letters, decomposed umlauts, other scripts) must
// not be creatable next to the plain name. Unit level: the rule itself, the start-up re-derivation of the
// key and the sign-in lookup. The HTTP behaviour is in UsernameLookAlikeApiTests.
public sealed class UsernameLookAlikeTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteDb _db = new();
    public void Dispose() => _db.Dispose();

    // ---------- canonical form and key ----------

    [Theory]
    [InlineData("ｐｔ-bert", "pt-bert")]                  // fullwidth Latin letters
    [InlineData("  ｐｔ-bert  ", "pt-bert")]              // trimmed
    [InlineData("　pt-bert　", "pt-bert")]        // ideographic space at the edges
    [InlineData("Ａｌｉｃｅ＠ｈｏｍｅ．ｄｅ", "Alice@home.de")] // fullwidth @ and dot
    [InlineData("Müller", "Müller")]                // decomposed umlaut is composed
    [InlineData("ⓐⓑⓒ", "abc")]                           // circled letters
    [InlineData("Ⅻ", "XII")]                              // roman numeral sign
    public void The_canonical_form_is_trimmed_and_NFKC_normalized(string typed, string expected)
    {
        Assert.Equal(expected, FieldRules.CanonicalUsername(typed));
        Assert.Null(FieldRules.CheckUsername(typed));
    }

    [Fact]
    public void A_look_alike_and_the_plain_name_share_one_uniqueness_key()
    {
        var key = FieldRules.NormalizeUsername("pt-bert");
        Assert.Equal("PT-BERT", key);
        Assert.Equal(key, FieldRules.NormalizeUsername("ｐｔ-bert"));
        Assert.Equal(key, FieldRules.NormalizeUsername("ＰＴ-ＢＥＲＴ"));
        Assert.Equal(FieldRules.NormalizeUsername("Müller"), FieldRules.NormalizeUsername("Müller"));
    }

    [Fact]
    public void Text_that_is_not_valid_Unicode_is_refused_not_a_crash()
    {
        var lone = "ab\ud800cd";   // lone high surrogate: string.Normalize throws on it
        Assert.Equal(lone, FieldRules.CanonicalUsername(lone));
        Assert.Equal("user.username_invalid", FieldRules.CheckUsername(lone)!.Code);
        Assert.NotNull(FieldRules.NormalizeUsername(lone));
    }

    // ---------- plain names keep working ----------

    [Theory]
    [InlineData("alice")]
    [InlineData("Jürgen")]
    [InlineData("Müller-Lüdenscheidt")]
    [InlineData("Straße")]
    [InlineData("Max.Mustermann_99@home")]
    [InlineData("42")]
    [InlineData("user.2024")]
    [InlineData("日本語")]
    [InlineData("ひらがなカタカナ漢字")]       // kana and Han are one group
    [InlineData("Иван.Петров-2")]            // one script plus digits and punctuation
    [InlineData("Νίκος")]
    public void Normal_names_in_one_script_are_accepted(string name)
    {
        Assert.Null(FieldRules.CheckUsername(name));
    }

    // ---------- mixed scripts ----------

    [Theory]
    [InlineData("pаul")]                 // Latin p, u, l + Cyrillic a (U+0430)
    [InlineData("рaypal")]               // Cyrillic r look-alike + Latin
    [InlineData("alphaα")]               // Latin + Greek alpha
    [InlineData("Αdmin")]                // Greek capital alpha + Latin
    [InlineData("aա")]                   // Latin + Armenian
    [InlineData("nameᎠ")]                // Latin + Cherokee (not in the table: "other")
    [InlineData("аα")]              // Cyrillic + Greek
    public void Letters_of_different_scripts_in_one_name_are_refused_with_their_own_code(string name)
    {
        var error = FieldRules.CheckUsername(name);
        Assert.NotNull(error);
        Assert.Equal("user.username_mixed_scripts", error.Code);
        Assert.Equal(400, error.Status);
        Assert.Contains("Schriften", error.Message.ToString());
    }

    [Fact]
    public void Digits_and_punctuation_do_not_count_as_a_script()
    {
        Assert.False(FieldRules.MixesScripts("1234.5-6_7@8"));
        Assert.False(FieldRules.MixesScripts("абв-123"));      // Cyrillic + digits
        Assert.False(FieldRules.MixesScripts("Äöüß-ÄÖÜ"));                    // German letters are Latin
        Assert.True(FieldRules.MixesScripts("abа"));
    }

    [Fact]
    public void A_hyphen_look_alike_is_still_an_invalid_character_not_a_script_problem()
    {
        Assert.Equal("user.username_invalid", FieldRules.CheckUsername("pt‐bert")!.Code);   // U+2010 HYPHEN
    }

    [Fact]
    public void The_length_limit_counts_the_normalized_form()
    {
        Assert.Null(FieldRules.CheckUsername(new string('ａ', FieldRules.UsernameMaxLength)));          // 64 fullwidth -> 64 plain
        var tooLong = FieldRules.CheckUsername(string.Concat(Enumerable.Repeat("㎏", 40)));             // each becomes "kg": 80
        Assert.Equal("user.username_invalid", tooLong!.Code);
        Assert.Contains("64", tooLong.Message.ToString());
    }

    [Fact]
    public void Everything_the_server_accepts_matches_the_client_pattern_after_normalization()
    {
        // The rules endpoint tells the client to normalize first; then the client pattern is the server pattern.
        var client = new System.Text.RegularExpressions.Regex(FieldRules.UsernamePatternClient);
        foreach (var typed in new[] { "ｐｔ-bert", "Müller", "Ａｌｉｃｅ＠ｈｏｍｅ．ｄｅ", "ⓐⓑⓒ", "日本語", "x.y_z@1-2" })
        {
            Assert.Null(FieldRules.CheckUsername(typed));
            Assert.Matches(client, FieldRules.CanonicalUsername(typed));
        }
    }

    // ---------- start-up: re-derive the key, suffix collisions, warn ----------

    private ApplicationUser AddLegacyUser(string username, string oldKey) =>
        _db.Add(new ApplicationUser { Username = username, NormalizedUsername = oldKey, DisplayName = username, PasswordHash = BCrypt.Net.BCrypt.HashPassword("x") });

    [Fact]
    public async Task Startup_suffixes_a_look_alike_account_and_warns_once_per_collision()
    {
        // What the old rule (Trim + ToUpperInvariant) stored: the fullwidth name has a key of its own.
        var plain = AddLegacyUser("pt-bert", "PT-BERT");
        var lookAlike = AddLegacyUser("ｐｔ-bert", "ＰＴ-ＢＥＲＴ");
        var fullwidthAlone = AddLegacyUser("ｑｕｉｎｎ", "ＱＵＩＮＮ");   // no plain twin: just a new key
        var log = new CapturingLogger<UsernameLookAlikeTests>();

        await using (var db = _db.Create()) await DatabaseSeeder.NormalizeUsernamesAsync(db, log);

        using var check = _db.Create();
        Assert.Equal("PT-BERT", check.Users.Find(plain.Id)!.NormalizedUsername);
        Assert.Equal("PT-BERT#" + lookAlike.Id, check.Users.Find(lookAlike.Id)!.NormalizedUsername);
        Assert.Equal("QUINN", check.Users.Find(fullwidthAlone.Id)!.NormalizedUsername);
        // The stored names are not rewritten.
        Assert.Equal("ｐｔ-bert", check.Users.Find(lookAlike.Id)!.Username);

        var warnings = log.Entries.Where(e => e.Level == LogLevel.Warning).ToList();
        var warning = Assert.Single(warnings);
        Assert.Contains("ｐｔ-bert", warning.Message);
        Assert.Contains("pt-bert", warning.Message);
        Assert.Contains($"#{lookAlike.Id}", warning.Message);

        // Second start: nothing left to do, nothing logged.
        log.Entries.Clear();
        await using (var db = _db.Create()) await DatabaseSeeder.NormalizeUsernamesAsync(db, log);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public async Task Every_collision_gets_its_own_warning()
    {
        AddLegacyUser("anna", "ANNA");
        AddLegacyUser("Ａｎｎａ", "ＡＮＮＡ");
        AddLegacyUser("ａｎｎａ", "ＡＮＮＡ#x");   // third spelling of the same name
        var log = new CapturingLogger<UsernameLookAlikeTests>();

        await using (var db = _db.Create()) await DatabaseSeeder.NormalizeUsernamesAsync(db, log);

        Assert.Equal(2, log.Entries.Count(e => e.Level == LogLevel.Warning));
    }

    // ---------- sign-in lookup ----------

    [Fact]
    public async Task Signing_in_with_the_fullwidth_form_finds_the_plain_account()
    {
        var password = TestSecrets.Password();
        var account = _db.Add(new ApplicationUser
        {
            Username = "pt-bert", NormalizedUsername = FieldRules.NormalizeUsername("pt-bert"),
            DisplayName = "Bert", PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
        });
        var auth = new AuthService(_db.Factory);

        Assert.Equal(account.Id, (await auth.ValidateAsync("ｐｔ-bert", password))?.Id);
        Assert.Equal(account.Id, (await auth.ValidateAsync("ＰＴ-ＢＥＲＴ", password))?.Id);
        Assert.Equal(account.Id, (await auth.ValidateAsync("PT-Bert", password))?.Id);
        Assert.Null(await auth.ValidateAsync("ｐｔ-bert", TestSecrets.WrongPassword()));
        Assert.Null(await auth.ValidateAsync("lone\ud800surrogate", password));   // not valid Unicode: no match, no crash
    }

    [Fact]
    public async Task An_old_look_alike_account_keeps_signing_in_with_its_exact_name()
    {
        var plainPassword = TestSecrets.Password();
        var oldPassword = TestSecrets.Password();
        var plain = AddLegacyUser("pt-bert", "PT-BERT");
        var lookAlike = AddLegacyUser("ｐｔ-bert", "ＰＴ-ＢＥＲＴ");
        await using (var db = _db.Create())
        {
            db.Users.Find(plain.Id)!.PasswordHash = BCrypt.Net.BCrypt.HashPassword(plainPassword);
            db.Users.Find(lookAlike.Id)!.PasswordHash = BCrypt.Net.BCrypt.HashPassword(oldPassword);
            await db.SaveChangesAsync(Ct);
        }
        await using (var db = _db.Create()) await DatabaseSeeder.NormalizeUsernamesAsync(db, new CapturingLogger<UsernameLookAlikeTests>());
        var auth = new AuthService(_db.Factory);

        Assert.Equal(lookAlike.Id, (await auth.ValidateAsync("ｐｔ-bert", oldPassword))?.Id);
        Assert.Equal(plain.Id, (await auth.ValidateAsync("pt-bert", plainPassword))?.Id);
        Assert.Equal(plain.Id, (await auth.ValidateAsync("PT-BERT", plainPassword))?.Id);
    }

    // ---------- bypasses of the first rule (pentest N1): invisible letters, foreign digits, phonetic Latin, case pairs ----------

    // The Hangul fillers are letters that render as nothing; U+3164 and U+FFA0 also fold to U+1160 under NFKC.
    [Theory]
    [InlineData("\u3164")]            // U+3164 alone
    [InlineData("\uFFA0\uFFA0")]      // U+FFA0 twice
    [InlineData("\u115F")]            // U+115F alone
    [InlineData("\u1160")]            // U+1160 alone
    [InlineData("0815\u1160")]        // digits plus a filler: no script clash, still refused
    [InlineData("4711\u115F")]
    [InlineData("0815\u3164")]
    public void Invisible_hangul_filler_is_refused(string name) =>
        Assert.Equal(ErrorCodes.UsernameInvalid, FieldRules.CheckUsername(name)?.Code);

    [Theory]
    [InlineData("pt-emil٠")]      // Arabic-Indic zero looks like a dot
    [InlineData("pt-emil०")]      // Devanagari zero
    [InlineData("pt-bert〇")]      // ideographic zero U+3007
    [InlineData("pt-bert፩")]      // Ethiopic digit one
    [InlineData("pt-cɑrla")]      // U+0251 next to Latin
    [InlineData("pt-ᴀnna")]       // U+1D00 small capital A
    [InlineData("pt-bertɡ")]      // U+0261 script g
    public void Foreign_digits_and_phonetic_letters_next_to_latin_are_mixed(string name) =>
        Assert.Equal(ErrorCodes.UsernameMixedScripts, FieldRules.CheckUsername(name)?.Code);

    [Theory]
    [InlineData("pt-dirk", "pt-dırk")]      // dotless i
    [InlineData("PT-DIRK", "pt-dİrk")]      // dotted capital I
    [InlineData("pt-straße", "pt-straẞe")]  // capital sharp s
    public void Case_pairs_that_look_alike_share_the_key(string a, string b) =>
        Assert.Equal(FieldRules.NormalizeUsername(a), FieldRules.NormalizeUsername(b));

    [Theory]
    [InlineData("pt-anna")]
    [InlineData("müller")]
    [InlineData("0815")]
    [InlineData("احمد١")]       // Arabic letters with an Arabic-Indic digit: one script
    [InlineData("李四2")]
    [InlineData("١٢٣")]          // digits of one foreign script only
    [InlineData("Иван2024")]
    public void Ordinary_names_stay_valid(string name) => Assert.Null(FieldRules.CheckUsername(name));

    [Fact]
    public void The_client_pattern_refuses_the_fillers_exactly_like_the_server_pattern()
    {
        var server = new System.Text.RegularExpressions.Regex(FieldRules.UsernamePatternServer);
        var client = new System.Text.RegularExpressions.Regex(FieldRules.UsernamePatternClient);
        foreach (var filler in new[] { "ᅟ", "ᅠ", "ㅤ", "ﾠ" })
        {
            Assert.DoesNotMatch(server, "name" + filler);
            Assert.DoesNotMatch(client, filler + "name");
        }
        Assert.Matches(server, "name-1");
        Assert.Matches(client, "name-1");
    }

    [Fact]
    public async Task Startup_folds_the_keys_of_existing_look_alike_accounts_and_suffixes_the_later_one()
    {
        // What the key rule before this fix stored: dotless i and capital sharp s kept their own key.
        var plain = AddLegacyUser("pt-dirk", "PT-DIRK");
        var dotless = AddLegacyUser("pt-dırk", "PT-DıRK");
        var sharp = AddLegacyUser("pt-straße", "PT-STRAßE");
        var capitalSharp = AddLegacyUser("pt-straẞe", "PT-STRAẞE");
        var log = new CapturingLogger<UsernameLookAlikeTests>();

        await using (var db = _db.Create()) await DatabaseSeeder.NormalizeUsernamesAsync(db, log);

        using var check = _db.Create();
        Assert.Equal("PT-DIRK", check.Users.Find(plain.Id)!.NormalizedUsername);
        Assert.Equal("PT-DIRK#" + dotless.Id, check.Users.Find(dotless.Id)!.NormalizedUsername);
        Assert.Equal("PT-STRAßE", check.Users.Find(sharp.Id)!.NormalizedUsername);
        Assert.Equal("PT-STRAßE#" + capitalSharp.Id, check.Users.Find(capitalSharp.Id)!.NormalizedUsername);
        Assert.Equal(2, log.Entries.Count(e => e.Level == LogLevel.Warning));
    }
}
