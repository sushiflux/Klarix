using Klarix.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Klarix.Api.Services;

// Trainiert MlCategoryService periodisch neu (alle 24h) statt bei jedem API-Request — Training ist
// zu teuer, um es pro Sync/Request auszuführen. Trainiert pro Nutzer nur, wenn seit dem letzten
// Training mindestens 20 neue Transaktionen dazugekommen sind (ApplicationUser.MlModelTrainedTxCount),
// oder noch nie trainiert wurde — vermeidet unnötiges Neu-Trainieren bei unveränderten Daten.
public class MlTrainingBackgroundService(
    IDbContextFactory<AppDbContext> factory,
    MlCategoryService mlCategoryService,
    ILogger<MlTrainingBackgroundService> logger) : BackgroundService
{
    private const int MinNewTransactionsForRetrain = 20;
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Kurze initiale Verzögerung, damit der Rest der App (Migrationen, Seeder) zuerst
        // durchlaufen kann, bevor das erste Training gegen die DB läuft.
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TrainDueUsersAsync();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "ML-Kategorietraining (Hintergrunddienst) fehlgeschlagen.");
            }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (TaskCanceledException) { }
        }
    }

    private async Task TrainDueUsersAsync()
    {
        await using var db = await factory.CreateDbContextAsync();

        var users = await db.Users.ToListAsync();
        foreach (var user in users)
        {
            var txCount = await db.Transactions.CountAsync(t => t.UserId == user.Id);
            var newSinceLastTrain = txCount - user.MlModelTrainedTxCount;
            if (user.MlModelTrainedAt.HasValue && newSinceLastTrain < MinNewTransactionsForRetrain)
                continue;

            var classes = await mlCategoryService.TrainAsync(user.Id);
            user.MlModelTrainedAt = DateTime.UtcNow;
            user.MlModelTrainedTxCount = txCount;
            logger.LogInformation(
                "ML-Kategorietraining (Nutzer {UserId}): {Classes} Kategorien trainiert, {TxCount} Transaktionen insgesamt.",
                user.Id, classes, txCount);
        }

        await db.SaveChangesAsync();
    }
}
