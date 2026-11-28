using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace Klarix.Api.Tests.Services;

// The ML.NET category model end to end (training pipeline, SDCA trainer, prediction engine) on the production model in SQLite.
// Guards the Microsoft.ML runtime itself: a major update of the package must still train and predict here.
public sealed class MlCategoryServiceTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly ApplicationUser _alice;
    private readonly MlCategoryService _service;

    public MlCategoryServiceTests()
    {
        _alice = _db.AddUser("alice");
        _service = new MlCategoryService(_db.Factory, NullLogger<MlCategoryService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private Category Category(string name) => _db.Add(new Category { UserId = _alice.Id, Name = name });

    private void Book(Category category, string description) =>
        _db.Add(new Transaction { UserId = _alice.Id, CategoryId = category.Id, Description = description, Amount = 10m, Type = TransactionType.Expense });

    [Fact]
    public async Task With_two_well_filled_categories_a_model_is_trained_and_predicts_them()
    {
        var food = Category("Lebensmittel");
        var fuel = Category("Tanken");
        string[] shops = ["REWE Markt", "EDEKA Center", "ALDI SUED", "LIDL Filiale", "PENNY Markt", "NETTO Markt", "KAUFLAND", "REWE City", "EDEKA Nord", "ALDI Nord"];
        string[] stations = ["ARAL Tankstelle", "SHELL Station", "ESSO Tankstelle", "TOTAL Energies", "JET Tankstelle", "AVIA Station", "ARAL Autobahn", "SHELL Express", "ESSO Express", "JET Station"];
        foreach (var s in shops) Book(food, s + " Einkauf");
        foreach (var s in stations) Book(fuel, s + " Kraftstoff");

        var classes = await _service.TrainAsync(_alice.Id);

        Assert.Equal(2, classes);
        Assert.Equal(food.Id, _service.MatchWithMlFallback("REWE Markt Einkauf", [], _alice.Id));
        Assert.Equal(fuel.Id, _service.MatchWithMlFallback("ARAL Tankstelle Kraftstoff", [], _alice.Id));
    }

    [Fact]
    public async Task Too_few_examples_train_no_model_and_leave_the_heuristic_in_charge()
    {
        var food = Category("Lebensmittel");
        var fuel = Category("Tanken");
        Book(food, "REWE Markt Einkauf");
        Book(fuel, "ARAL Tankstelle");

        Assert.Equal(0, await _service.TrainAsync(_alice.Id));
        Assert.Null(_service.MatchWithMlFallback("REWE Markt Einkauf", [], _alice.Id));
    }
}
