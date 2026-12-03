using Klarix.Api.Data;
using Klarix.Api.Data.Models;
using Klarix.Api.Services;
using Klarix.Api.Tests.Support;

namespace Klarix.Api.Tests.Sqlite;

// Names are sorted by the app (culture-aware, case ignored), never by SQLite's byte order.
public class TextOrderTests
{
    [Fact]
    public void Names_sort_the_way_people_expect()
    {
        string[] names = ["zebra", "Äpfel", "apfel", "Banane"];

        Assert.Equal(["apfel", "Äpfel", "Banane", "zebra"], names.Order(TextOrder.Comparer).ToArray());
    }

    [Fact]
    public async Task The_category_list_is_sorted_by_the_app_and_ties_by_id()
    {
        using var db = new SqliteDb();
        var user = db.AddUser("order-user");
        foreach (var name in new[] { "zebra", "Äpfel", "apfel", "Banane", "banane" })
            db.Add(new Category { UserId = user.Id, Name = name });

        var list = await new CategoryService(db.Factory).GetAllAsync(user.Id);

        Assert.Equal(["apfel", "Äpfel", "Banane", "banane", "zebra"], list.Select(c => c.Name).ToArray());
        var bananas = list.Where(c => c.Name.Equals("banane", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(bananas[0].Id < bananas[1].Id);
    }
}
