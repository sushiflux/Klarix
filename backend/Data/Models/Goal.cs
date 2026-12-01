namespace Klarix.Api.Data.Models;

public class Goal
{
    public int      Id            { get; set; }
    public int      UserId        { get; set; }
    public string   Name          { get; set; } = "";
    public decimal  TargetAmount  { get; set; }
    public decimal  CurrentAmount { get; set; }
    public DateTime? Deadline     { get; set; }
    public string   Color         { get; set; } = "#6366f1";
    public string   Icon          { get; set; } = "savings";
    public string   Notes         { get; set; } = "";
    // Optional: the goal belongs to one account. Null = no account, the goal shows for every account.
    // Deleting the account keeps the goal (FK SET NULL, AppDbContext). No navigation property on
    // purpose: the entity is serialized as the API response.
    public int?     AccountId     { get; set; }
    public DateTime CreatedAt     { get; set; } = DateTime.UtcNow;

    public ApplicationUser? User { get; set; }
}
