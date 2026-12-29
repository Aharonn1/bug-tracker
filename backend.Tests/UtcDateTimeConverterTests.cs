using System.Text.Json;
using MyBackendApi.Middleware;

namespace MyBackendApi.Tests;

public class UtcDateTimeConverterTests
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new UtcDateTimeConverter() } };

    [Fact]
    public void TimeReadFromTheDatabase_IsMarkedAsUtc()
    {
        var fromDatabase = new DateTime(2026, 12, 29, 16, 20, 0, DateTimeKind.Unspecified);

        Assert.Equal("\"2026-12-29T16:20:00Z\"", JsonSerializer.Serialize(fromDatabase, Options));
        Assert.Equal("\"2026-12-29T16:20:00Z\"", JsonSerializer.Serialize<DateTime?>(fromDatabase, Options));
    }

    [Fact]
    public void TimeAlreadyInUtc_IsUnchanged()
    {
        var utc = new DateTime(2026, 12, 29, 16, 20, 0, DateTimeKind.Utc);

        Assert.Equal("\"2026-12-29T16:20:00Z\"", JsonSerializer.Serialize(utc, Options));
    }
}
