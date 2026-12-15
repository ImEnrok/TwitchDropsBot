using System.Text.Json;
using System.Text.Json.Serialization;

namespace TwitchDropsBot.Core.Platform.Twitch.Models;

public enum DistributionType
{
    DIRECT_ENTITLEMENT,
    BADGE,
    EMOTE,
    CODE,
    UNKNOWN,
}

public sealed class DistributionTypeJsonConverter : JsonConverter<DistributionType>
{
    public override DistributionType Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var value = reader.GetString();
            if (string.IsNullOrWhiteSpace(value))
            {
                return DistributionType.UNKNOWN;
            }

            return value.Trim().ToUpperInvariant() switch
            {
                "DIRECT_ENTITLEMENT" => DistributionType.DIRECT_ENTITLEMENT,
                "BADGE" => DistributionType.BADGE,
                "EMOTE" => DistributionType.EMOTE,
                "CODE" => DistributionType.CODE,
                _ => DistributionType.UNKNOWN,
            };
        }

        if (reader.TokenType == JsonTokenType.Null)
        {
            return DistributionType.UNKNOWN;
        }

        reader.Skip();
        return DistributionType.UNKNOWN;
    }

    public override void Write(Utf8JsonWriter writer, DistributionType value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString());
    }
}
