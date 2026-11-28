using System.Text.Json.Serialization;

namespace Klarix.Api.Data.Models;

public class WebAuthnCredential
{
    public int      Id             { get; set; }
    public int      UserId         { get; set; }
    public byte[]   CredentialId   { get; set; } = [];
    public byte[]   PublicKey      { get; set; } = [];
    public uint     SignCount      { get; set; }
    public string   Name           { get; set; } = "";
    // true = Discoverable/Resident-Key-Credential, kann auch für den passwortlosen Login
    // (Passkey) genutzt werden, nicht nur als zweiter Faktor.
    public bool     IsDiscoverable { get; set; }
    public Guid     AaGuid         { get; set; }
    public DateTime CreatedAt      { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt    { get; set; }

    [JsonIgnore] public ApplicationUser User { get; set; } = null!;
}
