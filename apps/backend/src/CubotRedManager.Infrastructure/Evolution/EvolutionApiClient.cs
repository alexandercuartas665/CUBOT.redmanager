using System.Net.Http.Json;
using System.Text.Json;
using CubotRedManager.Application.Admin;

namespace CubotRedManager.Infrastructure.Evolution;

/// <summary>
/// Cliente HTTP del servidor Evolution API (v2): comprobar conexion, crear/conectar instancia,
/// estado, eliminar y enviar mensajes. La API key (global o del servidor propio) va en el header "apikey".
/// </summary>
public sealed class EvolutionApiClient : IEvolutionApiClient
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    // Un estado se difunde a todos los contactos antes de responder: con agendas grandes pasa de 20 s.
    // El HttpClient se registra con un tope mayor (ver DependencyInjection).
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(120);
    private readonly HttpClient _http;

    public EvolutionApiClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<EvolutionPingResult> CheckAsync(string baseUrl, string apiKey, CancellationToken cancellationToken = default)
    {
        try
        {
            using var resp = await SendAsync(HttpMethod.Get, baseUrl, "/instance/fetchInstances", apiKey, content: null, cancellationToken);
            var code = (int)resp.StatusCode;
            if (resp.IsSuccessStatusCode) { return new EvolutionPingResult(true, true, code, "OK"); }
            return new EvolutionPingResult(true, false, code, code is 401 or 403 ? "Unauthorized" : $"HTTP {code}");
        }
        catch (Exception ex)
        {
            return new EvolutionPingResult(false, false, null, ex.GetType().Name);
        }
    }

    public async Task<EvolutionInstanceResult> CreateInstanceAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default)
    {
        var body = new { instanceName, qrcode = true, integration = "WHATSAPP-BAILEYS" };
        try
        {
            using var resp = await SendAsync(HttpMethod.Post, baseUrl, "/instance/create", apiKey, JsonContent.Create(body), cancellationToken);
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                if ((int)resp.StatusCode is 403 or 409 || json.Contains("already in use", StringComparison.OrdinalIgnoreCase))
                {
                    return await ConnectAsync(baseUrl, apiKey, instanceName, cancellationToken);
                }
                return new EvolutionInstanceResult(false, null, null, null, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
            }
            using var doc = JsonDocument.Parse(json);
            return new EvolutionInstanceResult(true, ExtractQr(doc.RootElement), ExtractState(doc.RootElement), null, null);
        }
        catch (Exception ex)
        {
            return new EvolutionInstanceResult(false, null, null, null, ex.Message);
        }
    }

    public async Task<EvolutionInstanceResult> ConnectAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default)
    {
        try
        {
            using var resp = await SendAsync(HttpMethod.Get, baseUrl, $"/instance/connect/{Uri.EscapeDataString(instanceName)}", apiKey, content: null, cancellationToken);
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new EvolutionInstanceResult(false, null, null, null, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
            }
            using var doc = JsonDocument.Parse(json);
            return new EvolutionInstanceResult(true, ExtractQr(doc.RootElement), ExtractState(doc.RootElement), null, null);
        }
        catch (Exception ex)
        {
            return new EvolutionInstanceResult(false, null, null, null, ex.Message);
        }
    }

    public async Task<EvolutionInstanceResult> GetStateAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default)
    {
        try
        {
            using var resp = await SendAsync(HttpMethod.Get, baseUrl, $"/instance/connectionState/{Uri.EscapeDataString(instanceName)}", apiKey, content: null, cancellationToken);
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new EvolutionInstanceResult(false, null, null, null, $"HTTP {(int)resp.StatusCode}");
            }
            using var doc = JsonDocument.Parse(json);
            return new EvolutionInstanceResult(true, null, ExtractState(doc.RootElement), null, null);
        }
        catch (Exception ex)
        {
            return new EvolutionInstanceResult(false, null, null, null, ex.Message);
        }
    }

    public async Task<bool> DeleteInstanceAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default)
    {
        try
        {
            try { (await SendAsync(HttpMethod.Delete, baseUrl, $"/instance/logout/{Uri.EscapeDataString(instanceName)}", apiKey, null, cancellationToken)).Dispose(); }
            catch { /* puede no estar conectada */ }
            using var resp = await SendAsync(HttpMethod.Delete, baseUrl, $"/instance/delete/{Uri.EscapeDataString(instanceName)}", apiKey, null, cancellationToken);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<EvolutionSendResult> SendTextAsync(string baseUrl, string apiKey, string instanceName, string phone, string text, CancellationToken cancellationToken = default)
    {
        var body = new { number = phone, text };
        try
        {
            using var resp = await SendAsync(HttpMethod.Post, baseUrl, $"/message/sendText/{Uri.EscapeDataString(instanceName)}", apiKey, JsonContent.Create(body), cancellationToken);
            if (resp.IsSuccessStatusCode) { return new EvolutionSendResult(true, null); }
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            return new EvolutionSendResult(false, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
        }
        catch (Exception ex)
        {
            return new EvolutionSendResult(false, ex.Message);
        }
    }

    public async Task<EvolutionSendResult> SendMediaAsync(string baseUrl, string apiKey, string instanceName, string phone, string mediatype, string base64, string? mimeType, string? fileName, string? caption, CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object>
        {
            ["number"] = phone,
            ["mediatype"] = mediatype,
            ["media"] = base64,
            ["fileName"] = fileName ?? "archivo"
        };
        if (!string.IsNullOrWhiteSpace(mimeType)) { body["mimetype"] = mimeType!; }
        if (!string.IsNullOrWhiteSpace(caption)) { body["caption"] = caption!; }
        return await PostSendAsync(baseUrl, apiKey, $"/message/sendMedia/{Uri.EscapeDataString(instanceName)}", body, cancellationToken);
    }

    public async Task<EvolutionSendResult> SendAudioAsync(string baseUrl, string apiKey, string instanceName, string phone, string base64, CancellationToken cancellationToken = default)
    {
        var body = new { number = phone, audio = base64 };
        return await PostSendAsync(baseUrl, apiKey, $"/message/sendWhatsAppAudio/{Uri.EscapeDataString(instanceName)}", body, cancellationToken);
    }

    public async Task<EvolutionSendResult> SendLocationAsync(string baseUrl, string apiKey, string instanceName, string phone, double latitude, double longitude, string? name, string? address, CancellationToken cancellationToken = default)
    {
        var body = new { number = phone, name = name ?? "", address = address ?? "", latitude, longitude };
        return await PostSendAsync(baseUrl, apiKey, $"/message/sendLocation/{Uri.EscapeDataString(instanceName)}", body, cancellationToken);
    }

    public async Task<EvolutionSendResult> SendReactionAsync(string baseUrl, string apiKey, string instanceName, string remoteJid, string messageId, string emoji, CancellationToken cancellationToken = default)
    {
        // Evolution v2: la reaccion se identifica por la clave del mensaje original. fromMe=false porque
        // reaccionamos a un mensaje entrante (del cliente). reaction = "" quitaria la reaccion.
        var body = new { key = new { remoteJid, fromMe = false, id = messageId }, reaction = emoji };
        return await PostSendAsync(baseUrl, apiKey, $"/message/sendReaction/{Uri.EscapeDataString(instanceName)}", body, cancellationToken);
    }

    public async Task<EvolutionSendResult> SetWebhookAsync(string baseUrl, string apiKey, string instanceName, string webhookUrl, string token, CancellationToken cancellationToken = default)
    {
        var body = new
        {
            webhook = new
            {
                enabled = true,
                url = webhookUrl,
                headers = new Dictionary<string, string>
                {
                    ["x-webhook-token"] = token,
                    ["Content-Type"] = "application/json"
                },
                byEvents = false,
                base64 = false,
                // MESSAGES_UPDATE trae las vistas de los estados (ADR 0005); los demas acuses se ignoran.
                events = new[] { "MESSAGES_UPSERT", "MESSAGES_UPDATE" }
            }
        };
        return await PostSendAsync(baseUrl, apiKey, $"/webhook/set/{Uri.EscapeDataString(instanceName)}", body, cancellationToken);
    }

    public async Task<EvolutionStatusResult> SendStatusAsync(string baseUrl, string apiKey, string instanceName, string type, string content, string? caption, string? backgroundColor, IReadOnlyList<string>? audience, CancellationToken cancellationToken = default)
    {
        var body = EvolutionStatusPayload.Build(type, content, caption, backgroundColor, audience);
        try
        {
            using var resp = await SendAsync(HttpMethod.Post, baseUrl, $"/message/sendStatus/{Uri.EscapeDataString(instanceName)}",
                apiKey, JsonContent.Create(body), cancellationToken, StatusTimeout);
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            return resp.IsSuccessStatusCode
                ? new EvolutionStatusResult(true, EvolutionStatusPayload.ReadMessageId(json), null)
                : new EvolutionStatusResult(false, null, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new EvolutionStatusResult(false, null,
                "Evolution no respondio a tiempo. El estado pudo haber salido: revisalo en el telefono antes de reintentar.");
        }
        catch (HttpRequestException ex)
        {
            return new EvolutionStatusResult(false, null, "No se pudo conectar con Evolution: " + ex.Message);
        }
    }

    public async Task<string?> GetOwnerJidAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default)
    {
        try
        {
            using var resp = await SendAsync(HttpMethod.Get, baseUrl, $"/instance/fetchInstances?instanceName={Uri.EscapeDataString(instanceName)}",
                apiKey, content: null, cancellationToken);
            if (!resp.IsSuccessStatusCode) { return null; }
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cancellationToken));
            var first = doc.RootElement;
            if (first.ValueKind == JsonValueKind.Array)
            {
                if (first.GetArrayLength() == 0) { return null; }
                first = first[0];
            }
            if (TryStr(first, "ownerJid") is { } owner) { return owner; }
            return first.ValueKind == JsonValueKind.Object && first.TryGetProperty("instance", out var inst) ? TryStr(inst, "owner") : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    public async Task<EvolutionGroupsResult> FetchGroupsAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default)
    {
        // Evolution API v2 expone /group/fetchAllGroups/{instance}?getParticipants=false
        var path = $"/group/fetchAllGroups/{Uri.EscapeDataString(instanceName)}?getParticipants=false";
        var groups = new List<EvolutionGroupInfo>();
        try
        {
            using var resp = await SendAsync(HttpMethod.Get, baseUrl, path, apiKey, content: null, cancellationToken);
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new EvolutionGroupsResult(false, groups, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
            }
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            // La respuesta puede venir como arreglo directo o envuelto en {"groups":[...]}
            JsonElement arr = default;
            if (root.ValueKind == JsonValueKind.Array) { arr = root; }
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("groups", out var g) && g.ValueKind == JsonValueKind.Array) { arr = g; }
            else { return new EvolutionGroupsResult(true, groups, null); }

            foreach (var item in arr.EnumerateArray())
            {
                string? jid = TryStr(item, "id") ?? TryStr(item, "remoteJid");
                if (string.IsNullOrWhiteSpace(jid) || !jid!.EndsWith("@g.us", StringComparison.OrdinalIgnoreCase)) { continue; }
                string? name = TryStr(item, "subject") ?? TryStr(item, "name") ?? jid;
                int? count = null;
                if (item.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number && sz.TryGetInt32(out var s)) { count = s; }
                else if (item.TryGetProperty("participants", out var pp) && pp.ValueKind == JsonValueKind.Array) { count = pp.GetArrayLength(); }
                groups.Add(new EvolutionGroupInfo(jid, name!, count));
            }
            return new EvolutionGroupsResult(true, groups, null);
        }
        catch (Exception ex) { return new EvolutionGroupsResult(false, groups, ex.Message); }
    }

    public async Task<EvolutionContactsResult> FetchContactsAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default)
    {
        var contacts = new List<EvolutionContactInfo>();
        try
        {
            // Evolution API v2: POST /chat/findContacts/{instance} con filtro vacio = todos.
            // Una agenda de miles de contactos puede tardar mas que el timeout normal de 20 s.
            var body = new { where = new { } };
            using var resp = await SendAsync(HttpMethod.Post, baseUrl, $"/chat/findContacts/{Uri.EscapeDataString(instanceName)}",
                apiKey, JsonContent.Create(body), cancellationToken, TimeSpan.FromSeconds(90));
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new EvolutionContactsResult(false, contacts, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
            }
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement arr;
            if (root.ValueKind == JsonValueKind.Array) { arr = root; }
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("contacts", out var c) && c.ValueKind == JsonValueKind.Array) { arr = c; }
            else { return new EvolutionContactsResult(true, contacts, null); }

            foreach (var item in arr.EnumerateArray())
            {
                var jid = TryStr(item, "remoteJid") ?? TryStr(item, "id");
                if (string.IsNullOrWhiteSpace(jid)) { continue; }
                contacts.Add(new EvolutionContactInfo(jid, TryStr(item, "pushName") ?? TryStr(item, "name"), TryStr(item, "profilePicUrl")));
            }
            return new EvolutionContactsResult(true, contacts, null);
        }
        catch (Exception ex) { return new EvolutionContactsResult(false, contacts, ex.Message); }
    }

    public Task<EvolutionMessagesResult> FetchMessagesAsync(string baseUrl, string apiKey, string instanceName, string remoteJid, int limit, CancellationToken cancellationToken = default)
        => FetchMessagesPageAsync(baseUrl, apiKey, instanceName, remoteJid, 1, limit, cancellationToken);

    public async Task<EvolutionMessagesResult> FetchMessagesPageAsync(string baseUrl, string apiKey, string instanceName, string remoteJid, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var list = new List<EvolutionMessageInfo>();
        int? total = null, pages = null;
        try
        {
            // Evolution v2: { where:{ key:{ remoteJid } }, page, offset } -> offset = tamano de pagina.
            // Responde { messages:{ total, pages, currentPage, records:[...] } } ordenado del mas reciente al mas antiguo.
            var body = new { where = new { key = new { remoteJid } }, page = Math.Max(1, page), offset = Math.Clamp(pageSize, 1, 500) };
            using var resp = await SendAsync(HttpMethod.Post, baseUrl, $"/chat/findMessages/{Uri.EscapeDataString(instanceName)}",
                apiKey, JsonContent.Create(body), cancellationToken, TimeSpan.FromSeconds(60));
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new EvolutionMessagesResult(false, list, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
            }
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement arr = default;
            var found = false;
            if (root.ValueKind == JsonValueKind.Array) { arr = root; found = true; }
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("messages", out var m))
            {
                if (m.ValueKind == JsonValueKind.Array) { arr = m; found = true; }
                else if (m.ValueKind == JsonValueKind.Object && m.TryGetProperty("records", out var r) && r.ValueKind == JsonValueKind.Array)
                {
                    arr = r; found = true;
                    total = TryInt(m, "total");
                    pages = TryInt(m, "pages");
                }
            }
            if (!found) { return new EvolutionMessagesResult(true, list, null, total ?? 0, pages ?? 0); }

            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) { continue; }
                string? id = null;
                string? jid = null;
                string? jidAlt = null;
                bool fromMe = false;
                if (item.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.Object)
                {
                    id = TryStr(key, "id");
                    jid = TryStr(key, "remoteJid");
                    jidAlt = TryStr(key, "remoteJidAlt");
                    fromMe = key.TryGetProperty("fromMe", out var fm) && fm.ValueKind == JsonValueKind.True;
                }
                var type = TryStr(item, "messageType") ?? "unknown";
                DateTimeOffset? sentAt = null;
                if (item.TryGetProperty("messageTimestamp", out var ts))
                {
                    long secs = 0;
                    if (ts.ValueKind == JsonValueKind.Number && ts.TryGetInt64(out var n)) { secs = n; }
                    else if (ts.ValueKind == JsonValueKind.String && long.TryParse(ts.GetString(), out var n2)) { secs = n2; }
                    if (secs > 0) { sentAt = secs > 100_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(secs) : DateTimeOffset.FromUnixTimeSeconds(secs); }
                }
                var text = item.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.Object ? ExtractText(msg) : null;
                if (string.IsNullOrWhiteSpace(text))
                {
                    if (type is "protocolMessage" or "reactionMessage" or "senderKeyDistributionMessage" or "messageContextInfo") { continue; }
                    text = "[" + type.Replace("Message", string.Empty) + "]";
                }
                list.Add(new EvolutionMessageInfo(id, fromMe, sentAt, type, text, jid, jidAlt));
            }
            return new EvolutionMessagesResult(true, list, null, total, pages);
        }
        catch (Exception ex) { return new EvolutionMessagesResult(false, list, ex.Message); }
    }

    public async Task<EvolutionChatsResult> FetchChatsAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default)
    {
        var chats = new List<EvolutionChatInfo>();
        try
        {
            using var resp = await SendAsync(HttpMethod.Post, baseUrl, $"/chat/findChats/{Uri.EscapeDataString(instanceName)}",
                apiKey, JsonContent.Create(new { where = new { } }), cancellationToken, TimeSpan.FromSeconds(90));
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                return new EvolutionChatsResult(false, chats, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
            }
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement arr;
            if (root.ValueKind == JsonValueKind.Array) { arr = root; }
            else if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("chats", out var c) && c.ValueKind == JsonValueKind.Array) { arr = c; }
            else { return new EvolutionChatsResult(true, chats, null); }

            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) { continue; }
                var jid = TryStr(item, "remoteJid") ?? TryStr(item, "id");
                if (string.IsNullOrWhiteSpace(jid)) { continue; }
                DateTimeOffset? last = null;
                string? alt = TryStr(item, "remoteJidAlt");
                string? lastName = null;
                if (item.TryGetProperty("lastMessage", out var lmk) && lmk.ValueKind == JsonValueKind.Object
                    && lmk.TryGetProperty("key", out var lk) && lk.ValueKind == JsonValueKind.Object)
                {
                    alt ??= TryStr(lk, "remoteJidAlt");
                    // pushName del ultimo mensaje es el nombre del contacto solo si lo escribio el.
                    if (!(lk.TryGetProperty("fromMe", out var fm) && fm.ValueKind == JsonValueKind.True)) { lastName = TryStr(lmk, "pushName"); }
                }
                if (item.TryGetProperty("lastMessage", out var lm) && lm.ValueKind == JsonValueKind.Object
                    && lm.TryGetProperty("messageTimestamp", out var ts))
                {
                    long secs = 0;
                    if (ts.ValueKind == JsonValueKind.Number && ts.TryGetInt64(out var n)) { secs = n; }
                    else if (ts.ValueKind == JsonValueKind.String && long.TryParse(ts.GetString(), out var n2)) { secs = n2; }
                    if (secs > 0) { last = secs > 100_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(secs) : DateTimeOffset.FromUnixTimeSeconds(secs); }
                }
                if (last is null && DateTimeOffset.TryParse(TryStr(item, "updatedAt"), out var up)) { last = up; }
                var name = TryStr(item, "pushName") ?? TryStr(item, "name");
                if (string.IsNullOrWhiteSpace(name)) { name = string.IsNullOrWhiteSpace(lastName) ? null : lastName; }
                chats.Add(new EvolutionChatInfo(jid, name, last, alt));
            }
            return new EvolutionChatsResult(true, chats, null);
        }
        catch (Exception ex) { return new EvolutionChatsResult(false, chats, ex.Message); }
    }

    private static int? TryInt(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var v)) { return null; }
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) { return n; }
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var n2)) { return n2; }
        return null;
    }

    /// <summary>Saca el texto legible de un objeto "message" de Baileys (texto, caption o nombre de archivo).</summary>
    private static string? ExtractText(JsonElement msg)
    {
        var plain = TryStr(msg, "conversation");
        if (!string.IsNullOrWhiteSpace(plain)) { return plain; }
        foreach (var (prop, field) in new[]
        {
            ("extendedTextMessage", "text"), ("imageMessage", "caption"), ("videoMessage", "caption"),
            ("documentMessage", "caption"), ("documentWithCaptionMessage", "caption"),
            ("buttonsResponseMessage", "selectedDisplayText"), ("listResponseMessage", "title"),
            ("templateButtonReplyMessage", "selectedDisplayText"), ("documentMessage", "fileName")
        })
        {
            if (msg.TryGetProperty(prop, out var inner) && inner.ValueKind == JsonValueKind.Object)
            {
                var v = TryStr(inner, field);
                if (!string.IsNullOrWhiteSpace(v)) { return v; }
            }
        }
        if (msg.TryGetProperty("locationMessage", out var loc) && loc.ValueKind == JsonValueKind.Object)
        {
            return "[ubicacion] " + (TryStr(loc, "name") ?? TryStr(loc, "address") ?? string.Empty);
        }
        return null;
    }

    private static string? TryStr(JsonElement el, string prop)
        => el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private async Task<EvolutionSendResult> PostSendAsync(string baseUrl, string apiKey, string path, object body, CancellationToken ct)
    {
        try
        {
            using var resp = await SendAsync(HttpMethod.Post, baseUrl, path, apiKey, JsonContent.Create(body), ct);
            if (resp.IsSuccessStatusCode) { return new EvolutionSendResult(true, null); }
            var json = await resp.Content.ReadAsStringAsync(ct);
            return new EvolutionSendResult(false, $"HTTP {(int)resp.StatusCode}: {Trim(json)}");
        }
        catch (Exception ex)
        {
            return new EvolutionSendResult(false, ex.Message);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string baseUrl, string path, string apiKey, HttpContent? content, CancellationToken ct, TimeSpan? timeout = null)
    {
        var url = $"{baseUrl.TrimEnd('/')}{path}";
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.TryAddWithoutValidation("apikey", apiKey);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? Timeout);
        return await _http.SendAsync(request, cts.Token);
    }

    private static string? ExtractQr(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("qrcode", out var qr) && qr.ValueKind == JsonValueKind.Object)
            {
                if (qr.TryGetProperty("base64", out var b) && b.ValueKind == JsonValueKind.String) { return b.GetString(); }
                if (qr.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String) { return c.GetString(); }
            }
            if (root.TryGetProperty("base64", out var b2) && b2.ValueKind == JsonValueKind.String) { return b2.GetString(); }
        }
        return null;
    }

    private static string? ExtractState(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("instance", out var inst) && inst.ValueKind == JsonValueKind.Object
                && inst.TryGetProperty("state", out var s1) && s1.ValueKind == JsonValueKind.String)
            {
                return s1.GetString();
            }
            if (root.TryGetProperty("state", out var s2) && s2.ValueKind == JsonValueKind.String) { return s2.GetString(); }
        }
        return null;
    }

    private static string Trim(string s) => s.Length > 200 ? s[..200] : s;
}
