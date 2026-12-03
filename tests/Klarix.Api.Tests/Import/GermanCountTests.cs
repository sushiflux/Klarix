using Klarix.Api.Data;

namespace Klarix.Api.Tests.Import;

// The numbers in the operator log lines: one row is "1 Zeile", every other count (also 0) takes the plural.
public class GermanCountTests
{
    [Theory]
    [InlineData(0, "0 Zeilen")]
    [InlineData(1, "1 Zeile")]
    [InlineData(2, "2 Zeilen")]
    [InlineData(250000, "250000 Zeilen")]
    public void Rows_take_the_singular_only_for_exactly_one(long count, string expected) =>
        Assert.Equal(expected, GermanCount.Rows(count));

    [Theory]
    [InlineData(0, "0 Tabellen")]
    [InlineData(1, "1 Tabelle")]
    [InlineData(19, "19 Tabellen")]
    public void Tables_take_the_singular_only_for_exactly_one(long count, string expected) =>
        Assert.Equal(expected, GermanCount.Tables(count));
}
