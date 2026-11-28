using System.Text.Json.Serialization;
namespace Klarix.Api.Data.Models;

public class Lender
{
    public int    Id     { get; set; }
    public int    UserId { get; set; }
    public string Name   { get; set; } = "";
    public string Icon   { get; set; } = "account_balance";
    public string Color  { get; set; } = "#0ea5e9";

    // Never bound from or written to JSON: a nested "user" object in a request body would

    // otherwise be inserted by EF as a new account (with role and password hash chosen by the caller).

    [JsonIgnore] public ApplicationUser? User { get; set; }
}
