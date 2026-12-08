using System.Globalization;
using System.Text.Json;
using CubotRedManager.Application.Abstractions;
using CubotRedManager.Domain.Entities;
using CubotRedManager.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CubotRedManager.Application.Tenancy;

// === Contratos ======================================================================

/// <summary>Mensaje con el contacto. Source: "cubot" (guardado por el webhook en la bandeja) |
/// "telefono" (historial leido del telefono via Evolution). Direction: "in" (del contacto) | "out".</summary>
public sealed record ContactMessageDto(string Source, string Direction, DateTimeOffset? SentAt, string Type, string Text, string? LineName, string? Id = null);

public sealed record ContactMessagesDto(
    Guid ContactId,
    string Phone,
    string Name,
    int StoredCount,
    int PhoneCount,
    IReadOnlyList<ContactMessageDto> Messages,
    string? PhoneHistoryNote);

/// <summary>Campo del perfil tal como lo debe llenar la IA: tipo, opciones validas y valor actual.</summary>
public sealed record ContactProfilingFieldDto(
    string Key,
    string Label,
    string Section,
    string Type,
    IReadOnlyList<string> Options,
    string? Description,
    string? CurrentValue);

public sealed record ContactProfilingContextDto(
    ContactDto Contact,
    IReadOnlyList<ContactProfilingFieldDto> Fields,
    IReadOnlyList<ContactProductAffinityDto> Products,
    IReadOnlyList<ContactOrderDto> RecentOrders,
    ContactMessagesDto Conversation,
    string Guide);

/// <summary>Perfilado propuesto por una IA. FieldValues: llave -> valor en el formato del tipo.
/// OnlyEmpty (default true) = no pisa valores que ya existan (los puso un humano o una corrida anterior).
/// AddTags se suman a las existentes. NotesAppend se agrega al final de las notas con fecha.
/// Name/Email/City/Country solo se llenan si estan vacios (o si el nombre es el mismo numero).</summary>
public sealed record AiProfileRequest(
    Dictionary<string, string?>? FieldValues,
    IReadOnlyList<string>? AddTags = null,
    string? NotesAppend = null,
    bool OnlyEmpty = true,
    string? Name = null,
    string? Email = null,
    string? City = null,
    string? Country = null,
    string? Source = null);

public sealed record AiProfileRejectedField(string Key, string? Value, string Reason);

public sealed record AiProfileResult(
    bool Ok,
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> SkippedExisting,
    IReadOnlyList<AiProfileRejectedField> Rejected,
    ContactDto? Contact);

public interface IContactAiService
{
    /// <summary>Mensajes con el contacto. source: all | cubot | telefono.</summary>
    Task<ContactMessagesDto?> GetMessagesAsync(Guid contactId, int take = 100, string? source = "all", CancellationToken cancellationToken = default);

    /// <summary>Todo lo que una IA necesita para perfilar en una sola llamada.</summary>
    Task<ContactProfilingContextDto?> GetProfilingContextAsync(Guid contactId, int messagesTake = 100, string? source = "all", CancellationToken cancellationToken = default);

    /// <summary>Aplica el perfilado validando cada valor contra el tipo y opciones del campo.</summary>
    Task<AiProfileResult?> ApplyProfileAsync(Guid contactId, AiProfileRequest request, Guid actorUserId, CancellationToken cancellationToken = default);
}

// === Implementacion =================================================================

public sealed class ContactAiService : IContactAiService
{
    private readonly IApplicationDbContext _db;
    private readonly IContactService _contacts;
    private readonly IWhatsAppConnectorService _connector;
    private readonly IAuditWriter _audit;
    private readonly TimeProvider _time;

    public ContactAiService(IApplicationDbContext db, IContactService contacts, IWhatsAppConnectorService connector,
        IAuditWriter audit, TimeProvider time)
    {
        _db = db;
        _contacts = contacts;
        _connector = connector;
        _audit = audit;
        _time = time;
    }

    public async Task<ContactMessagesDto?> GetMessagesAsync(Guid contactId, int take = 100, string? source = "all", CancellationToken cancellationToken = default)
    {
        var contact = await _db.Contacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contactId, cancellationToken);
        if (contact is null) { return null; }
        var n = Math.Clamp(take, 1, 500);
        var src = (source ?? "all").Trim().ToLowerInvariant();
        var wantStored = src is "all" or "cubot";
        var wantPhone = src is "all" or "telefono" or "phone";

        var stored = new List<(string? ExternalId, ContactMessageDto Dto)>();
        if (wantStored)
        {
            var digits = contact.Phone;
            var tail = digits.Length > 10 ? digits[^10..] : digits;
            var convs = await _db.Conversations.AsNoTracking()
                .Where(c => c.ContactPhone.Contains(tail))
                .Select(c => new { c.Id, c.ContactPhone, c.WhatsAppLineId })
                .ToListAsync(cancellationToken);
            var convIds = convs
                .Where(c => SamePhone(c.ContactPhone, digits))
                .Select(c => c.Id)
                .ToList();
            if (convIds.Count > 0)
            {
                var lineNames = await _db.WhatsAppLines.AsNoTracking()
                    .Select(l => new { l.Id, l.InstanceName })
                    .ToDictionaryAsync(l => l.Id, l => l.InstanceName, cancellationToken);
                var convLine = convs.ToDictionary(c => c.Id, c => c.WhatsAppLineId);
                var rows = await _db.Messages.AsNoTracking()
                    .Where(m => convIds.Contains(m.ConversationId))
                    .OrderByDescending(m => m.SentAt)
                    .Take(n)
                    .Select(m => new { m.ConversationId, m.Direction, m.SentAt, m.MessageType, m.MediaType, m.Body, m.ExternalId })
                    .ToListAsync(cancellationToken);
                foreach (var m in rows)
                {
                    var lineId = convLine.GetValueOrDefault(m.ConversationId);
                    var text = string.IsNullOrWhiteSpace(m.Body)
                        ? (m.MediaType == MessageMediaType.None ? "[" + m.MessageType + "]" : "[" + m.MediaType.ToString().ToLowerInvariant() + "]")
                        : m.Body;
                    stored.Add((m.ExternalId, new ContactMessageDto("cubot",
                        m.Direction == MessageDirection.Inbound ? "in" : "out",
                        m.SentAt, m.MessageType, text,
                        lineId is Guid lid ? lineNames.GetValueOrDefault(lid) : null, m.ExternalId)));
                }
            }
        }

        var phone = new List<ContactMessageDto>();
        string? note = null;
        if (wantPhone)
        {
            var hist = await _connector.FetchPhoneHistoryAsync(contact.Phone, n, cancellationToken);
            note = hist.Error;
            var known = stored.Where(s => s.ExternalId is not null).Select(s => s.ExternalId!).ToHashSet();
            phone = hist.Messages
                .Where(m => m.ExternalId is null || !known.Contains(m.ExternalId))
                .Select(m => new ContactMessageDto("telefono", m.Direction, m.SentAt, m.Type, m.Text, m.LineName, m.ExternalId))
                .ToList();
        }

        var merged = stored.Select(s => s.Dto).Concat(phone)
            .OrderByDescending(m => m.SentAt ?? DateTimeOffset.MinValue)
            .Take(n)
            .OrderBy(m => m.SentAt ?? DateTimeOffset.MinValue)
            .ToList();
        return new ContactMessagesDto(contact.Id, contact.Phone, contact.Name,
            merged.Count(m => m.Source == "cubot"), merged.Count(m => m.Source == "telefono"), merged, note);
    }

    public async Task<ContactProfilingContextDto?> GetProfilingContextAsync(Guid contactId, int messagesTake = 100, string? source = "all", CancellationToken cancellationToken = default)
    {
        var detail = await _contacts.GetAsync(contactId, cancellationToken);
        if (detail is null) { return null; }
        var fields = await _contacts.ListFieldsAsync(false, cancellationToken);
        var profilingFields = fields
            .Where(f => f.FieldType != ContactFieldType.Separator)
            .Select(f => new ContactProfilingFieldDto(
                f.FieldKey, f.Label, f.Section, f.FieldType.ToString(), SplitOptions(f.Options), f.Description,
                detail.Contact.FieldValues.GetValueOrDefault(f.FieldKey)))
            .ToList();
        var messages = await GetMessagesAsync(contactId, messagesTake, source, cancellationToken)
            ?? new ContactMessagesDto(contactId, detail.Contact.Phone, detail.Contact.Name, 0, 0, Array.Empty<ContactMessageDto>(), null);
        return new ContactProfilingContextDto(detail.Contact, profilingFields, detail.Products,
            detail.Orders.OrderByDescending(o => o.OrderedAt).Take(10).ToList(), messages, Guide);
    }

    public async Task<AiProfileResult?> ApplyProfileAsync(Guid contactId, AiProfileRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var contact = await _db.Contacts.FirstOrDefaultAsync(c => c.Id == contactId, cancellationToken);
        if (contact is null) { return null; }
        var fields = (await _contacts.ListFieldsAsync(true, cancellationToken)).ToDictionary(f => f.FieldKey, StringComparer.OrdinalIgnoreCase);

        var current = ParseValues(contact.FieldValuesJson);
        var applied = new List<string>();
        var skipped = new List<string>();
        var rejected = new List<AiProfileRejectedField>();

        foreach (var (rawKey, rawValue) in request.FieldValues ?? new Dictionary<string, string?>())
        {
            if (string.IsNullOrWhiteSpace(rawKey) || string.IsNullOrWhiteSpace(rawValue)) { continue; }
            if (!fields.TryGetValue(rawKey.Trim(), out var field))
            {
                rejected.Add(new AiProfileRejectedField(rawKey, rawValue, "Campo inexistente. Usa las llaves de GET /api/contacts/{id}/ai-context."));
                continue;
            }
            if (field.FieldType == ContactFieldType.Separator) { continue; }
            var (ok, normalized, reason) = Normalize(field, rawValue.Trim());
            if (!ok)
            {
                rejected.Add(new AiProfileRejectedField(field.FieldKey, rawValue, reason!));
                continue;
            }
            if (request.OnlyEmpty && !string.IsNullOrWhiteSpace(current.GetValueOrDefault(field.FieldKey))
                && current[field.FieldKey] != normalized)
            {
                skipped.Add(field.FieldKey);
                continue;
            }
            current[field.FieldKey] = normalized!;
            applied.Add(field.FieldKey);
        }
        contact.FieldValuesJson = current.Count > 0 ? JsonSerializer.Serialize(current) : null;

        // Columnas basicas: solo completar huecos.
        if (!string.IsNullOrWhiteSpace(request.Name) && (string.IsNullOrWhiteSpace(contact.Name) || contact.Name == contact.Phone || contact.Name == "+" + contact.Phone))
        {
            contact.Name = Cap(request.Name.Trim(), 200); applied.Add("name");
        }
        if (!string.IsNullOrWhiteSpace(request.Email) && string.IsNullOrWhiteSpace(contact.Email))
        {
            if (request.Email.Contains('@')) { contact.Email = Cap(request.Email.Trim(), 200); applied.Add("email"); }
            else { rejected.Add(new AiProfileRejectedField("email", request.Email, "Email invalido.")); }
        }
        if (!string.IsNullOrWhiteSpace(request.City) && string.IsNullOrWhiteSpace(contact.City)) { contact.City = Cap(request.City.Trim(), 120); applied.Add("city"); }
        if (!string.IsNullOrWhiteSpace(request.Country) && string.IsNullOrWhiteSpace(contact.Country)) { contact.Country = Cap(request.Country.Trim(), 80); applied.Add("country"); }

        if (request.AddTags is { Count: > 0 })
        {
            var tags = (contact.Tags ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            foreach (var t in request.AddTags.Select(t => (t ?? string.Empty).Trim().ToLowerInvariant().Replace(",", " ")).Where(t => t.Length > 0))
            {
                if (!tags.Contains(t)) { tags.Add(t); }
            }
            var joined = string.Join(",", tags);
            if (joined.Length <= 1000) { contact.Tags = joined.Length > 0 ? joined : null; applied.Add("tags"); }
            else { rejected.Add(new AiProfileRejectedField("tags", null, "Demasiadas etiquetas (max 1000 caracteres).")); }
        }

        if (!string.IsNullOrWhiteSpace(request.NotesAppend))
        {
            var stamp = _time.GetUtcNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var who = string.IsNullOrWhiteSpace(request.Source) ? "IA" : Cap(request.Source.Trim(), 40);
            var block = $"[{stamp} {who}] {request.NotesAppend.Trim()}";
            var notes = string.IsNullOrWhiteSpace(contact.Notes) ? block : contact.Notes + "\n\n" + block;
            contact.Notes = notes.Length <= 20000 ? notes : notes[^20000..];
            applied.Add("notes");
        }

        contact.AiProfiledAt = _time.GetUtcNow();
        // Sin valores en el audit: el perfil puede tener datos sensibles (salud, Ley 1581).
        _audit.Write(actorUserId, "contact.profile.ai", nameof(Contact), contact.Id,
            previousValue: null,
            newValue: new { applied, skipped, rejected = rejected.Select(r => r.Key).ToList(), source = request.Source },
            tenantId: contact.TenantId);
        await _db.SaveChangesAsync(cancellationToken);

        var dto = (await _contacts.GetAsync(contact.Id, cancellationToken))?.Contact;
        return new AiProfileResult(true, applied, skipped, rejected, dto);
    }

    // ---------------------------------------------------------------------------------

    private static (bool Ok, string? Value, string? Reason) Normalize(ContactFieldDto field, string value)
    {
        var options = SplitOptions(field.Options);
        switch (field.FieldType)
        {
            case ContactFieldType.Select:
            {
                var match = options.FirstOrDefault(o => string.Equals(o, value, StringComparison.OrdinalIgnoreCase));
                return match is null
                    ? (false, null, "Valor fuera de las opciones: " + string.Join(" | ", options))
                    : (true, match, null);
            }
            case ContactFieldType.MultiSelect:
            {
                List<string> items;
                if (value.StartsWith('['))
                {
                    try { items = JsonSerializer.Deserialize<List<string>>(value) ?? new(); }
                    catch (JsonException) { return (false, null, "MultiSelect espera un arreglo JSON de strings."); }
                }
                else { items = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(); }
                var resolved = new List<string>();
                foreach (var it in items)
                {
                    var match = options.FirstOrDefault(o => string.Equals(o, it, StringComparison.OrdinalIgnoreCase));
                    if (match is null) { return (false, null, $"'{it}' no es una opcion valida: " + string.Join(" | ", options)); }
                    if (!resolved.Contains(match)) { resolved.Add(match); }
                }
                return resolved.Count == 0 ? (false, null, "Lista vacia.") : (true, JsonSerializer.Serialize(resolved), null);
            }
            case ContactFieldType.Boolean:
            {
                var v = value.ToLowerInvariant();
                if (v is "true" or "si" or "sí" or "yes" or "1") { return (true, "true", null); }
                if (v is "false" or "no" or "0") { return (true, "false", null); }
                return (false, null, "Boolean espera true o false.");
            }
            case ContactFieldType.Rating:
                return int.TryParse(value, out var r) && r is >= 1 and <= 5
                    ? (true, r.ToString(CultureInfo.InvariantCulture), null)
                    : (false, null, "Rating espera un entero de 1 a 5.");
            case ContactFieldType.Number:
            case ContactFieldType.Currency:
                return decimal.TryParse(value.Replace(",", "."), NumberStyles.Number, CultureInfo.InvariantCulture, out var d)
                    ? (true, d.ToString(CultureInfo.InvariantCulture), null)
                    : (false, null, "Se espera un numero (punto decimal).");
            case ContactFieldType.Date:
                return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    ? (true, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null)
                    : (false, null, "Fecha en formato yyyy-MM-dd.");
            case ContactFieldType.Email:
                return value.Contains('@') ? (true, value, null) : (false, null, "Email invalido.");
            case ContactFieldType.Phone:
            {
                var digits = new string(value.Where(char.IsDigit).ToArray());
                return digits.Length >= 7 ? (true, digits, null) : (false, null, "Telefono invalido.");
            }
            case ContactFieldType.Text:
                return (true, Cap(value, 500), null);
            default:
                return (true, Cap(value, 4000), null);
        }
    }

    private static IReadOnlyList<string> SplitOptions(string? options) =>
        string.IsNullOrWhiteSpace(options)
            ? Array.Empty<string>()
            : options.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static Dictionary<string, string> ParseValues(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) { return new Dictionary<string, string>(); }
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>(); }
        catch (JsonException) { return new Dictionary<string, string>(); }
    }

    private static bool SamePhone(string? a, string b)
    {
        var da = new string((a ?? string.Empty).Where(char.IsDigit).ToArray());
        if (da.Length == 0) { return false; }
        if (da == b) { return true; }
        // Tolera numeros guardados con o sin indicativo de pais.
        var shorter = da.Length < b.Length ? da : b;
        var longer = da.Length < b.Length ? b : da;
        return shorter.Length >= 8 && longer.EndsWith(shorter, StringComparison.Ordinal);
    }

    private static string Cap(string s, int max) => s.Length <= max ? s : s[..max];

    private const string Guide =
        "Perfila al contacto SOLO con evidencia de los mensajes, compras y datos existentes; si no hay evidencia, no envies el campo. " +
        "Envia el resultado a POST /api/contacts/{id}/ai-profile con fieldValues usando las llaves de 'fields'. " +
        "Formatos: Select = exactamente una de 'options'; MultiSelect = arreglo JSON de opciones validas (ej. [\"Citricos\"]); " +
        "Boolean = true|false; Rating = entero 1-5; Number/Currency = numero con punto decimal; Date = yyyy-MM-dd; Text/TextArea = texto libre breve. " +
        "Por defecto onlyEmpty=true: no se sobreescriben valores existentes. No marques consentimientos (acepta_whatsapp, acepta_email, fecha_autorizacion) " +
        "salvo que el contacto lo haya dicho explicitamente en un mensaje. Datos de salud: registra solo lo que el contacto conto, sin diagnosticar. " +
        "Usa notesAppend para un resumen corto (2-4 lineas) de lo aprendido y addTags para segmentos utiles (ej. interes-peso, precio-sensible).";
}
