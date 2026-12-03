using System.Globalization;

namespace Klarix.Api.Data;

// How lists of names are sorted. PostgreSQL sorted text by the collation of the database; SQLite sorts by bytes ("Zebra"
// before "apfel", "Äpfel" after "z"). The lists are therefore loaded unordered and sorted here: culture-aware, case ignored,
// the same on every platform (invariant culture), ties broken by Id so the order is stable. Never sort or normalize text in
// SQL (no OrderBy on a string, no ToUpper/ToLower in a query): SQLite would do it differently from what a user expects.
public static class TextOrder
{
    public static readonly StringComparer Comparer = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase);
}
