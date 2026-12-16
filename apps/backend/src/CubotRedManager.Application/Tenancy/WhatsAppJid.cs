namespace CubotRedManager.Application.Tenancy;

/// <summary>Normalizacion de identificadores de WhatsApp (jid) de personas.</summary>
public static class WhatsAppJid
{
    /// <summary>"digitos@s.whatsapp.net" o "digitos@lid", sin sufijo de dispositivo (":12"). Null si no es una
    /// persona (grupo, difusion, bot, canal) o no tiene forma valida.</summary>
    public static string? NormalizePerson(string? jid)
    {
        if (string.IsNullOrWhiteSpace(jid)) { return null; }
        var j = jid.Trim().ToLowerInvariant();
        var at = j.IndexOf('@');
        if (at <= 0) { return null; }
        var domain = j[(at + 1)..];
        if (domain is not ("s.whatsapp.net" or "lid")) { return null; }
        var user = j[..at].Split(':')[0];
        return user.Length is >= 5 and <= 30 && user.All(char.IsAsciiDigit) ? $"{user}@{domain}" : null;
    }

    /// <summary>Telefono en digitos; null para ids privados (@lid).</summary>
    public static string? Phone(string? jid)
        => NormalizePerson(jid) is { } j && j.EndsWith("@s.whatsapp.net", StringComparison.Ordinal) ? j[..j.IndexOf('@')] : null;

    /// <summary>Audiencia de un estado: el numero propio primero (es donde el telefono muestra "Visto por" y cae en el
    /// primer lote, el unico que Evolution confirma) y luego las personas, sin grupos ni repetidos.</summary>
    public static IReadOnlyList<string> BuildStatusAudience(IEnumerable<string?> contactJids, string? ownerJid)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in contactJids.Prepend(ownerJid))
        {
            if (NormalizePerson(raw) is { } j && seen.Add(j)) { result.Add(j); }
        }
        return result;
    }
}
