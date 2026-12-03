using System.Globalization;

namespace Klarix.Api.Tests.Integration;

// Values for raw SQL that tests write straight into klarix.db. EF Core reads timestamps as text in exactly this shape
// ("yyyy-MM-dd HH:mm:ss.FFFFFFF", UTC, no "T", no "Z"); anything else is compared wrongly or not read back.
internal static class EfSqlFormat
{
    // A UTC timestamp as a quoted SQL text literal.
    public static string Timestamp(DateTime utc) =>
        "'" + utc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture) + "'";

    public static string Now() => Timestamp(DateTime.UtcNow);

    public static string MinutesAgo(int minutes) => Timestamp(DateTime.UtcNow.AddMinutes(-minutes));
}
