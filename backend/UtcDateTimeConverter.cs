using System.Text.Json;
using System.Text.Json.Serialization;

namespace Klarix.Api;

// Postgres (mit Npgsql.EnableLegacyTimestampBehavior, siehe Program.cs/AppDbContextFactory.cs) liest
// "timestamp without time zone"-Spalten als DateTimeKind.Unspecified zurück, obwohl die App überall
// DateTime.UtcNow schreibt. Ohne diesen Converter serialisiert System.Text.Json solche Werte OHNE
// "Z"-Suffix — das Frontend interpretiert sie dann per `new Date(...)` als lokale statt als UTC-Zeit,
// wodurch z.B. "letzter Sync" im Sommer (CEST, UTC+2) zwei Stunden zu früh angezeigt wird.
public class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        DateTime.SpecifyKind(reader.GetDateTime(), DateTimeKind.Utc);

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
