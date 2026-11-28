using System.Text.Json.Serialization;
namespace Klarix.Api.Data.Models;

public class Debt
{
    public int    Id              { get; set; }
    public int    UserId          { get; set; }
    // Never bound from or written to JSON: a nested "user" object in a request body would
    // otherwise be inserted by EF as a new account (with role and password hash chosen by the caller).
    [JsonIgnore] public ApplicationUser User  { get; set; } = null!;
    public string  Name           { get; set; } = "";
    public decimal OriginalAmount  { get; set; }
    public decimal RemainingAmount { get; set; }
    public decimal  InterestRate      { get; set; }        // annual %, regular
    public decimal? IntroInterestRate { get; set; }        // annual %, intro period (optional)
    public int?     IntroMonths       { get; set; }        // how many months intro rate applies
    public decimal  MonthlyPayment    { get; set; }
    public DateOnly StartDate      { get; set; }
    public int?    LenderId        { get; set; }
    public Lender? Lender          { get; set; }
    public string? Notes           { get; set; }
    public string  Color           { get; set; } = "#6366f1";
    public DateTime CreatedAt      { get; set; } = DateTime.UtcNow;
}
