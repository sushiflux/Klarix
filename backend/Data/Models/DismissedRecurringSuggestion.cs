namespace Klarix.Api.Data.Models;

// Ein vom Nutzer explizit abgelehnter Wiederkehrend-Vorschlag (RecurringSuggestionService).
// Schlüssel ist Pattern+Amount statt einer Transaktions-ID, da sich ein Vorschlag über mehrere
// einzelne Transaktionen erstreckt und keine davon eindeutig "die" Quelle ist.
public class DismissedRecurringSuggestion
{
    public int      Id        { get; set; }
    public int      UserId    { get; set; }
    public string   Pattern   { get; set; } = "";
    public decimal  Amount    { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;
}
