using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FoodRedistribution.API.Serialization;

/// <summary>
/// Every DateTime that leaves the API is UTC. SQL Server (and the in-memory test provider)
/// materialise <c>datetime2</c> columns with <see cref="DateTimeKind.Unspecified"/>, so the
/// default serializer would drop the trailing <c>Z</c> and browsers would interpret the value
/// as local time. This converter always writes an explicit UTC designator and normalises
/// inbound values to <see cref="DateTimeKind.Utc"/>.
/// </summary>
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    private const string UtcFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    public override DateTime Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        var value = reader.GetDateTime();

        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }

    public override void Write(
        Utf8JsonWriter writer,
        DateTime value,
        JsonSerializerOptions options)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        writer.WriteStringValue(utc.ToString(UtcFormat, CultureInfo.InvariantCulture));
    }
}
