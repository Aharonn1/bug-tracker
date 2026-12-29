using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyBackendApi.Middleware;

// כל הזמנים במסד הם UTC, אבל EF קורא אותם בלי לסמן את זה, והתשובה יוצאת בלי Z.
// הדפדפן מפרש זמן כזה כשעון מקומי, ולכן באתר הוצגו שעות מוקדמות בשעתיים-שלוש
public class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTime();

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value);
}
