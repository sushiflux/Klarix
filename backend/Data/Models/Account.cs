using System.Text.Json.Serialization;

namespace Klarix.Api.Data.Models;

public class Account
{
    public int         Id        { get; set; }
    public int         UserId    { get; set; }
    public string      Name      { get; set; } = "";
    public AccountType Type      { get; set; }
    public string      Color     { get; set; } = "#6366f1";
    public bool        IsDefault      { get; set; }
    public decimal     CurrentBalance { get; set; }

    [JsonIgnore] public ApplicationUser?  User         { get; set; }
    // Reverse nav — EF's change-tracker fixup populates this whenever multiple
    // Transactions for this Account are tracked in the same context (e.g. loading
    // "all transactions" with .Include(t => t.Account)), which without JsonIgnore
    // serializes every sibling transaction (each re-embedding this same list) —
    // an O(n²) response blowup. Never needed in API responses; the API always
    // nests Account under Transaction, never the other way round.
    [JsonIgnore] public List<Transaction> Transactions { get; set; } = [];
}
