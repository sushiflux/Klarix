using System.Globalization;

namespace Klarix.Api.Data;

/// <summary>A count with its German noun in the right number ("1 Zeile", "2 Zeilen"), for operator log lines.</summary>
public static class GermanCount
{
    public static string Rows(long count) => Format(count, "Zeile", "Zeilen");

    public static string Tables(long count) => Format(count, "Tabelle", "Tabellen");

    private static string Format(long count, string singular, string plural) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? singular : plural)}");
}
