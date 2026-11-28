using Klarix.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Klarix.Api.Services;

// Ergänzt (nicht ersetzt) die bestehende Levenshtein/Pattern-Heuristik in TransactionMatching.cs
// um ein ML.NET-Multiclass-Klassifikationsmodell, das aus den eigenen historischen Kategorisierungen
// des Nutzers lernt — komplett lokal, kein API-Key, keine Cloud-Abhängigkeit (Microsoft.ML ist
// MIT-lizenziert und läuft vollständig im Backend-Prozess, Training dauert bei dieser Datengröße
// Sekunden statt Minuten). Ein Modell pro Nutzer, im Prozessspeicher gehalten (nicht persistiert
// auf Platte) — bei jedem Backend-Neustart wird beim nächsten Trainings-Tick neu trainiert, was bei
// der aktuellen Datengröße unproblematisch ist und Modell-Versionierungsfragen vermeidet.
//
// WICHTIG — bewusste Design-Entscheidung: Mit wenigen hundert Transaktionen (aktuell ~230) haben
// viele Kategorien zu wenige Beispiele, um seriös trainiert zu werden. Deshalb: Kategorien mit
// weniger als MinExamplesPerCategory Beispielen werden vor dem Training verworfen, und ein Modell
// wird nur genutzt, wenn seine Vorhersage-Konfidenz die MinConfidence-Schwelle erreicht. Ist gar
// kein Modell trainiert (zu wenig Daten/Klassen) oder die Konfidenz zu niedrig, greift automatisch
// die bestehende Heuristik (CategoryMatcher.Match) — kein Nutzer-Unterschied heute, aber die
// Grundlage wird mit wachsendem Datenbestand von selbst besser, ohne manuelles Eingreifen.
public class MlCategoryService(IDbContextFactory<AppDbContext> factory, ILogger<MlCategoryService> logger)
{
    private const int MinExamplesPerCategory = 8;
    private const float MinConfidence = 0.6f;

    private readonly MLContext _mlContext = new(seed: 42);
    private readonly Dictionary<int, ITransformer> _models = new();
    private readonly Dictionary<int, PredictionEngine<TrainingRow, CategoryPrediction>> _engines = new();
    private readonly Lock _lock = new();

    private class TrainingRow
    {
        public string Description { get; set; } = "";
        public uint CategoryId { get; set; }
        public float Weight { get; set; } = 1f;
    }

    private class CategoryPrediction
    {
        [ColumnName("PredictedLabel")]
        public uint PredictedCategoryId { get; set; }
        public float[] Score { get; set; } = [];
    }

    // Trainiert (oder re-trainiert) das Modell für einen Nutzer neu. Rückgabe: Anzahl der
    // tatsächlich verwendeten Trainingsklassen (0 = zu wenig Daten, kein Modell trainiert — Aufrufer
    // sollte dann weiterhin nur die Heuristik nutzen).
    public async Task<int> TrainAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();

        var unbekanntId = await GetUnbekanntCategoryIdAsync(db, userId);

        // Trainingspaare aus zwei Quellen: echte Transaktionsbeschreibungen (nicht "Keine Kategorie")
        // sowie CategoryRules.Pattern+CategoryId als bereits nutzerbestätigte, vorverdichtete Paare
        // — deren MatchCount dient als Beispielgewicht (öfter bestätigte Muster zählen stärker).
        var txRows = await db.Transactions
            .Where(t => t.UserId == userId && t.CategoryId != null && t.CategoryId != unbekanntId)
            .Select(t => new TrainingRow { Description = t.Description, CategoryId = (uint)t.CategoryId!.Value, Weight = 1f })
            .ToListAsync();

        var ruleRows = await db.CategoryRules
            .Where(r => r.UserId == userId && r.CategoryId != null)
            .Select(r => new TrainingRow { Description = r.Pattern, CategoryId = (uint)r.CategoryId!.Value, Weight = r.MatchCount })
            .ToListAsync();

        var allRows = txRows.Concat(ruleRows).ToList();

        // Kategorien mit zu wenigen Beispielen verwerfen — verhindert, dass eine Kategorie mit 1-2
        // Beispielen vom Modell "gelernt" wird und dann unzuverlässig vorgeschlagen wird.
        var eligibleCategories = allRows
            .GroupBy(r => r.CategoryId)
            .Where(g => g.Count() >= MinExamplesPerCategory)
            .Select(g => g.Key)
            .ToHashSet();

        var trainingData = allRows.Where(r => eligibleCategories.Contains(r.CategoryId)).ToList();

        lock (_lock)
        {
            // Multiclass-Klassifikation braucht mindestens 2 Klassen — mit weniger bleibt das
            // Training aus, die Heuristik ist dann weiterhin der alleinige Signalgeber.
            if (eligibleCategories.Count < 2)
            {
                _models.Remove(userId);
                _engines.Remove(userId);
                logger.LogInformation(
                    "ML-Kategorietraining (Nutzer {UserId}): zu wenig Daten ({Classes} Kategorien mit >= {Min} Beispielen) — Heuristik-Fallback bleibt aktiv.",
                    userId, eligibleCategories.Count, MinExamplesPerCategory);
                return 0;
            }

            var dataView = _mlContext.Data.LoadFromEnumerable(trainingData);

            var pipeline = _mlContext.Transforms.Conversion.MapValueToKey("Label", nameof(TrainingRow.CategoryId))
                .Append(_mlContext.Transforms.Text.FeaturizeText("Features", nameof(TrainingRow.Description)))
                .Append(_mlContext.MulticlassClassification.Trainers.SdcaMaximumEntropy(
                    new Microsoft.ML.Trainers.SdcaMaximumEntropyMulticlassTrainer.Options
                    {
                        LabelColumnName = "Label",
                        FeatureColumnName = "Features",
                        ExampleWeightColumnName = nameof(TrainingRow.Weight),
                    }))
                .Append(_mlContext.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

            var model = pipeline.Fit(dataView);
            _models[userId] = model;
            // Dictionary-Indexer wirft KeyNotFoundException, wenn der Key noch nicht existiert
            // (z.B. beim allerersten Training dieses Nutzers) — TryGetValue statt des `?.`-Zugriffs
            // auf den Indexer selbst, der den fehlenden Key nicht abfängt.
            if (_engines.TryGetValue(userId, out var oldEngine)) oldEngine.Dispose();
            _engines[userId] = _mlContext.Model.CreatePredictionEngine<TrainingRow, CategoryPrediction>(model);

            logger.LogInformation(
                "ML-Kategorietraining (Nutzer {UserId}): trainiert mit {Rows} Beispielen über {Classes} Kategorien.",
                userId, trainingData.Count, eligibleCategories.Count);
            return eligibleCategories.Count;
        }
    }

    // Liefert eine ML-Vorhersage nur, wenn für den Nutzer ein Modell trainiert ist UND die
    // Konfidenz die Schwelle erreicht — sonst null (Aufrufer fällt dann auf die Heuristik zurück).
    private int? TryPredict(int userId, string description)
    {
        lock (_lock)
        {
            if (!_engines.TryGetValue(userId, out var engine)) return null;

            var prediction = engine.Predict(new TrainingRow { Description = description });
            var maxScore = prediction.Score.Length > 0 ? prediction.Score.Max() : 0f;
            if (maxScore < MinConfidence) return null;

            return (int)prediction.PredictedCategoryId;
        }
    }

    // Kombinierter Einstiegspunkt für BankSyncService: ML-Vorschlag hat Vorrang, wenn verfügbar und
    // sicher genug — sonst die bestehende, unveränderte Heuristik. Die beiden Score-Skalen werden
    // nie gemischt (ML-Konfidenz ist eine Wahrscheinlichkeit, die Heuristik-Score ein unbeschränkter
    // Log-gewichteter Wert) — es gilt immer entweder/oder, nie eine Kombination beider.
    public int? MatchWithMlFallback(string description, IReadOnlyList<CategoryRuleInfo> rules, int userId) =>
        TryPredict(userId, description) ?? CategoryMatcher.Match(description, rules);

    // The user's own "Keine Kategorie" fallback (every user owns one, see DatabaseSeeder).
    private static Task<int?> GetUnbekanntCategoryIdAsync(AppDbContext db, int userId) =>
        DatabaseSeeder.FindUnbekanntCategoryIdAsync(db, userId);
}
