using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Sqlite;

// "Dismiss a suggestion" stores nothing new when a dismissal of the same pattern within 2 % of the amount exists. The check
// runs in SQL; it was rewritten from Math.Abs (not translatable by SQLite) into two comparisons with the same meaning.
public class RecurringDismissTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly ApplicationUser _user;
    private readonly RecurringSuggestionService _service;

    public RecurringDismissTests()
    {
        _user = _db.AddUser("dismiss-user");
        _service = new RecurringSuggestionService(_db.Factory);
    }

    public void Dispose() => _db.Dispose();

    private int Count(string pattern)
    {
        using var db = _db.Create();
        return db.DismissedRecurringSuggestions.Count(d => d.UserId == _user.Id && d.Pattern == pattern);
    }

    [Theory]
    [InlineData("102.00", 1)]   // exactly 2 % above 100: inside
    [InlineData("98.00", 1)]    // exactly 2 % below: inside
    [InlineData("102.01", 2)]   // just outside
    [InlineData("97.99", 2)]
    [InlineData("100.00", 1)]
    public async Task A_dismissal_within_two_percent_is_not_stored_twice(string stored, int expectedRows)
    {
        _db.Add(new DismissedRecurringSuggestion { UserId = _user.Id, Pattern = "streaming abo", Amount = decimal.Parse(stored, System.Globalization.CultureInfo.InvariantCulture) });

        await _service.DismissAsync(_user.Id, "streaming abo", 100m);

        Assert.Equal(expectedRows, Count("streaming abo"));
    }

    [Fact]
    public async Task A_negative_amount_never_matches_as_before()
    {
        _db.Add(new DismissedRecurringSuggestion { UserId = _user.Id, Pattern = "miete", Amount = -100m });

        await _service.DismissAsync(_user.Id, "miete", -100m);

        Assert.Equal(2, Count("miete"));
    }

    [Fact]
    public async Task Another_pattern_or_user_is_not_counted()
    {
        var other = _db.AddUser("other-user");
        _db.Add(new DismissedRecurringSuggestion { UserId = other.Id, Pattern = "fitness", Amount = 30m });
        _db.Add(new DismissedRecurringSuggestion { UserId = _user.Id, Pattern = "fitness studio", Amount = 30m });

        await _service.DismissAsync(_user.Id, "fitness", 30m);

        Assert.Equal(1, Count("fitness"));
    }
}
