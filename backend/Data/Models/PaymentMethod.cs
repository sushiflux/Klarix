using System.Text.Json.Serialization;
namespace Klarix.Api.Data.Models;

public class PaymentMethod
{
    public int    Id     { get; set; }
    public int    UserId { get; set; }
    public string Name   { get; set; } = "";
    public string Icon   { get; set; } = "credit_card";
    public string Color  { get; set; } = "#6366f1";

    // Never bound from or written to JSON: a nested "user" object in a request body would

    // otherwise be inserted by EF as a new account (with role and password hash chosen by the caller).

    [JsonIgnore] public ApplicationUser? User { get; set; }
}
