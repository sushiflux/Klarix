using System.Security.Claims;
using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Localization;
using Klarix.Api.Security;
using Klarix.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace Klarix.Api.Controllers;

[ApiController]
[Route("api/bank-connections")]
[Authorize]
public class BankConnectionsController(
    IDbContextFactory<AppDbContext> factory,
    EncryptionService encryption,
    BankSyncService syncSvc,
    SyncStateService syncStates,
    IServiceScopeFactory scopeFactory,
    ActivityLogService log,
    FinTsAddressGuard addressGuard,
    ILogger<BankConnectionsController> logger) : ApiControllerBase
{
    // FinTS endpoints are public HTTPS servers. Requiring an absolute https URL keeps the server
    // from being pointed at plain-HTTP or non-HTTP targets (credentials would travel unencrypted).
    private static AppError? ValidateFinTsUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(u.Host)
            ? null
            : new AppError(ErrorCodes.ValidationFailed, Messages.Bank.UrlNotHttps);

    // Format first, then the address check (SSRF guard, see FinTsAddressGuard): the host is
    // resolved here and every address must be a public one.
    private async Task<AppError?> CheckFinTsUrlAsync(string? url) =>
        ValidateFinTsUrl(url) ?? await addressGuard.CheckUrlAsync(url!, HttpContext.RequestAborted);

    private int    UserId   => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string UserName => User.FindFirst("name")?.Value ?? "";

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.BankConnections
            .Where(bc => bc.UserId == UserId)
            .Select(bc => new
            {
                bc.Id, bc.BankName, bc.BlzCode, bc.FinTsUrl, bc.CreatedAt, bc.Bic,
                Accounts = bc.Accounts.Select(bca => new
                {
                    bca.Id, bca.AccountId,
                    bca.BankAccountNumber, bca.Iban, bca.Bic, bca.SubAccount,
                    bca.LastSync, bca.SyncStatus, bca.LastError, bca.LastErrorEn, bca.LastErrorCode,
                    bca.LastBankBalance, bca.LastPendingAmount, bca.LastUpcomingAmount, bca.LastImportedCount,
                    bca.IsActive,
                }),
            })
            .ToListAsync();
        // Sorted in memory: SQLite would sort names by bytes (see TextOrder).
        rows = rows.OrderBy(bc => bc.BankName, TextOrder.Comparer).ThenBy(bc => bc.Id).ToList();

        // The last failure is stored in both languages when it happens; the one of this request is
        // returned as "lastError". Failures stored before the English text existed stay German.
        var english = Language == UiLanguage.En;
        var list = rows.Select(bc => new
        {
            bc.Id, bc.BankName, bc.BlzCode, bc.FinTsUrl, bc.CreatedAt, bc.Bic,
            Accounts = bc.Accounts.Select(bca => new
            {
                bca.Id, bca.AccountId,
                bca.BankAccountNumber, bca.Iban, bca.Bic, bca.SubAccount,
                bca.LastSync, bca.SyncStatus,
                LastError = english && bca.LastErrorEn is not null ? bca.LastErrorEn : bca.LastError,
                bca.LastErrorCode,
                bca.LastBankBalance, bca.LastPendingAmount, bca.LastUpcomingAmount, bca.LastImportedCount,
                bca.IsActive,
            }).ToList(),
        });
        return Ok(list);
    }

    // Legt Bankverbindung + Konto in einem Rutsch an — keine Kontenlisten-Abfrage bei der Bank
    // (client.Accounts()) mehr nötig, IBAN kommt direkt vom Nutzer. Das umgeht das kaputte
    // HIUPD-Segment-Parsing (siehe BankConnection-Kommentar) nicht nur beim Sync, sondern
    // strukturell schon bei der Ersteinrichtung.
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] BankConnectionRequest req)
    {
        if (await CheckFinTsUrlAsync(req.FinTsUrl) is { } urlError) return Fail(urlError);
        if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Pin))
            return BadRequestError(ErrorCodes.ValidationFailed, Messages.Bank.CredentialsRequired);
        await using var db = await factory.CreateDbContextAsync();

        // Whitespace in der IBAN (aus der üblichen "DE00 0000 ..."-Anzeige-Formatierung oder
        // Copy-Paste) führt beim HKKAZ-Transaktionsabruf zu 9210 "Datenelement ist inhaltlich
        // ungültig" — reproduziert und verifiziert. Das Frontend bereinigt bereits beim Eintippen,
        // hier zusätzlich defensiv normalisiert, falls die API direkt angesprochen wird.
        var iban = string.IsNullOrWhiteSpace(req.Iban) ? null : req.Iban.Replace(" ", "").ToUpperInvariant();
        var bic  = string.IsNullOrWhiteSpace(req.Bic)  ? null : req.Bic.Replace(" ", "").ToUpperInvariant();

        var conn = new BankConnection
        {
            UserId            = UserId,
            BankName          = req.BankName,
            BlzCode           = req.BlzCode,
            FinTsUrl          = req.FinTsUrl,
            Bic               = bic,
            EncryptedUsername = encryption.Encrypt(req.Username),
            EncryptedPin      = encryption.Encrypt(req.Pin),
        };
        db.BankConnections.Add(conn);
        await db.SaveChangesAsync(); // Id wird für BankConnectionAccount gebraucht

        // Nur das allererste Konto des Nutzers wird IsDefault.
        var hasAnyAccount = await db.Accounts.AnyAsync(x => x.UserId == UserId);

        var account = new Account
        {
            UserId    = UserId,
            Name      = string.IsNullOrWhiteSpace(req.AccountName)
                ? (iban is { Length: >= 4 } ? $"Konto {iban[^4..]}" : "Konto")
                : req.AccountName.Trim(),
            Type      = AccountType.Girokonto,
            Color     = string.IsNullOrWhiteSpace(req.AccountColor) ? "#6366f1" : req.AccountColor,
            IsDefault = !hasAnyAccount,
        };
        db.Accounts.Add(account);
        await db.SaveChangesAsync(); // Id wird für BankConnectionAccount gebraucht

        db.BankConnectionAccounts.Add(new BankConnectionAccount
        {
            BankConnectionId  = conn.Id,
            AccountId         = account.Id,
            BankAccountNumber = "",
            Iban              = iban,
            Bic               = bic,
        });
        await db.SaveChangesAsync();

        await log.LogAsync(UserId, UserName, LogActions.BankConnectionAdded, LogCategories.Data);

        return Ok(new { conn.Id, conn.BankName, conn.BlzCode, conn.FinTsUrl, conn.CreatedAt, conn.Bic, Account = account });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] BankConnectionRequest req)
    {
        await using var db = await factory.CreateDbContextAsync();
        var conn = await db.BankConnections
            .Include(bc => bc.Accounts)
            .FirstOrDefaultAsync(bc => bc.Id == id && bc.UserId == UserId);
        if (conn is null) return NotFoundError(Messages.Bank.ConnectionNotFound);
        // An unchanged URL is not resolved again here; every sync checks it anyway.
        if (ValidateFinTsUrl(req.FinTsUrl) is { } urlError) return Fail(urlError);
        if (!string.Equals(req.FinTsUrl, conn.FinTsUrl, StringComparison.Ordinal) &&
            await addressGuard.CheckUrlAsync(req.FinTsUrl, HttpContext.RequestAborted) is { } addressError)
            return Fail(addressError);

        conn.BankName  = req.BankName;
        conn.BlzCode   = req.BlzCode;
        conn.FinTsUrl  = req.FinTsUrl;
        if (!string.IsNullOrWhiteSpace(req.Bic))
            conn.Bic = req.Bic.Replace(" ", "").ToUpperInvariant();

        if (!string.IsNullOrWhiteSpace(req.Username))
            conn.EncryptedUsername = encryption.Encrypt(req.Username);
        if (!string.IsNullOrWhiteSpace(req.Pin))
            conn.EncryptedPin = encryption.Encrypt(req.Pin);

        if (!string.IsNullOrWhiteSpace(req.Iban))
        {
            var bca = conn.Accounts.FirstOrDefault();
            if (bca is not null) bca.Iban = req.Iban.Replace(" ", "").ToUpperInvariant();
        }

        await db.SaveChangesAsync();
        return Ok(new { conn.Id, conn.BankName, conn.BlzCode, conn.FinTsUrl, conn.CreatedAt, conn.Bic });
    }

    // Löscht die Bankverbindung UND ihr zugeordnetes Konto samt Transaktionen — im 1:1-Modell gibt
    // es kein sinnvolles Szenario mehr, in dem eine Verbindung ohne ihr Konto (oder umgekehrt)
    // bestehen bleiben sollte.
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var conn = await db.BankConnections
            .Include(bc => bc.Accounts)
            .FirstOrDefaultAsync(bc => bc.Id == id && bc.UserId == UserId);
        if (conn is null) return NotFoundError(Messages.Bank.ConnectionNotFound);

        var accountIds = conn.Accounts
            .Where(bca => bca.AccountId.HasValue)
            .Select(bca => bca.AccountId!.Value)
            .ToList();

        if (accountIds.Count > 0)
        {
            await db.Transactions
                .Where(t => t.AccountId != null && accountIds.Contains(t.AccountId.Value) && t.UserId == UserId)
                .ExecuteDeleteAsync();
            await db.RecurringTransactions
                .Where(rt => rt.AccountId != null && accountIds.Contains(rt.AccountId.Value) && rt.UserId == UserId)
                .ExecuteDeleteAsync();
            await db.Accounts
                .Where(a => accountIds.Contains(a.Id) && a.UserId == UserId)
                .ExecuteDeleteAsync();
        }

        db.BankConnections.Remove(conn);
        await db.SaveChangesAsync();
        await log.LogAsync(UserId, UserName, LogActions.BankConnectionDeleted, LogCategories.Data);
        return NoContent();
    }

    // ── Async sync with TAN support ──────────────────────────

    [HttpPost("{id:int}/sync")]
    public async Task<IActionResult> Sync(int id)
    {
        var result = await syncSvc.SyncAsync(id, UserId, UserName);
        if (!result.Success)
            return BadRequestError(result.ErrorCode ?? ErrorCodes.BankSyncFailed, result.Error ?? Messages.Bank.SyncFailed);
        return Ok(new { imported = result.Imported });
    }

    [HttpPost("{id:int}/sync/start")]
    public async Task<IActionResult> StartSync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var conn = await db.BankConnections.FirstOrDefaultAsync(bc => bc.Id == id && bc.UserId == UserId);
        if (conn is null) return NotFoundError(Messages.Bank.ConnectionNotFound);

        var (key, state) = syncStates.Create(UserId, id);
        int  capturedUserId   = UserId;
        string capturedUserName = UserName;

        _ = Task.Run(async () =>
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var svc    = scope.ServiceProvider.GetRequiredService<BankSyncService>();
                var result = await svc.SyncAsync(id, capturedUserId, capturedUserName, state);

                state.Status   = result.Success ? "Success" : "Error";
                state.Imported = result.Imported;
                state.Error    = result.Error;
                state.ErrorCode = result.Success ? null : result.ErrorCode ?? ErrorCodes.BankSyncFailed;
            }
            catch (Exception ex)
            {
                // SyncAsync already maps its own failures; this is only reached for failures
                // outside of it (scope/DI). Raw text stays in the log.
                var errorId = ApiError.NewErrorId();
                logger.LogError(ex, "Fehler-ID {ErrorId}: Hintergrund-Sync für Verbindung {ConnectionId} abgebrochen.", errorId, id);
                state.Status = "Error";
                state.Error  = Messages.Bank.Unexpected.With(errorId);
                state.ErrorCode = ErrorCodes.BankSyncFailed;
            }
        });

        return Ok(new { syncKey = key });
    }

    [HttpGet("{id:int}/sync/{key}")]
    public IActionResult GetSyncStatus(int id, string key)
    {
        var state = syncStates.Get(key, UserId, id);
        if (state is null) return NotFoundError(Messages.Bank.SyncNotFound);
        return Ok(new
        {
            state.Status,
            state.TanMedium,
            state.Imported,
            Error = state.Error?.In(Language),
            state.ErrorCode,
            state.AccountIndex,
            state.AccountTotal,
        });
    }

    [HttpPost("{id:int}/sync/{key}/tan")]
    public IActionResult SubmitTan(int id, string key, [FromBody] TanSubmit req)
    {
        var state = syncStates.Get(key, UserId, id);
        if (state is null) return NotFoundError(Messages.Bank.SyncNotFound);
        state.TanTcs.TrySetResult(req.Tan ?? "");
        state.Status = "Running";
        return Ok();
    }

    [HttpDelete("{id:int}/sync/{key}")]
    public IActionResult CancelSync(int id, string key)
    {
        var state = syncStates.Get(key, UserId, id);
        if (state is null) return NotFoundError(Messages.Bank.SyncNotFound);
        state.TanTcs.TrySetResult("");
        syncStates.Remove(key);
        return NoContent();
    }
}

public record TanSubmit([StringLength(FieldRules.CodeMaxLength, ErrorMessage = ModelMsg.MaxLen)] string? Tan);

// Iban/AccountName/AccountColor nur beim Create relevant (Iban zusätzlich optional beim Update,
// um sie nachträglich korrigieren zu können, z.B. bei einem Tippfehler). AccountNumber/Name/Color
// als string? statt string: ASP.NET Core's [ApiController]-Modellvalidierung lehnt einen
// non-nullable string-Parameter bei null (nicht nur bei fehlendem Feld) automatisch mit 400 ab,
// BEVOR die Action-Methode überhaupt läuft — beobachtet und behoben in einer früheren Session,
// hier von vornherein vermieden.
public record BankConnectionRequest(
    [StringLength(FieldRules.NameMaxLength, ErrorMessage = ModelMsg.MaxLen)] string  BankName,
    [Range(0, 99999999, ErrorMessage = ModelMsg.BlzDigits)] int     BlzCode,
    [StringLength(500, ErrorMessage = ModelMsg.MaxLen)] string  FinTsUrl,
    [StringLength(FieldRules.SecretFieldMaxLength, ErrorMessage = ModelMsg.MaxLen)] string  Username,
    [StringLength(FieldRules.SecretFieldMaxLength, ErrorMessage = ModelMsg.MaxLen)] string  Pin,
    [StringLength(11, ErrorMessage = ModelMsg.MaxLen)] string? Bic = null,
    [StringLength(42, ErrorMessage = ModelMsg.MaxLen)] string? Iban = null,
    [StringLength(FieldRules.NameMaxLength, ErrorMessage = ModelMsg.MaxLen)] string? AccountName = null,
    [StringLength(FieldRules.ColorMaxLength, ErrorMessage = ModelMsg.MaxLen)] string? AccountColor = null);
