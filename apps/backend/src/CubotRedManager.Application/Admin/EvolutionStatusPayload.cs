using System.Text.Json;

namespace CubotRedManager.Application.Admin;

/// <summary>
/// Cuerpo de POST /message/sendStatus de Evolution, con lo que se aprendio en produccion en ECOREX:
/// caption siempre string (null da HTTP 400); para "todos los contactos" va allContacts=true y SIN
/// statusJidList (rechaza el arreglo vacio); los medios van por URL (en base64 responde OK pero no los adjunta).
/// </summary>
public static class EvolutionStatusPayload
{
    public const string DefaultBackground = "#A03DC9";

    public static Dictionary<string, object> Build(string type, string content, string? caption, string? backgroundColor,
        IReadOnlyList<string>? audience)
    {
        var payload = new Dictionary<string, object>
        {
            ["type"] = type,
            ["content"] = content,
            ["caption"] = caption ?? string.Empty,
            ["backgroundColor"] = string.IsNullOrWhiteSpace(backgroundColor) ? DefaultBackground : backgroundColor,
            ["font"] = 1,
            ["allContacts"] = audience is not { Count: > 0 }
        };
        if (audience is { Count: > 0 }) { payload["statusJidList"] = audience; }
        return payload;
    }

    /// <summary>key.id de la respuesta; null si no viene.</summary>
    public static string? ReadMessageId(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) { return null; }
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.Object
                && key.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
