using System.Text.Json.Serialization;
namespace Klarix.Api.Data.Models;

public class Budget
{
    public int     Id            { get; set; }
    public int     UserId        { get; set; }
    public int     CategoryId    { get; set; }
    public decimal PlannedAmount { get; set; }
    public int     Month         { get; set; }
    public int     Year          { get; set; }

    // Never bound from or written to JSON: a nested "user" object in a request body would

    // otherwise be inserted by EF as a new account (with role and password hash chosen by the caller).

    [JsonIgnore] public ApplicationUser? User     { get; set; }
    public Category?        Category { get; set; }
}
