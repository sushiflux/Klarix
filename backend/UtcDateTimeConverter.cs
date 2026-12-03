using System.Text.Json;
using System.Text.Json.Serialization;

namespace Klarix.Api;

// The database stores timestamps without a time zone and reads them back as DateTimeKind.Unspecified (SQLite keeps them as
// text "yyyy-MM-dd HH:mm:ss.FFFFFFF", the PostgreSQL columns of earlier versions were "timestamp without time zone"), although
// the app writes DateTime.UtcNow everywhere. Without this converter System.Text.Json would write such values WITHOUT the "Z"
// suffix; the frontend would then read them with `new Date(...)` as local instead of UTC time, and e.g. "last sync" would be
// shown two hours early in summer (CEST, UTC+2).
public class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        DateTime.SpecifyKind(reader.GetDateTime(), DateTimeKind.Utc);

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
