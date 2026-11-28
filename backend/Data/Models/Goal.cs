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
    public DateTime CreatedAt     { get; set; } = DateTime.UtcNow;

    public ApplicationUser? User { get; set; }
}
