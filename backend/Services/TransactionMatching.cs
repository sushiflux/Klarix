using System.Globalization;
using Klarix.Api.Data.Models;

namespace Klarix.Api.Services;

// Von BankSyncService genutzte Dublettenschlüssel-/Kategorisierungs-Hilfsfunktionen — standen
// früher in ImportService (CSV-Import), das mit dem manuellen Anlegen/CSV-Import komplett
// entfernt wurde. BankSyncService braucht sie weiterhin für die eigene Dublettenprüfung.
public static class TransactionMatching
{
    // amount.ToString("F2") statt der Standard-Interpolation ist entscheidend: ein roher
    // decimal-Wert aus FinTS (z.B. mit 4 Nachkommastellen) formatiert sich sonst anders als
    // derselbe Betrag nach dem Rückweg über die DB-Spalte numeric(18,2) — zwei numerisch gleiche
    // Beträge hätten dann unterschiedliche Schlüssel-Strings und die Dublettenprüfung würde
    // stillschweigend versagen.
    public static string DupeKey(string dateKey, decimal amount, string desc) =>
        $"{dateKey}|{amount.ToString("F2", CultureInfo.InvariantCulture)}|{desc.Trim().ToLowerInvariant()}";

    // Normalisiert eine Transaktionsbeschreibung zu einem stabilen Muster für den Kategorie-Abgleich.
    // Entfernt Ziffern/Sonderzeichen, lowercased, nimmt die ersten 4 Wörter. Bleibt unverändert,
    // da bereits gespeicherte CategoryRule.Pattern-Werte in der DB genau dieses Format haben —
    // eine Änderung hier würde alle bestehenden Regeln stillschweigend ungültig machen.
    public static string NormalizePattern(string desc)
    {
        var clean = new string(desc.ToLowerInvariant()
            .Select(c => char.IsLetter(c) ? c : ' ')
            .ToArray());
        var words = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words.Take(4));
    }

    // Zweites, unabhängiges Muster für denselben Text: das längste Wort (>= 3 Zeichen) statt der
    // ersten 4 Wörter. Fängt Fälle auf, in denen der Händlername nicht am Anfang steht (z.B. bei
    // "SVWZ Kartenzahlung REWE SAGT DANKE 12345" wäre "svwz kartenzahlung rewe sagt" aus
    // NormalizePattern nutzlos, aber "rewe" oder "danke" als Einzelwort bleibt stabil). Bei
    // Gleichstand gewinnt das zuerst vorkommende Wort.
    public static string? ExtractMerchantToken(string desc)
    {
        var clean = new string(desc.ToLowerInvariant()
            .Select(c => char.IsLetter(c) ? c : ' ')
            .ToArray());
        var words = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Where(w => w.Length >= 3)
            .OrderByDescending(w => w.Length)
            .FirstOrDefault();
    }

    // Normalisierte Levenshtein-Distanz (0 = identisch, 1 = komplett verschieden) — Grundlage für
    // das Fuzzy-Matching in CategoryMatcher, damit z.B. "rewe sagt danke" und "rewe sagt danke
    // filiale" trotz unterschiedlicher Länge/Suffix als sehr ähnlich erkannt werden.
    public static double NormalizedLevenshtein(string a, string b)
    {
        if (a == b) return 0.0;
        var maxLen = Math.Max(a.Length, b.Length);
        if (maxLen == 0) return 0.0;

        var dist = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) dist[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) dist[0, j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                dist[i, j] = Math.Min(
                    Math.Min(dist[i - 1, j] + 1, dist[i, j - 1] + 1),
                    dist[i - 1, j - 1] + cost);
            }
        }

        return (double)dist[a.Length, b.Length] / maxLen;
    }

    // Prüft, ob eine Bank-Transaktion zu einer wiederkehrenden Regel gehört. Referenzfelder haben
    // Vorrang: stimmt MandateReference (+ CreditorId, falls auf beiden Seiten vorhanden), oder
    // EndToEndReference, oder RecipientIban überein, gilt das als sicherer Treffer unabhängig vom
    // Betrag (z.B. bei schwankenden Nebenkosten-Abbuchungen). Nur wenn KEINES der Referenzfelder
    // auf beiden Seiten gesetzt ist, greift der bisherige Fuzzy-Fallback (Type + 2%-Betragstoleranz
    // + Levenshtein <= 0.25 auf NormalizePattern(Description)) — unverändert gegenüber vorher, für
    // ältere Regeln/Transaktionen ohne SEPA-Referenzdaten.
    public static bool MatchesRecurring(Transaction t, RecurringTransaction rt)
    {
        if (rt.MandateReference != null && t.MandateReference != null)
            return rt.MandateReference == t.MandateReference
                && (rt.CreditorId == null || t.CreditorId == null || rt.CreditorId == t.CreditorId);

        if (rt.EndToEndReference != null && t.EndToEndReference != null)
            return rt.EndToEndReference == t.EndToEndReference;

        if (rt.RecipientIban != null && t.RecipientIban != null)
            // IBAN allein reicht nicht als einziges Kriterium (z.B. Gehalt und eine Rückerstattung
            // vom selben Konto), daher zusätzlich der Buchungstyp verlangt.
            return rt.RecipientIban == t.RecipientIban && t.Type.ToString() == rt.Type;

        var pattern = NormalizePattern(rt.Description);
        return t.Type.ToString() == rt.Type
            && Math.Abs(t.Amount - rt.Amount) <= rt.Amount * 0.02m
            && NormalizedLevenshtein(pattern, NormalizePattern(t.Description)) <= 0.25;
    }
}

// Kandidat für einen Kategorie-Treffer gegen eine gespeicherte CategoryRule.
public record CategoryRuleInfo(string Pattern, int CategoryId, int MatchCount, DateTime LastUsed);

// Fuzzy-Kategorie-Abgleich mit Konfidenz-Ranking: statt eines reinen exakten Dictionary-Lookups
// werden gespeicherte Regeln zusätzlich per Levenshtein-Ähnlichkeit gegen Muster- UND
// Händlername-Kandidaten der neuen Beschreibung geprüft, damit leicht abweichende
// Buchungstexte (zusätzliche Zahlen/Suffixe, andere Wortreihenfolge) trotzdem noch treffen.
public static class CategoryMatcher
{
    private const double FuzzyThreshold = 0.25;

    // Score einer Regel für ein gegebenes Match: exakte Treffer zählen immer mehr als fuzzy, und
    // MatchCount/LastUsed brechen Gleichstände zwischen mehreren fuzzy-passenden Regeln auf die
    // zuverlässigere (öfter/kürzlich genutzte) Regel herunter, statt willkürlich die erstbeste
    // Dictionary-Reihenfolge zu nehmen.
    public static int? Match(string description, IReadOnlyList<CategoryRuleInfo> rules)
    {
        if (rules.Count == 0) return null;

        var pattern  = TransactionMatching.NormalizePattern(description);
        var merchant = TransactionMatching.ExtractMerchantToken(description);

        CategoryRuleInfo? best = null;
        var bestScore = double.MinValue;

        foreach (var rule in rules)
        {
            double similarity;
            if (rule.Pattern == pattern)
            {
                similarity = 1.0;
            }
            else if (merchant != null && rule.Pattern == merchant)
            {
                similarity = 0.95;
            }
            else
            {
                var dist = TransactionMatching.NormalizedLevenshtein(pattern, rule.Pattern);
                if (dist > FuzzyThreshold) continue;
                similarity = 1.0 - dist;
            }

            // Konfidenz-Gewicht: Ähnlichkeit dominiert, MatchCount/LastUsed brechen nur Gleichstände
            // zwischen ähnlich guten Treffern auf (log-Dämpfung, damit eine einzelne, oft genutzte
            // Regel nicht jede exakt passendere, aber neuere Regel überstimmen kann).
            var recencyDays = Math.Max(0, (DateTime.UtcNow - rule.LastUsed).TotalDays);
            var score = similarity * 1000
                      + Math.Log(rule.MatchCount + 1) * 2
                      - Math.Log(recencyDays + 1) * 0.5;

            if (score > bestScore)
            {
                bestScore = score;
                best = rule;
            }
        }

        return best?.CategoryId;
    }
}
