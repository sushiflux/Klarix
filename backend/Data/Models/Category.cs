using System.Text.Json.Serialization;

namespace Klarix.Api.Data.Models;

public class Category
{
    public int    Id        { get; set; }
    public int    UserId    { get; set; }
    public string Name      { get; set; } = "";
    public string Color     { get; set; } = "#51c273";
    public string Icon      { get; set; } = "receipt";
    public bool   IsDefault { get; set; }

    // 2-Ebenen-Hierarchie (Oberkategorie -> Unterkategorie, z.B. "Games" -> "Steam"). Ein Kind
    // kann selbst keine Kinder haben (Validierung in CategoryService), daher genügt ein einzelnes
    // nullable Feld statt eines Pfad-/Tiefenfelds.
    public int?  ParentCategoryId { get; set; }

    // Reverse navs — see Account.Transactions for why these must stay JsonIgnore
    // (EF change-tracker fixup + no guard = O(n²) response blowup).
    [JsonIgnore] public ApplicationUser? User         { get; set; }
    [JsonIgnore] public List<Transaction> Transactions { get; set; } = [];
    [JsonIgnore] public List<Budget>      Budgets      { get; set; } = [];
    [JsonIgnore] public Category?        ParentCategory { get; set; }
    [JsonIgnore] public List<Category>   Children       { get; set; } = [];
}
