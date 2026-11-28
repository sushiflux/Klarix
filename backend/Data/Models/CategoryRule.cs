namespace Klarix.Api.Data.Models;

public class CategoryRule
{
    public int      Id         { get; set; }
    public int      UserId     { get; set; }
    public string   Pattern    { get; set; } = "";
    public int?     CategoryId { get; set; }
    public int      MatchCount { get; set; } = 1;
    public DateTime LastUsed   { get; set; } = DateTime.UtcNow;

    public ApplicationUser? User     { get; set; }
    public Category?        Category { get; set; }
}
