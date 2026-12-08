using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodeLearn.Api.Infrastructure.Serialization;

// Chuyển mọi DateTimeOffset sang múi giờ Việt Nam (+07:00) khi trả JSON ra API,
// trong khi PostgreSQL TIMESTAMPTZ vẫn lưu chuẩn UTC.
public sealed class VietnamDateTimeOffsetJsonConverter : JsonConverter<DateTimeOffset>
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.GetDateTimeOffset();

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToOffset(VietnamOffset));
}
