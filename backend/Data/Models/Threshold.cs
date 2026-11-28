namespace Klarix.Api.Data.Models;

public class Threshold
{
    public int    Id     { get; set; }
    public int    UserId { get; set; }
    public string Metric { get; set; } = "";  // "cpu" | "ram" | "drive:/<name>"
    public int     Warn  { get; set; } = 60;
    public int     Crit  { get; set; } = 80;
    public string? Alias { get; set; }

    public ApplicationUser? User { get; set; }
}
