namespace Klarix.Api.Hosting;

// Which edition this process runs as, for the few places that differ (window guard, first setup, endpoints that exist in
// one edition only, passkeys). Registered as a singleton in both editions.
public sealed class EditionContext(KlarixEdition edition)
{
    // Passkeys in the Windows program. WebAuthn takes a domain as relying-party id, and the program is served from the IP
    // literal 127.0.0.1 (exact-Host rule of the window guard), which browsers do not accept as one. Until a real check in the
    // program window shows otherwise, passkey sign-in and enrolment are hidden there; TOTP stays. This is the one switch.
    public const bool PasskeysInDesktop = false;

    public static readonly EditionContext Server = new(KlarixEdition.Server);

    public KlarixEdition Edition { get; } = edition;

    public bool IsDesktop => Edition == KlarixEdition.Desktop;

    // The value of "edition" in GET /api/version.
    public string Name => IsDesktop ? "desktop" : "server";

    public bool PasskeysAvailable => !IsDesktop || PasskeysInDesktop;

    // A first setup needs the one-time code from the data folder on the server. The program needs none: only its own
    // window (per-run cookie of the window guard) reaches the API at all.
    public bool SetupCodeRequired => !IsDesktop;
}
