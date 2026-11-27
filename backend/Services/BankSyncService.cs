using Fluxo.Api.Data;
using Fluxo.Api.Data.Models;
using Fluxo.Api.Security;
using libfintx.FinTS;
using libfintx.FinTS.Data;
using Microsoft.EntityFrameworkCore;
using FluxoTransaction = Fluxo.Api.Data.Models.Transaction;

namespace Fluxo.Api.Services;

// ErrorCode is the stable API error code (bank.*) belonging to Error; null on success.
public record BankSyncResult(bool Success, string? Error, int Imported, string? ErrorCode = null);

// Raised for failures the app describes itself (bank answer codes, missing data). Its message is
// safe to show and store; every other exception is replaced by a generic text with an error id.
public sealed class BankSyncException(string message, string code = ErrorCodes.BankSyncFailed) : Exception(message)
{
    public string Code { get; } = code;
}

public class BankSyncService(
    IDbContextFactory<AppDbContext> factory,
    EncryptionService encryption,
    ActivityLogService log,
    MlCategoryService mlCategoryService,
    IConfiguration config,
    ILogger<BankSyncService> logger,
    ILoggerFactory loggerFactory,
    FinTsAddressGuard addressGuard,
    FinTsEgressProxy egressProxy)
{
    // Diagnostics only: the complete raw bank answer contains every booking of the period, so it
    // is logged only when an operator switches this on explicitly (BankSync__LogRawResponses=true)
    // and the log level for this class is Debug.
    private bool LogRawResponses => string.Equals(config["BankSync:LogRawResponses"], "true", StringComparison.OrdinalIgnoreCase);

    // IBAN/account numbers in logs only as the last four characters.
    private static string Mask(string? value) =>
        string.IsNullOrEmpty(value) ? "" : value.Length <= 4 ? "****" : "****" + value[^4..];

    // Message stored in BankConnectionAccount.LastError and returned to the user. Raw exception
    // text stays in the server log, referenced by the error id.
    private BankFailure Describe(Exception ex, int connectionId, string? finTsUrl)
    {
        if (ex is BankSyncException known) return new BankFailure(known.Code, known.Message);
        // A tunnel the egress proxy refused or could not open: libfintx only sees "proxy tunnel
        // failed", the proxy recorded the real cause for this target.
        if (BankFailureClassifier.IsProxyTunnelFailure(ex) &&
            Uri.TryCreate(finTsUrl, UriKind.Absolute, out var target) &&
            egressProxy.TakeFailure(target.Host, target.Port) is { } cause)
            ex = cause;
        if (BankFailureClassifier.Classify(ex, finTsUrl) is { } failure) return failure;

        var errorId = ApiError.NewErrorId();
        logger.LogError(ex, "Fehler-ID {ErrorId}: unerwarteter Fehler beim Bank-Sync (Verbindung {ConnectionId}).", errorId, connectionId);
        return new BankFailure(ErrorCodes.BankSyncFailed,
            $"Unerwarteter Fehler beim Bank-Abruf (Fehler-ID {errorId}). Details stehen im Server-Log.");
    }

    public async Task<BankSyncResult> SyncAsync(int connectionId, int userId, string userName, SyncState? syncState = null)
    {
        await using var db = await factory.CreateDbContextAsync();

        var conn = await db.BankConnections
            .Include(bc => bc.Accounts)
            .FirstOrDefaultAsync(bc => bc.Id == connectionId && bc.UserId == userId);

        if (conn is null)
            return new BankSyncResult(false, "Verbindung nicht gefunden", 0);

        var targets = conn.Accounts.Where(a => a.IsActive).ToList();
        if (targets.Count == 0)
            return new BankSyncResult(false, "Kein Fluxo-Konto verknüpft", 0);

        foreach (var bca in targets) bca.SyncStatus = BankSyncStatus.Running;
        await db.SaveChangesAsync();

        try
        {
            // SSRF guard: the address is checked again right before the bank is contacted (it may
            // have been stored before the check existed, or its DNS answer may have changed). The
            // connection itself then only goes to an address the egress proxy checked once more.
            if (await addressGuard.CheckUrlAsync(conn.FinTsUrl) is { } refused)
                throw new BankSyncException(refused.Message, refused.Code);

            string username, pin;
            try
            {
                username = encryption.Decrypt(conn.EncryptedUsername);
                pin      = encryption.Decrypt(conn.EncryptedPin);
            }
            catch (Exception)
            {
                // Only the two Decrypt calls are inside this try. Decided here, at the one place that decrypts, so a FormatException of the FinTS
                // library later on is never mistaken for an unreadable credential.
                throw new BankSyncException(
                    "Die gespeicherten Bank-Zugangsdaten lassen sich nicht entschlüsseln (wurde Encryption:Key geändert?). Bitte die Zugangsdaten neu eingeben.",
                    ErrorCodes.BankCredentialsUnreadable);
            }

            // Account/Iban/Bic/SubAccount werden PRO KONTO-ITERATION weiter unten gesetzt (nicht
            // hier), da eine Verbindung mehrere Konten bedienen kann — siehe die ausführliche
            // Begründung direkt vor client.activeAccount = null in der foreach-Schleife.
            var details = new ConnectionDetails
            {
                Blz          = conn.BlzCode,
                UserId       = username,
                Pin          = pin,
                Url          = conn.FinTsUrl,
                FinTSVersion = FinTsVersion.v300,
            };

            // Own logger factory: without one libfintx writes a log file per client into the home
            // folder of the process user, named by the second, so two syncs starting in the same
            // second fail with an IOException (and a read-only home folder fails every sync).
            var client    = new FinTsClient(details, loggerFactory: loggerFactory);
            var tanDialog = BuildTanDialog(client, syncState, connectionId);

            var syncResult = await client.Synchronization();
            if (!syncResult.IsSuccess)
                throw Rejected(syncResult.Messages, "Synchronisation mit der Bank fehlgeschlagen");

            var rules = await db.CategoryRules
                .Where(r => r.UserId == userId && r.CategoryId != null)
                .Select(r => new CategoryRuleInfo(r.Pattern, r.CategoryId!.Value, r.MatchCount, r.LastUsed))
                .ToListAsync();

            // Imported bookings without a matching rule land in the user's own "Keine Kategorie".
            int? unbekanntId = await DatabaseSeeder.FindUnbekanntCategoryIdAsync(db, userId);

            var totalImported = 0;
            BankFailure? firstFailure = null;
            var accountIndex  = 0;
            foreach (var bca in targets)
            {
                accountIndex++;
                // Für den TAN-Dialog im Frontend: "Konto 3 von 6" statt einer nicht erklärten,
                // wiederholten Bestätigungsanfrage — jedes Konto braucht laut FinTS einen eigenen
                // client.Transactions()-Aufruf/Dialog, siehe Kommentar unten bei AccountNumber.
                if (syncState is not null)
                {
                    syncState.AccountIndex = accountIndex;
                    syncState.AccountTotal = targets.Count;
                }

                // libfintx' eigener HIUPD-Parser (UPD.ParseAccounts) liefert für manche DKB-Konten
                // (insbesondere Gemeinschaftskonten) kaputte AccountInformation-Felder — beobachtet
                // und per Live-Sync verifiziert: mal fehlt AccountNumber komplett (die Bank liefert
                // eine nicht rein-numerische Kennung, auf die UPD.ParseAccounts' Regex
                // "(\d+):(.*?):280:(\d+)" nicht matcht), mal ist SubAccountFeature ein Base64-artiger
                // String statt einer normalen Unterkonto-Kennung. Ein darauf aufbauendes
                // client.activeAccount führt beim Transaktionsabruf (HKKAZ) durchgängig zu
                // 9050/9160("Datenelement fehlt")/9210("...ungültig") — auch wenn AccountNumber/
                // AccountIban im Einzelfall korrekt aussehen (SubAccountFeature war dort das
                // eigentliche Problem). Ein BIC-Fallback allein behob es NICHT (getestet, verworfen).
                //
                // Fix (und seitdem der einzige Weg, wie Fluxo Kontodaten für den Sync ermittelt):
                // HKKAZ.Init_HKKAZ und HKSAL.Init_HKSAL haben beide bereits eingebaut einen zweiten,
                // vom HIUPD-Parsing komplett unabhängigen Zuordnungspfad — ist client.activeAccount
                // null, bauen sie ihr AccountInformation-Objekt stattdessen direkt aus
                // client.ConnectionDetails (Account/Iban/Bic/SubAccount/Blz), siehe
                // ResolveAccountForHkkaz bzw. der äquivalente Inline-Check in Init_HKSAL (per
                // Decompile verifiziert, nicht angenommen). Wir befüllen ConnectionDetails also mit
                // unseren EIGENEN, vom Nutzer beim Anlegen direkt eingetippten Werten
                // (BankConnectionAccount.BankAccountNumber/Iban/Bic/SubAccount, siehe
                // BankConnectionsController.Create) und lassen activeAccount bewusst null — es gibt
                // seit dem Rückbau auf "eine BankConnection pro Konto" gar keinen client.Accounts()-
                // Aufruf mehr, dessen HIUPD-Antwort man überhaupt matchen könnte.
                // client.ConnectionDetails ist dasselbe Objekt über alle Schleifen-Iterationen
                // hinweg (eine BankConnection hat praktisch immer nur 1 Konto, aber das
                // Datenmodell erlaubt technisch weiterhin mehrere) — activeAccount muss explizit
                // auf null zurückgesetzt werden, sonst würde ein in einer früheren Iteration
                // gesetzter Wert weiterwirken.
                client.activeAccount = null;
                if (!string.IsNullOrWhiteSpace(bca.BankAccountNumber))
                    details.Account = bca.BankAccountNumber;
                details.Iban       = bca.Iban;
                details.Bic        = !string.IsNullOrWhiteSpace(bca.Bic) ? bca.Bic : conn.Bic;
                details.SubAccount = bca.SubAccount?.ToString();

                logger.LogDebug(
                    "Sync (Verbindung {ConnectionId}, Konto {BcaId}): ConnectionDetails für HKKAZ/HKSAL gesetzt — Account='{Account}', Iban='{Iban}', Bic='{Bic}', SubAccount='{SubAccount}'.",
                    connectionId, bca.Id, Mask(details.Account), Mask(details.Iban), details.Bic, details.SubAccount);

                try
                {
                    var imported = await SyncOneAccountAsync(db, client, tanDialog, bca, userId, rules, unbekanntId, connectionId);
                    totalImported += imported;
                    bca.SyncStatus    = BankSyncStatus.Success;
                    bca.LastError     = null;
                    bca.LastErrorCode = null;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Sync (Verbindung {ConnectionId}, Konto {BcaId}) fehlgeschlagen.", connectionId, bca.Id);
                    bca.SyncStatus = BankSyncStatus.Error;
                    var failure = Describe(ex, connectionId, conn.FinTsUrl);
                    bca.LastError     = failure.Message;
                    bca.LastErrorCode = failure.Code;
                    firstFailure ??= failure;
                }
            }

            await db.SaveChangesAsync();

            // Every linked account failed: the sync as a whole failed and says why (before, this
            // answered "success, 0 imported" and the reason only showed up on the account).
            if (firstFailure is not null && targets.All(t => t.SyncStatus == BankSyncStatus.Error))
                return new BankSyncResult(false, firstFailure.Message, 0, firstFailure.Code);

            await log.LogAsync(userId, userName, LogActions.BankSynced, LogCategories.Data);

            return new BankSyncResult(true, null, totalImported);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Sync für Verbindung {ConnectionId} fehlgeschlagen.", connectionId);
            var failure = Describe(ex, connectionId, conn.FinTsUrl);
            var message = failure.Message;
            await using var dbErr = await factory.CreateDbContextAsync();
            var errAccounts = await dbErr.BankConnectionAccounts
                .Where(bca => bca.BankConnectionId == connectionId)
                .ToListAsync();
            foreach (var bca in errAccounts)
            {
                bca.SyncStatus    = BankSyncStatus.Error;
                bca.LastError     = message;
                bca.LastErrorCode = failure.Code;
            }
            await dbErr.SaveChangesAsync();
            return new BankSyncResult(false, message, 0, failure.Code);
        }
    }

    // Verarbeitet EIN zugeordnetes Konto — client.ConnectionDetails (Account/Iban/Bic/SubAccount)
    // muss vom Aufrufer bereits auf das richtige Bank-Konto gesetzt sein, client.activeAccount
    // bewusst null (siehe Kommentar in SyncAsync, warum das HIUPD-basierte activeAccount-Matching
    // hier nicht mehr verwendet wird). Rückgabe: Anzahl neu gebuchter (nicht vorgemerkter)
    // Transaktionen.
    private async Task<int> SyncOneAccountAsync(
        AppDbContext db, FinTsClient client, TANDialog tanDialog, BankConnectionAccount bca,
        int userId, List<CategoryRuleInfo> rules, int? unbekanntId, int connectionId)
    {
        // DateTime.UtcNow.Date als "bis heute" ist tückisch: der Container läuft in UTC, die Bank
        // prüft aber gegen deutsche Zeit — kurz nach Mitternacht (deutscher Zeit) ist es in UTC noch
        // der Vortag. Ein +1-Tag-Puffer auf UTC (frühere Version) behebt das zwar, überschießt aber
        // die restlichen ~22 Stunden des Tages ins Morgen — HKKAZ lehnt ein "to" in der Zukunft dann
        // mit Rückmeldung 9210 ("Datum muss in der Vergangenheit liegen") komplett ab. Korrekt ist,
        // direkt das aktuelle Datum in deutscher Zeit zu berechnen statt UTC blind zu verschieben.
        var germanNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        var from = bca.LastSync?.Date ?? germanNow.Date.AddDays(-90);
        var to   = germanNow.Date;
        logger.LogDebug("Sync-Zeitraum für Verbindung {ConnectionId}, Konto {BcaId}: {From} bis {To} (LastSync war {LastSync}).",
            connectionId, bca.Id, from, to, bca.LastSync);

        var transResult = await client.Transactions(tanDialog, from, to, false);
        if (!transResult.IsSuccess)
        {
            // Diagnose für 9160/9210 ("Datenelement fehlt/ungültig") — die Meldung selbst nennt nicht,
            // WELCHES Datenelement gemeint ist. RawData enthält die komplette rohe Bank-Antwort inkl.
            // aller HIRMS-Rückmeldungen mit Segment-/Elementreferenz (z.B. "9210::3:5" = Segment 3,
            // Element 5), das grenzt die Ursache ein, ohne weiter zu raten.
            if (LogRawResponses)
                logger.LogDebug("Sync (Verbindung {ConnectionId}, Konto {BcaId}): Transactions() RawData: {RawData}",
                    connectionId, bca.Id, transResult.RawData);
            logger.LogWarning("Sync (Verbindung {ConnectionId}, Konto {BcaId}): Transaktionsabruf abgelehnt: {Messages}",
                connectionId, bca.Id, FormatMessages(transResult.Messages, "(keine Rückmeldung)"));
            // Since libfintx 1.5.0 the approval loop ends after the number of status requests the bank allows (BPD,
            // HITANS#7) and the still pending answer comes back without its success messages.
            if (transResult.IsAuthenticationPending)
                throw ApprovalStillPending(transResult.Messages);
            throw Rejected(transResult.Messages, "Transaktionen konnten nicht abgerufen werden");
        }

        // HKKAZ (der Job hinter Transactions()) liefert bei Banken, die MT942 unterstützen, sowohl
        // gebuchte (MT940) als auch vorgemerkte/noch nicht gebuchte (MT942) Umsätze in EINER
        // Antwort mit — libfintx markiert Letztere über SwiftStatement.Pending. Kein zusätzlicher
        // Job, keine zusätzliche TAN nötig (anders als der zuvor entfernte separate CAMT.052-Abruf).
        var bookedStatements  = transResult.Data.Where(s => !s.Pending).ToList();
        var pendingStatements = transResult.Data.Where(s => s.Pending).ToList();
        logger.LogDebug(
            "Transactions() für Verbindung {ConnectionId}, Konto {BcaId}: {BookedCount} gebuchte, {PendingCount} vorgemerkte Statements ({PendingTxCount} Einzelpositionen).",
            connectionId, bca.Id, bookedStatements.Count, pendingStatements.Count,
            pendingStatements.Sum(s => s.SwiftTransactions.Count));

        var swiftTxns = bookedStatements
            .SelectMany(stmt => stmt.SwiftTransactions)
            .ToList();

        foreach (var s in bookedStatements)
            logger.LogDebug(
                "Statement (Verbindung {ConnectionId}, Konto {BcaId}): StartDate={StartDate} StartBalance={StartBalance} EndDate={EndDate} EndBalance={EndBalance}",
                connectionId, bca.Id, s.StartDate, s.StartBalance, s.EndDate, s.EndBalance);

        // Prefer the closing balance embedded in the MT940 statements.
        // A separate Balance() call is unreliable after a decoupled TAN flow
        // because the TAN is single-use and would already be consumed.
        decimal? bankBalance = bookedStatements
            .Where(s => s.EndBalance != 0)
            .OrderByDescending(s => s.EndDate)
            .Select(s => (decimal?)s.EndBalance)
            .FirstOrDefault();

        // HKSAL (client.Balance) öffnet einen EIGENEN FinTS-Dialog und löst damit eine zweite
        // starke Authentifizierung aus — bei App-Bestätigung also einen zweiten Push aufs Handy,
        // mitten im laufenden Sync. Genau das war der Grund, warum beim Einrichten zweimal in der
        // Banking-App bestätigt werden musste. Da der Saldo praktisch immer schon im MT940-
        // Auszug steht (s.o.), wird HKSAL nur noch als Fallback abgesetzt, wenn von dort keiner
        // kam — etwa bei einem neuen Konto ohne Umsätze im Abrufzeitraum. Dann läuft der Abruf
        // über denselben tanDialog wie der Umsatzabruf (nicht über einen No-op-Dialog, der die
        // Bestätigung sofort ins Leere laufen ließe).
        decimal? pendingAmount  = null;
        // Bleibt null im HKSAL-Fallback-Zweig unten (MarkedTransactions liefert nur einen
        // Netto-Wert ohne Einzelpositionen/Datum, eine Aufteilung vorgemerkt/anstehend ist dort
        // nicht möglich) — wird nur befüllt, wenn echte MT942-Einzelpositionen mit Datum vorliegen.
        decimal? upcomingAmount = null;
        if (bankBalance is null)
        {
            var balResult = await client.Balance(tanDialog);
            logger.LogDebug(
                "Balance() für Verbindung {ConnectionId}, Konto {BcaId} (Fallback, da kein Saldo im MT940): IsSuccess={IsSuccess} Balance={Balance} AvailableBalance={AvailableBalance} CreditLine={CreditLine} MarkedTransactions={Marked}",
                connectionId, bca.Id, balResult.IsSuccess, balResult.Data?.Balance, balResult.Data?.AvailableBalance,
                balResult.Data?.CreditLine, balResult.Data?.MarkedTransactions);
            if (balResult.IsSuccess && balResult.Data is not null)
            {
                bankBalance = balResult.Data.Balance;
                var marked = balResult.Data.MarkedTransactions;
                if (marked.HasValue && marked.Value != 0)
                    pendingAmount = marked.Value;
            }
        }
        else
        {
            logger.LogDebug(
                "Saldo für Verbindung {ConnectionId}, Konto {BcaId} aus dem MT940-Auszug übernommen ({BankBalance}) — separater HKSAL-Abruf und die damit verbundene zweite TAN-Anfrage entfallen.",
                connectionId, bca.Id, bankBalance);
        }

        static (string Desc, string Notes, decimal Amount, TransactionType Type, DateTime Date,
                string? Iban, string? Bic, string? Mref, string? Cred, string? Eref, string? Kref)
            ParseSwift(libfintx.Swift.SwiftTransaction swift)
        {
            var partner = swift.PartnerName?.Trim() ?? "";
            var remit   = swift.SVWZ?.Trim()
                       ?? swift.Description?.Trim()
                       ?? swift.Text?.Trim()
                       ?? "";
            var desc  = string.IsNullOrEmpty(partner) ? remit : partner;
            var notes = string.IsNullOrEmpty(partner) ? "" : remit;
            var amount = Math.Abs(swift.Amount);
            var type   = swift.Amount < 0 ? TransactionType.Expense : TransactionType.Income;

            // SEPA-Referenzfelder: leere Strings auf null normalisieren, damit "nicht
            // vorhanden" konsistent null ist (siehe TransactionMatching.MatchesRecurring, das
            // sonst zwei leere Strings fälschlich als übereinstimmende Referenz werten würde).
            // "NONREF" ist der offizielle SEPA-Konventionswert für "keine Kontoinhaber-Referenz
            // angegeben" (kein Datenfehler der Bank) — wird von libfintx unverändert durchgereicht
            // und tauchte dadurch im Transaktions-Detail-Panel als scheinbar echter Wert auf
            // (beobachtet bei einer Kartenzahlung, Kontoinhaber-Referenz "NONREF"). Wie ein leerer
            // Wert behandeln, damit die Zeile im Frontend ausgeblendet bleibt.
            static string? Norm(string? s) =>
                string.IsNullOrWhiteSpace(s) || s.Trim().Equals("NONREF", StringComparison.OrdinalIgnoreCase)
                    ? null : s.Trim();

            return (string.IsNullOrWhiteSpace(desc) ? "Bankimport" : desc, notes, amount, type, swift.ValueDate,
                Norm(swift.IBAN), Norm(swift.BIC), Norm(swift.MREF), Norm(swift.CRED), Norm(swift.EREF),
                Norm(swift.CustomerReference) ?? Norm(swift.KREF));
        }

        if (!bca.AccountId.HasValue)
            throw new InvalidOperationException($"BankConnectionAccount {bca.Id} hat kein zugeordnetes Konto.");

        int importedCount;
        int accountId = bca.AccountId.Value;

        // Volle (getrackte) Entitäten statt nur einer Projektion — die Pending-Verarbeitung
        // unten muss eine bereits vorhandene, z.B. per CSV importierte Zeile in-place auf
        // IsPending=true umstellen können, statt sie zu überspringen oder zu duplizieren.
        var existing = await db.Transactions
            .Where(t => t.UserId == userId && t.AccountId == accountId)
            .ToListAsync();

        var existingByKey = existing
            .GroupBy(t => TransactionMatching.DupeKey(t.Date.ToString("yyyy-MM-dd"), t.Amount, t.Description))
            .ToDictionary(g => g.Key, g => g.First());
        var existingSet = existingByKey.Keys.ToHashSet();

        var newTxns = new List<FluxoTransaction>();
        foreach (var swift in swiftTxns)
        {
            var (desc, notes, amount, type, date, iban, bic, mref, cred, eref, kref) = ParseSwift(swift);
            var key = TransactionMatching.DupeKey(date.ToString("yyyy-MM-dd"), amount, desc);
            if (existingSet.Contains(key))
            {
                // Bereits gebuchte Zeile, die vor Einführung der SEPA-Referenzfelder gesynced
                // wurde (oder deren Bank sie beim ersten Sync nicht mitlieferte), rückwirkend
                // nachtragen — die Bank meldet dieselbe Buchung oft noch über Tage/Wochen im
                // MT940-Bereich, auch wenn sie längst gebucht ist. Nur befüllen, was noch leer
                // ist, damit ein einmal gesetzter Wert nicht durch eine leere spätere Meldung
                // überschrieben wird.
                var existingTx = existingByKey[key];
                existingTx.RecipientIban ??= iban;
                existingTx.RecipientBic  ??= bic;
                existingTx.MandateReference  ??= mref;
                existingTx.CreditorId        ??= cred;
                existingTx.EndToEndReference  ??= eref;
                existingTx.CustomerReference  ??= kref;
                continue;
            }

            var categoryId = mlCategoryService.MatchWithMlFallback(desc, rules, userId);
            newTxns.Add(new FluxoTransaction
            {
                UserId      = userId,
                AccountId   = accountId,
                Amount      = amount,
                Description = desc,
                Notes       = notes,
                Date        = date,
                Type        = type,
                CategoryId  = categoryId ?? unbekanntId,
                IsBankSynced = true,
                RecipientIban = iban, RecipientBic = bic, MandateReference = mref,
                CreditorId = cred, EndToEndReference = eref, CustomerReference = kref,
            });
        }

        // Vorgemerkte Umsätze aus den MT942-Statements (s.o.). bookedKeys verhindert, dass ein
        // Umsatz doppelt auftaucht, falls er in dieser Antwort sowohl noch als "pending" als
        // auch schon als gebucht gemeldet wurde. stalePendingIds startet mit allen aktuell als
        // vorgemerkt markierten Zeilen — jede, die in diesem Sync erneut bestätigt wird (egal
        // ob neu angelegt oder wiedererkannt), fliegt unten wieder raus; der Rest gilt als
        // inzwischen gebucht/storniert und wird danach entfernt.
        var bookedKeys = newTxns
            .Select(t => TransactionMatching.DupeKey(t.Date.ToString("yyyy-MM-dd"), t.Amount, t.Description))
            .ToHashSet();
        var stalePendingIds = existing.Where(t => t.IsPending).Select(t => t.Id).ToHashSet();

        var pendingTxns = new List<FluxoTransaction>();
        decimal pendingNet  = 0; // Buchungsdatum <= heute — bereits vom verfügbaren Guthaben abgezogen
        decimal upcomingNet = 0; // Buchungsdatum > heute — von der Bank angekündigt, aber noch nicht fällig
        foreach (var swift in pendingStatements.SelectMany(s => s.SwiftTransactions))
        {
            var (desc, notes, amount, type, date, iban, bic, mref, cred, eref, kref) = ParseSwift(swift);
            var key = TransactionMatching.DupeKey(date.ToString("yyyy-MM-dd"), amount, desc);

            if (bookedKeys.Contains(key))
            {
                logger.LogDebug("Vorgemerkte Position (Verbindung {ConnectionId}, Konto {BcaId}) vom {Date} ist in diesem Sync bereits gebucht — übersprungen.",
                    connectionId, bca.Id, date.ToString("yyyy-MM-dd"));
                continue;
            }

            var signedAmount = type == TransactionType.Income ? amount : -amount;
            pendingNet += signedAmount;
            // Unterscheidung "vorgemerkt" (heute schon vom verfügbaren Guthaben abgezogen, z.B.
            // eine bereits erfolgte Kartenzahlung) vs. "anstehend" (von der Bank vorab angekündigte,
            // aber erst künftig fällige SEPA-Lastschrift, z.B. ein Versicherungsbeitrag zum
            // Monatsersten). Ursprünglich am Buchungsdatum festgemacht (Datum > heute), das erwies
            // sich als falsch: eine Kartenzahlung mit Wertstellung in der Zukunft (z.B. Google One,
            // ValueDate übermorgen) gilt für den Nutzer trotzdem als "vorgemerkt", nicht
            // "anstehend" — verifiziert an zwei echten Vergleichsbuchungen (Screenshots): Google
            // One (Kartenzahlung, EREF enthält "PURP+DCRD" = SEPA Card Clearing / Debit Card, KEINE
            // Mandatsreferenz/Gläubiger-ID) vs. ERGO Versicherung (SEPA-Lastschrift, Mandatsreferenz
            // + Gläubiger-ID beide gesetzt, kein "DCRD" in EREF). Mandatsreferenz+Gläubiger-ID sind
            // SEPA-Pflichtfelder für Lastschriften und existieren bei Kartenzahlungen strukturell
            // nicht — zuverlässigeres Kriterium als das Datum.
            if (cred is not null && mref is not null)
                upcomingNet += signedAmount;

            // Existiert die Transaktion schon (z.B. per CSV importiert, bevor FinTS eingerichtet
            // wurde), wird sie in-place als vorgemerkt markiert statt dupliziert. SEPA-
            // Referenzfelder werden bei JEDEM Treffer nachgezogen (nicht nur beim ersten Mal)
            // — eine vorgemerkte Position wird oft über mehrere Tage hinweg wiederholt
            // gemeldet, und spätere MT942-Meldungen enthalten teils vollständigere Referenz-
            // daten als die erste (Bank-abhängig). Ohne dieses Nachziehen blieben die Felder
            // dauerhaft leer, sobald die Zeile beim allerersten Sync schon existierte.
            if (existingByKey.TryGetValue(key, out var matched))
            {
                stalePendingIds.Remove(matched.Id);
                if (!matched.IsBankSynced)
                {
                    matched.IsBankSynced = true;
                    matched.IsPending    = true;
                    logger.LogDebug("Vorgemerkte Position (Verbindung {ConnectionId}, Konto {BcaId}) vom {Date} — bestehende Transaktion {Id} als vorgemerkt markiert.",
                        connectionId, bca.Id, date.ToString("yyyy-MM-dd"), matched.Id);
                }
                matched.RecipientIban = iban ?? matched.RecipientIban;
                matched.RecipientBic  = bic  ?? matched.RecipientBic;
                matched.MandateReference  = mref ?? matched.MandateReference;
                matched.CreditorId        = cred ?? matched.CreditorId;
                matched.EndToEndReference = eref ?? matched.EndToEndReference;
                matched.CustomerReference = kref ?? matched.CustomerReference;
                continue;
            }

            var categoryId = mlCategoryService.MatchWithMlFallback(desc, rules, userId);
            logger.LogDebug("Vorgemerkte Position (Verbindung {ConnectionId}, Konto {BcaId}) vom {Date} — neu angelegt.",
                connectionId, bca.Id, date.ToString("yyyy-MM-dd"));

            pendingTxns.Add(new FluxoTransaction
            {
                UserId       = userId,
                AccountId    = accountId,
                Amount       = amount,
                Description  = desc,
                Notes        = notes,
                Date         = date,
                Type         = type,
                CategoryId   = categoryId ?? unbekanntId,
                IsBankSynced = true,
                IsPending    = true,
                RecipientIban = iban, RecipientBic = bic, MandateReference = mref,
                CreditorId = cred, EndToEndReference = eref, CustomerReference = kref,
            });
        }

        if (pendingStatements.Count > 0)
        {
            pendingAmount  = pendingNet;
            upcomingAmount = upcomingNet;
        }

        if (stalePendingIds.Count > 0)
            await db.Transactions
                .Where(t => stalePendingIds.Contains(t.Id))
                .ExecuteDeleteAsync();

        db.Transactions.AddRange(newTxns);
        db.Transactions.AddRange(pendingTxns);
        importedCount = newTxns.Count;

        if (bankBalance.HasValue)
        {
            var account = await db.Accounts.FindAsync(accountId);
            if (account is not null && account.UserId == userId)
            {
                var existingSum = await db.Transactions
                    .Where(t => t.AccountId == accountId && t.UserId == userId)
                    .SumAsync(t => t.Type == TransactionType.Income ? t.Amount : -t.Amount);
                var importedSum = newTxns.Sum(t => t.Type == TransactionType.Income ? t.Amount : -t.Amount);
                account.CurrentBalance = bankBalance.Value - existingSum - importedSum;
            }
        }

        logger.LogInformation("Ergebnis für Verbindung {ConnectionId}, Konto {BcaId}: {NewCount} neue Buchungen.",
            connectionId, bca.Id, importedCount);
        logger.LogDebug("Salden für Verbindung {ConnectionId}, Konto {BcaId}: bankBalance={BankBalance} pendingAmount={PendingAmount} upcomingAmount={UpcomingAmount}",
            connectionId, bca.Id, bankBalance, pendingAmount, upcomingAmount);

        bca.LastSync           = DateTime.UtcNow;
        bca.LastBankBalance    = bankBalance;
        bca.LastPendingAmount  = pendingAmount;
        bca.LastUpcomingAmount = upcomingAmount;
        bca.LastImportedCount  = importedCount;

        return importedCount;
    }

    // Gemeinsamer TANDialog-Aufbau für SyncAsync und DiscoverAccountsAsync — identisches
    // App-/Push-Bestätigungs-Erkennungsmuster, nur der Log-Kontext (connectionId) unterscheidet
    // sich (-1 für die Discovery-Phase, wo noch keine BankConnection existiert).
    private TANDialog BuildTanDialog(FinTsClient client, SyncState? syncState, int connectionId)
    {
        string TanMethodName()
        {
            try
            {
                if (!int.TryParse(client.HIRMS, out var activeCode)) return $"(HIRMS='{client.HIRMS}' nicht numerisch)";
                return client.BPD?.HITANS?
                    .Where(h => h.Version == client.HITANS)
                    .SelectMany(h => h.TanProcesses)
                    .FirstOrDefault(p => p.TanCode == activeCode)?.Name
                    ?? $"(Code {activeCode} ohne Namen in HITANS)";
            }
            catch (Exception ex)
            {
                return $"(nicht ermittelbar: {ex.Message})";
            }
        }

        // Detecting the app/push approval depends on bank code 3955 alone
        // (HBCIDialogResult.IsApprovalRequired). Only then does libfintx' ProcessSCA run its status
        // loop, which asks the bank by itself with TAN(null) while the bank answers 3956 ("waiting
        // for approval"): first after the wait the bank announces in its BPD (HITANS#7), otherwise
        // 2 s, then at the announced interval (otherwise 2 s), at most as often as the bank allows,
        // and only while the answer carries no error. With code 0030 (classic TAN) libfintx takes
        // the other branch and sends exactly once what this callback returns; there is no loop.
        //
        // dialog.IsDecoupled is deliberately NOT checked: in libfintx (1.4.0 and 1.5.0) it is a
        // plain auto-property the library never assigns (the declaration is its only occurrence in
        // the whole assembly). It is always false and worthless as a signal; it was the only
        // detection up to v2026.0.16 and the reason automatic approval never worked back then.
        //
        // sawDecoupled: eine Bank wechselt nicht mitten in einer Sitzung das Verfahren — einmal
        // als App-Bestätigung erkannt, gilt das für alle weiteren Anfragen desselben Laufs.
        var sawDecoupled = false;
        return new TANDialog(async dialog =>
        {
            if (syncState is null) return "";

            syncState.ResetTan();
            var approvalRequired = dialog.DialogResult?.IsApprovalRequired ?? false;
            if (approvalRequired) sawDecoupled = true;
            var isDecoupled = approvalRequired || sawDecoupled;
            syncState.Status    = "TanRequired";
            syncState.TanMedium = isDecoupled ? "Banking-App" : null;

            logger.LogInformation(
                "TAN-Anfrage für Verbindung {ConnectionId}: TAN-Verfahren='{TanMethod}' IsApprovalRequired(3955)={ApprovalRequired} IsTanRequired(0030)={IsTanRequired} IsWaitingForApproval(3956)={Waiting} Messages={Messages}",
                connectionId, TanMethodName(), approvalRequired, dialog.DialogResult?.IsTanRequired,
                dialog.DialogResult?.IsWaitingForApproval,
                dialog.DialogResult is null ? "(null)" : string.Join(" | ", dialog.DialogResult.Messages.Select(m => $"{m.Code}: {m.Message}")));

            // App-Bestätigung: libfintx' ProcessSCA() fragt danach direkt per TAN(null) bei der Bank
            // nach, ob schon bestätigt wurde. Beobachtung: diese allererste Abfrage kommt bei DKB nach
            // nur ~2 Sekunden und wird prompt mit 9210 "Auftrag abgelehnt" beantwortet — offenbar zu
            // schnell, um dem Nutzer überhaupt Zeit zu geben, das Handy zu entsperren. Eine künstliche
            // Mindest-Wartezeit hier (bevor wir zurückkehren und libfintx die erste Abfrage lostritt)
            // verschafft dem Nutzer die nötigen Sekunden, bevor die erste Bank-Abfrage überhaupt läuft.
            if (isDecoupled)
            {
                await Task.Delay(TimeSpan.FromSeconds(8));
                return "";
            }

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                return await syncState.TanTcs.Task.WaitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                return "";
            }
        });
    }

    // The approval in the banking app did not arrive in time: the bank still waits (3955/3956) after the status requests it allows.
    private static BankSyncException ApprovalStillPending(IEnumerable<HBCIBankMessage>? messages) =>
        new($"Die Bank wartet noch auf die Freigabe: Die Anfrage wurde in der Banking-App nicht rechtzeitig bestätigt. " +
            $"Bitte den Abruf erneut starten und die Anfrage in der App bestätigen. Rückmeldung der Bank: {FormatMessages(messages, "(keine Rückmeldung)")}",
            ErrorCodes.BankRejected);

    // The bank answered, but with an error: its own message text (code and wording) is shown as is.
    private static BankSyncException Rejected(IEnumerable<HBCIBankMessage>? messages, string fallback) =>
        messages is not null && messages.Any()
            ? new BankSyncException($"Die Bank hat den Abruf abgelehnt: {FormatMessages(messages, fallback)}", ErrorCodes.BankRejected)
            : new BankSyncException(fallback);

    private static string FormatMessages(IEnumerable<HBCIBankMessage>? messages, string fallback) =>
        messages is not null && messages.Any()
            ? string.Join(" | ", messages.Select(m => $"{m.Code}: {m.Message}"))
            : fallback;
}
