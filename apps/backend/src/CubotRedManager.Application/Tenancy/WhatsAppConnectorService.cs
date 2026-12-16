using CubotRedManager.Application.Abstractions;
using CubotRedManager.Application.Admin;
using CubotRedManager.Domain.Entities;
using CubotRedManager.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CubotRedManager.Application.Tenancy;

public sealed class WhatsAppConnectorService : IWhatsAppConnectorService
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly ISecretProtector _secretProtector;
    private readonly IEvolutionApiClient _client;
    private readonly IYCloudApiClient _ycloud;
    private readonly IAuditWriter _audit;
    private readonly TimeProvider _timeProvider;

    public WhatsAppConnectorService(
        IApplicationDbContext db,
        ITenantContext tenantContext,
        ISecretProtector secretProtector,
        IEvolutionApiClient client,
        IYCloudApiClient ycloud,
        IAuditWriter audit,
        TimeProvider timeProvider)
    {
        _db = db;
        _tenantContext = tenantContext;
        _secretProtector = secretProtector;
        _client = client;
        _ycloud = ycloud;
        _audit = audit;
        _timeProvider = timeProvider;
    }

    // API key YCloud de la linea, descifrada, o null si falta / no se puede descifrar.
    private string? YCloudApiKey(WhatsAppLine line)
    {
        if (string.IsNullOrWhiteSpace(line.YCloudApiKeyEncrypted)) { return null; }
        try { return _secretProtector.Unprotect(line.YCloudApiKeyEncrypted!); }
        catch { return null; }
    }

    public async Task<EvolutionServerSettingDto> GetServerAsync(CancellationToken cancellationToken = default)
    {
        var cfg = await _db.TenantEvolutionConfigs.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var master = await _db.EvolutionMasterConfigs.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var masterReady = master is not null && !string.IsNullOrWhiteSpace(master.BaseUrl) && !string.IsNullOrWhiteSpace(master.ApiKeyEncrypted);

        return new EvolutionServerSettingDto(
            UseMasterServer: cfg?.UseMasterServer ?? true,
            MasterReady: masterReady,
            MasterBaseUrl: master?.BaseUrl,
            OwnBaseUrl: cfg?.BaseUrl,
            OwnTokenMasked: cfg?.ApiTokenEncrypted is { } enc ? Mask(enc) : null,
            HasOwnToken: cfg?.ApiTokenEncrypted is not null);
    }

    public async Task<EvolutionServerSettingDto?> SetServerAsync(SetEvolutionServerRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (_tenantContext.TenantId is not Guid tenantId)
        {
            return null;
        }

        var cfg = await _db.TenantEvolutionConfigs.FirstOrDefaultAsync(cancellationToken);
        if (cfg is null)
        {
            cfg = new TenantEvolutionConfig { TenantId = tenantId };
            _db.TenantEvolutionConfigs.Add(cfg);
        }

        cfg.UseMasterServer = request.UseMasterServer;
        if (!request.UseMasterServer)
        {
            cfg.BaseUrl = NormalizeBaseUrl(request.OwnBaseUrl);
            if (!string.IsNullOrWhiteSpace(request.OwnApiToken))
            {
                cfg.ApiTokenEncrypted = _secretProtector.Protect(request.OwnApiToken.Trim());
            }
        }
        cfg.IsActive = true;

        _audit.Write(actorUserId, "evolution.server.set", nameof(TenantEvolutionConfig), cfg.Id,
            previousValue: null, newValue: new { cfg.UseMasterServer, cfg.BaseUrl }, tenantId: tenantId);

        await _db.SaveChangesAsync(cancellationToken);
        return await GetServerAsync(cancellationToken);
    }

    public async Task<LineConnectResult> ConnectLineAsync(Guid lineId, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var line = await _db.WhatsAppLines.FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null)
        {
            return new LineConnectResult(false, null, "La linea no existe.");
        }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null)
        {
            return new LineConnectResult(false, null, "No hay servidor Evolution configurado (ni maestro ni propio).");
        }

        var (baseUrl, apiKey) = server.Value;
        var result = await _client.CreateInstanceAsync(baseUrl, apiKey, EvoInstance(line), cancellationToken);
        if (!result.Ok)
        {
            line.Status = WhatsAppLineStatus.Failed;
            line.LastStatusAt = _timeProvider.GetUtcNow();
            await _db.SaveChangesAsync(cancellationToken);
            return new LineConnectResult(false, null, result.Error);
        }

        line.Status = WhatsAppLineStatus.Connecting;
        line.LastStatusAt = _timeProvider.GetUtcNow();
        _audit.Write(actorUserId, "whatsapp-line.connect", nameof(WhatsAppLine), line.Id,
            previousValue: null, newValue: new { instance = EvoInstance(line) }, tenantId: line.TenantId);
        await _db.SaveChangesAsync(cancellationToken);

        // Configura el webhook entrante para recibir mensajes en caliente (si esta configurado).
        // El tenantId va en la URL (mismo esquema que ApplyWebhookToConnectedLinesAsync).
        var (webhookBase, webhookToken) = await EffectiveWebhookBaseAsync(cancellationToken);
        if (webhookBase is not null && webhookToken is not null)
        {
            var webhookUrl = $"{webhookBase}/{line.TenantId:D}";
            await _client.SetWebhookAsync(baseUrl, apiKey, EvoInstance(line), webhookUrl, webhookToken, cancellationToken);
        }

        return new LineConnectResult(true, result.QrBase64, null);
    }

    public async Task<WhatsAppLineDto?> RefreshAsync(Guid lineId, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var line = await _db.WhatsAppLines.FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null)
        {
            return null;
        }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null)
        {
            return Map(line);
        }

        var (baseUrl, apiKey) = server.Value;
        var state = await _client.GetStateAsync(baseUrl, apiKey, EvoInstance(line), cancellationToken);
        if (state.Ok)
        {
            var mapped = state.State?.ToLowerInvariant() switch
            {
                "open" => WhatsAppLineStatus.Connected,
                "connecting" => WhatsAppLineStatus.Connecting,
                "close" => WhatsAppLineStatus.Disconnected,
                _ => line.Status
            };
            if (mapped != line.Status)
            {
                var now = _timeProvider.GetUtcNow();
                line.Status = mapped;
                line.LastStatusAt = now;
                if (mapped == WhatsAppLineStatus.Connected) { line.LastConnectedAt = now; }
                await _db.SaveChangesAsync(cancellationToken);
            }
        }
        return Map(line);
    }

    public async Task<bool> DisconnectAsync(Guid lineId, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var line = await _db.WhatsAppLines.FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null)
        {
            return false;
        }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is not null)
        {
            var (baseUrl, apiKey) = server.Value;
            await _client.DeleteInstanceAsync(baseUrl, apiKey, EvoInstance(line), cancellationToken);
        }

        line.Status = WhatsAppLineStatus.Disconnected;
        line.LastStatusAt = _timeProvider.GetUtcNow();
        _audit.Write(actorUserId, "whatsapp-line.disconnect", nameof(WhatsAppLine), line.Id,
            previousValue: null, newValue: new { instance = EvoInstance(line) }, tenantId: line.TenantId);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteLineAsync(Guid lineId, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var line = await _db.WhatsAppLines.FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null)
        {
            return false;
        }

        // Borra la instancia en Evolution (best-effort) antes de quitar la fila.
        var server = await ResolveServerAsync(cancellationToken);
        if (server is not null)
        {
            var (baseUrl, apiKey) = server.Value;
            try { await _client.DeleteInstanceAsync(baseUrl, apiKey, EvoInstance(line), cancellationToken); }
            catch { /* la instancia puede no existir */ }
        }

        _audit.Write(actorUserId, "whatsapp-line.delete", nameof(WhatsAppLine), line.Id,
            previousValue: new { line.InstanceName, line.Status }, newValue: null, tenantId: line.TenantId);

        _db.WhatsAppLines.Remove(line);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<LineSendResult> SendTestAsync(Guid lineId, string phone, string text, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(text))
        {
            return new LineSendResult(false, "Indica el numero y el mensaje.");
        }
        // IgnoreQueryFilters: el dispatcher invoca esto desde contextos sin tenant scope.
        var line = await _db.WhatsAppLines.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null)
        {
            return new LineSendResult(false, "La linea no existe.");
        }
        // Linea Emulator: no envia a ningun provider. El mensaje saliente ya quedo en BD; aqui solo
        // simulamos exito para que el AgentDispatcher siga su flujo (reacciones, metrica, bitacora).
        if (line.Provider == WhatsAppProvider.Emulator)
        {
            return new LineSendResult(true, null, "emu-" + Guid.NewGuid().ToString("N")[..12]);
        }
        // Linea YCloud (BSP oficial): envia via api.ycloud.com v2 con la API key y el emisor configurado.
        if (line.Provider == WhatsAppProvider.YCloud)
        {
            if (line.Status != WhatsAppLineStatus.Connected) { return new LineSendResult(false, "La linea no esta conectada."); }
            var key = YCloudApiKey(line);
            if (key is null || string.IsNullOrWhiteSpace(line.YCloudPhoneNumberId))
            {
                return new LineSendResult(false, "Faltan la API key o el emisor de la linea YCloud.");
            }
            var digitsYc = new string(phone.Where(char.IsDigit).ToArray());
            var yr = await _ycloud.SendTextAsync(key, line.YCloudPhoneNumberId!, digitsYc, text.Trim(), cancellationToken);
            _audit.Write(actorUserId, "whatsapp-line.test-send", nameof(WhatsAppLine), line.Id,
                previousValue: null, newValue: new { to = digitsYc, provider = "YCloud", ok = yr.IsSuccess }, tenantId: line.TenantId);
            return new LineSendResult(yr.IsSuccess, yr.Error, yr.MessageId);
        }
        if (line.Status != WhatsAppLineStatus.Connected)
        {
            return new LineSendResult(false, "La linea no esta conectada.");
        }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null)
        {
            return new LineSendResult(false, "No hay servidor Evolution configurado.");
        }

        var digits = new string(phone.Where(char.IsDigit).ToArray());
        var (baseUrl, apiKey) = server.Value;
        var result = await _client.SendTextAsync(baseUrl, apiKey, EvoInstance(line), digits, text.Trim(), cancellationToken);

        _audit.Write(actorUserId, "whatsapp-line.test-send", nameof(WhatsAppLine), line.Id,
            previousValue: null, newValue: new { to = digits, ok = result.Ok }, tenantId: line.TenantId);

        return new LineSendResult(result.Ok, result.Error);
    }

    public async Task<LineSendResult> SendMediaAsync(Guid lineId, string phone, MessageMediaType mediaType, string base64, string? mimeType, string? fileName, string? caption, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (await IsEmulatorLineAsync(lineId, cancellationToken))
        {
            return new LineSendResult(true, null, "emu-" + Guid.NewGuid().ToString("N")[..12]);
        }
        // Rama YCloud: no acepta base64 directo; necesita URL publica. Si falta, informar al caller.
        // TODO v2: subir el base64 a nuestro propio bucket y pasar la URL resultante a YCloud.
        var ycLine = await _db.WhatsAppLines.IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.Id == lineId && l.Provider == WhatsAppProvider.YCloud, cancellationToken);
        if (ycLine is not null)
        {
            return new LineSendResult(false, "El envio de media por YCloud requiere URL publica (no base64). Pendiente de v2.");
        }
        var ready = await ReadyLineAsync(lineId, phone, cancellationToken);
        if (ready.Error is not null) { return new LineSendResult(false, ready.Error); }
        var (baseUrl, apiKey, instance, digits) = ready.Value;

        var result = mediaType switch
        {
            MessageMediaType.Audio => await _client.SendAudioAsync(baseUrl, apiKey, instance, digits, base64, cancellationToken),
            MessageMediaType.Image => await _client.SendMediaAsync(baseUrl, apiKey, instance, digits, "image", base64, mimeType, fileName, caption, cancellationToken),
            MessageMediaType.Video => await _client.SendMediaAsync(baseUrl, apiKey, instance, digits, "video", base64, mimeType, fileName, caption, cancellationToken),
            MessageMediaType.Document => await _client.SendMediaAsync(baseUrl, apiKey, instance, digits, "document", base64, mimeType, fileName, caption, cancellationToken),
            _ => new EvolutionSendResult(false, "Tipo de adjunto no soportado.")
        };
        return new LineSendResult(result.Ok, result.Error);
    }

    public async Task<LineSendResult> SendLocationAsync(Guid lineId, string phone, double latitude, double longitude, string? name, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (await IsEmulatorLineAsync(lineId, cancellationToken))
        {
            return new LineSendResult(true, null, "emu-" + Guid.NewGuid().ToString("N")[..12]);
        }
        var ready = await ReadyLineAsync(lineId, phone, cancellationToken);
        if (ready.Error is not null) { return new LineSendResult(false, ready.Error); }
        var (baseUrl, apiKey, instance, digits) = ready.Value;
        var result = await _client.SendLocationAsync(baseUrl, apiKey, instance, digits, latitude, longitude, name, null, cancellationToken);
        return new LineSendResult(result.Ok, result.Error);
    }

    /// <summary>True si la linea existe y es Provider=Emulator. Usado para no-op en el envio saliente
    /// (el agente responde pero el mensaje solo queda en BD, no sale al mundo).</summary>
    private async Task<bool> IsEmulatorLineAsync(Guid lineId, CancellationToken ct)
        => await _db.WhatsAppLines.IgnoreQueryFilters()
            .Where(l => l.Id == lineId)
            .Select(l => (WhatsAppProvider?)l.Provider)
            .FirstOrDefaultAsync(ct) == WhatsAppProvider.Emulator;

    // Resuelve linea conectada + servidor + numero normalizado. Error no nulo si algo falta.
    private async Task<(string Error, (string baseUrl, string apiKey, string instance, string digits) Value)> ReadyLineAsync(Guid lineId, string phone, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(phone)) { return ("Indica el numero.", default); }
        var line = await _db.WhatsAppLines.FirstOrDefaultAsync(l => l.Id == lineId, ct);
        if (line is null) { return ("La linea no existe.", default); }
        if (line.Status != WhatsAppLineStatus.Connected) { return ("La linea no esta conectada.", default); }
        var server = await ResolveServerAsync(ct);
        if (server is null) { return ("No hay servidor Evolution configurado.", default); }
        var (baseUrl, apiKey) = server.Value;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return (null!, (baseUrl, apiKey, EvoInstance(line), digits));
    }

    public async Task<LineGroupsResult> FetchGroupsAsync(Guid lineId, CancellationToken cancellationToken = default)
    {
        var line = await _db.WhatsAppLines.FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null) { return new LineGroupsResult(false, Array.Empty<LineGroupDto>(), "La linea no existe."); }
        if (line.Provider != WhatsAppProvider.Evolution)
        {
            return new LineGroupsResult(false, Array.Empty<LineGroupDto>(), "Solo se listan grupos de lineas Evolution.");
        }
        if (line.Status != WhatsAppLineStatus.Connected)
        {
            return new LineGroupsResult(false, Array.Empty<LineGroupDto>(), "La linea no esta conectada.");
        }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null) { return new LineGroupsResult(false, Array.Empty<LineGroupDto>(), "No hay servidor Evolution configurado."); }
        var (baseUrl, apiKey) = server.Value;
        var res = await _client.FetchGroupsAsync(baseUrl, apiKey, EvoInstance(line), cancellationToken);
        var mapped = res.Groups.Select(g => new LineGroupDto(g.Jid, g.Name, g.ParticipantCount)).ToList();
        return new LineGroupsResult(res.Ok, mapped, res.Error);
    }

    public async Task<PhoneHistoryResult> FetchPhoneHistoryAsync(string phone, int take, CancellationToken cancellationToken = default)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length < 8) { return new PhoneHistoryResult(0, Array.Empty<PhoneHistoryMessageDto>(), "Numero invalido."); }
        var lines = await _db.WhatsAppLines
            .Where(l => l.Provider == WhatsAppProvider.Evolution && l.AllowMessageRead && l.Status == WhatsAppLineStatus.Connected)
            .ToListAsync(cancellationToken);
        if (lines.Count == 0)
        {
            return new PhoneHistoryResult(0, Array.Empty<PhoneHistoryMessageDto>(),
                "Ninguna linea Evolution conectada tiene habilitada la lectura de mensajes del telefono.");
        }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null) { return new PhoneHistoryResult(0, Array.Empty<PhoneHistoryMessageDto>(), "No hay servidor Evolution configurado."); }
        var (baseUrl, apiKey) = server.Value;
        var n = Math.Clamp(take, 1, 500);
        var all = new List<PhoneHistoryMessageDto>();
        var errors = new List<string>();
        foreach (var line in lines)
        {
            // El chat puede estar bajo el numero y/o bajo un "@lid" (privacidad de WhatsApp): se leen ambos.
            var lidMap = await GetLidMapAsync(line, baseUrl, apiKey, cancellationToken);
            var jids = new List<string> { digits + "@s.whatsapp.net" };
            if (lidMap.TryGetValue(digits, out var lids)) { jids.AddRange(lids); }
            foreach (var jid in jids)
            {
                var res = await _client.FetchMessagesAsync(baseUrl, apiKey, EvoInstance(line), jid, n, cancellationToken);
                if (!res.Ok) { errors.Add($"{line.InstanceName}: {res.Error}"); continue; }
                all.AddRange(res.Messages.Select(m => new PhoneHistoryMessageDto(
                    m.Id, line.Id, line.InstanceName, m.FromMe ? "out" : "in", m.SentAt, m.Type, m.Text)));
            }
        }
        var ordered = all
            .GroupBy(m => m.ExternalId ?? Guid.NewGuid().ToString())
            .Select(g => g.First())
            .OrderByDescending(m => m.SentAt ?? DateTimeOffset.MinValue)
            .Take(n)
            .OrderBy(m => m.SentAt ?? DateTimeOffset.MinValue)
            .ToList();
        return new PhoneHistoryResult(lines.Count, ordered, errors.Count > 0 ? string.Join(" | ", errors) : null);
    }

    public async Task<LineChatsResult> FetchLineChatsAsync(Guid lineId, CancellationToken cancellationToken = default)
    {
        var (line, server, error) = await ResolveReadableLineAsync(lineId, cancellationToken);
        if (error is not null) { return new LineChatsResult(false, Array.Empty<LineChatDto>(), error); }
        var res = await _client.FetchChatsAsync(server!.Value.BaseUrl, server.Value.ApiKey, EvoInstance(line!), cancellationToken);
        if (!res.Ok) { return new LineChatsResult(false, Array.Empty<LineChatDto>(), res.Error); }
        var chats = res.Chats
            .Where(c => IsDirectChatJid(c.RemoteJid))
            .GroupBy(c => c.RemoteJid, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(c => c.LastMessageAt ?? DateTimeOffset.MinValue).First())
            .Select(c =>
            {
                var isUser = c.RemoteJid.EndsWith("@s.whatsapp.net", StringComparison.OrdinalIgnoreCase);
                var phone = isUser ? JidDigits(c.RemoteJid)
                    : c.AltJid is { } alt && alt.EndsWith("@s.whatsapp.net", StringComparison.OrdinalIgnoreCase) ? JidDigits(alt) : null;
                return new LineChatDto(c.RemoteJid, isUser ? "user" : "lid", phone, c.Name, c.LastMessageAt, isUser ? null : c.AltJid);
            })
            .OrderByDescending(c => c.LastMessageAt ?? DateTimeOffset.MinValue)
            .ToList();
        return new LineChatsResult(true, chats, null);
    }

    public async Task<LineMessagesPage> FetchLineMessagesPageAsync(Guid lineId, string remoteJid, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var jid = (remoteJid ?? string.Empty).Trim();
        var p = Math.Max(1, page);
        var size = Math.Clamp(pageSize, 1, 500);
        LineMessagesPage Fail(string? lineName, string err) => new(false, lineId, lineName, jid, p, size, null, null, false, Array.Empty<LineMessageDto>(), err);
        if (!IsDirectChatJid(jid)) { return Fail(null, "remoteJid invalido: debe terminar en @s.whatsapp.net o @lid (no se leen grupos ni estados)."); }
        var (line, server, error) = await ResolveReadableLineAsync(lineId, cancellationToken);
        if (error is not null) { return Fail(line?.InstanceName, error); }
        var (baseUrl, apiKey) = (server!.Value.BaseUrl, server.Value.ApiKey);
        var inst = EvoInstance(line!);

        // Un numero puede tener ademas chats "@lid" (WhatsApp movio la conversacion a un identificador
        // de privacidad). Se leen todos: primero los @lid (lo mas reciente) y luego el chat por numero.
        var jids = new List<string>();
        if (jid.EndsWith("@s.whatsapp.net", StringComparison.OrdinalIgnoreCase))
        {
            var lidMap = await GetLidMapAsync(line!, baseUrl, apiKey, cancellationToken);
            if (lidMap.TryGetValue(JidDigits(jid), out var lids)) { jids.AddRange(lids); }
        }
        jids.Add(jid);

        EvolutionMessagesResult res;
        int? total, totalPages;
        if (jids.Count == 1)
        {
            res = await _client.FetchMessagesPageAsync(baseUrl, apiKey, inst, jid, p, size, cancellationToken);
            total = res.Total; totalPages = res.Pages;
        }
        else
        {
            // Paginacion virtual: las paginas de cada chat se encadenan (ver orden arriba).
            var counts = new List<(string Jid, int Total)>();
            foreach (var j in jids)
            {
                var probe = await _client.FetchMessagesPageAsync(baseUrl, apiKey, inst, j, 1, 1, cancellationToken);
                if (!probe.Ok) { return Fail(line!.InstanceName, probe.Error ?? "Error leyendo Evolution."); }
                counts.Add((j, probe.Total ?? probe.Messages.Count));
            }
            counts = counts.Where(c => c.Total > 0).ToList();
            total = counts.Sum(c => c.Total);
            totalPages = counts.Sum(c => (c.Total + size - 1) / size);
            var remaining = p;
            (string Jid, int Page)? target = null;
            foreach (var c in counts)
            {
                var cp = (c.Total + size - 1) / size;
                if (remaining <= cp) { target = (c.Jid, remaining); break; }
                remaining -= cp;
            }
            res = target is { } t
                ? await _client.FetchMessagesPageAsync(baseUrl, apiKey, inst, t.Jid, t.Page, size, cancellationToken)
                : new EvolutionMessagesResult(true, Array.Empty<EvolutionMessageInfo>(), null);
        }
        if (!res.Ok) { return Fail(line!.InstanceName, res.Error ?? "Error leyendo Evolution."); }
        var items = res.Messages
            .OrderBy(m => m.SentAt ?? DateTimeOffset.MinValue)
            .Select(m => new LineMessageDto(m.Id, m.SentAt, m.FromMe ? "out" : "in", m.Type, m.Text, m.RemoteJid ?? jid))
            .ToList();
        // Si Evolution informa paginas, se usa; si no, se asume que hay mas cuando la pagina vino llena.
        var hasMore = totalPages is int pages ? p < pages : res.Messages.Count >= size;
        return new LineMessagesPage(true, line!.Id, line.InstanceName, jid, p, size, total, totalPages, hasMore, items, null, jids);
    }

    // Mapa numero -> chats "@lid" de una instancia, armado con lastMessage.key.remoteJidAlt de findChats.
    // Cache corto por instancia para no pedir la lista de chats en cada lectura.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTimeOffset At, Dictionary<string, List<string>> Map)> LidMapCache = new();

    private async Task<Dictionary<string, List<string>>> GetLidMapAsync(WhatsAppLine line, string baseUrl, string apiKey, CancellationToken cancellationToken)
    {
        var inst = EvoInstance(line);
        var now = DateTimeOffset.UtcNow;
        if (LidMapCache.TryGetValue(inst, out var cached) && now - cached.At < TimeSpan.FromMinutes(10)) { return cached.Map; }
        var res = await _client.FetchChatsAsync(baseUrl, apiKey, inst, cancellationToken);
        if (!res.Ok) { return cached.Map ?? new Dictionary<string, List<string>>(); }
        var map = res.Chats
            .Where(c => c.RemoteJid.EndsWith("@lid", StringComparison.OrdinalIgnoreCase)
                     && c.AltJid is not null && c.AltJid.EndsWith("@s.whatsapp.net", StringComparison.OrdinalIgnoreCase))
            .GroupBy(c => JidDigits(c.AltJid!))
            .ToDictionary(g => g.Key, g => g.Select(c => c.RemoteJid).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        LidMapCache[inst] = (now, map);
        return map;
    }

    private static string JidDigits(string jid) => new(jid.Split('@')[0].Split(':')[0].Where(char.IsDigit).ToArray());

    private static bool IsDirectChatJid(string? jid) =>
        !string.IsNullOrWhiteSpace(jid)
        && (jid.EndsWith("@s.whatsapp.net", StringComparison.OrdinalIgnoreCase) || jid.EndsWith("@lid", StringComparison.OrdinalIgnoreCase));

    private async Task<(WhatsAppLine? Line, (string BaseUrl, string ApiKey)? Server, string? Error)> ResolveReadableLineAsync(Guid lineId, CancellationToken cancellationToken)
    {
        var line = await _db.WhatsAppLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null) { return (null, null, "La linea no existe."); }
        if (line.Provider != WhatsAppProvider.Evolution) { return (line, null, "Solo se leen chats de lineas Evolution (telefono conectado por QR)."); }
        if (!line.AllowMessageRead) { return (line, null, "La lectura de mensajes esta desactivada para esta linea. Activala en Lineas WhatsApp."); }
        if (line.Status != WhatsAppLineStatus.Connected) { return (line, null, "La linea no esta conectada."); }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null) { return (line, null, "No hay servidor Evolution configurado."); }
        return (line, (server.Value.Item1, server.Value.Item2), null);
    }

    public async Task<LineContactsResult> FetchContactsAsync(Guid lineId, CancellationToken cancellationToken = default)
    {
        var line = await _db.WhatsAppLines.FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null) { return new LineContactsResult(false, Array.Empty<LineContactDto>(), "La linea no existe."); }
        if (line.Provider != WhatsAppProvider.Evolution)
        {
            return new LineContactsResult(false, Array.Empty<LineContactDto>(), "Solo se importan contactos de lineas Evolution (telefono conectado por QR).");
        }
        if (!line.AllowContactImport)
        {
            return new LineContactsResult(false, Array.Empty<LineContactDto>(), "La importacion de contactos esta desactivada para esta linea. Activala en Lineas WhatsApp.");
        }
        if (line.Status != WhatsAppLineStatus.Connected)
        {
            return new LineContactsResult(false, Array.Empty<LineContactDto>(), "La linea no esta conectada. Conecta el telefono (QR) primero.");
        }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null) { return new LineContactsResult(false, Array.Empty<LineContactDto>(), "No hay servidor Evolution configurado."); }
        var (baseUrl, apiKey) = server.Value;
        var res = await _client.FetchContactsAsync(baseUrl, apiKey, EvoInstance(line), cancellationToken);
        if (!res.Ok) { return new LineContactsResult(false, Array.Empty<LineContactDto>(), res.Error); }

        var ownDigits = new string((line.PhoneNumber ?? "").Where(char.IsDigit).ToArray());
        var byPhone = new Dictionary<string, LineContactDto>();
        foreach (var c in res.Contacts)
        {
            // Solo contactos individuales: se descartan grupos (@g.us), listas de difusion,
            // estados y los identificadores anonimos @lid (no traen numero real).
            if (!c.Jid.EndsWith("@s.whatsapp.net", StringComparison.OrdinalIgnoreCase)) { continue; }
            var digits = new string(c.Jid.Split('@')[0].Split(':')[0].Where(char.IsDigit).ToArray());
            if (digits.Length < 8 || digits.Length > 15) { continue; }
            if (ownDigits.Length > 0 && digits == ownDigits) { continue; }
            var name = string.IsNullOrWhiteSpace(c.PushName) ? null : c.PushName.Trim();
            if (name is not null && new string(name.Where(char.IsDigit).ToArray()) == digits) { name = null; }
            if (byPhone.TryGetValue(digits, out var existing))
            {
                if (existing.Name is null && name is not null) { byPhone[digits] = existing with { Name = name }; }
                continue;
            }
            byPhone[digits] = new LineContactDto(digits, name, c.ProfilePicUrl);
        }
        var list = byPhone.Values
            .OrderBy(x => x.Name is null)
            .ThenBy(x => x.Name ?? x.Phone, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return new LineContactsResult(true, list, null);
    }

    public async Task<LineStatusSession> PrepareStatusAsync(Guid lineId, CancellationToken cancellationToken = default)
    {
        var (line, server, error) = await ResolveStatusLineAsync(lineId, cancellationToken);
        if (error is not null) { return new LineStatusSession(false, error); }
        var (baseUrl, apiKey) = server!.Value;
        var inst = EvoInstance(line!);

        // Webhook con MESSAGES_UPDATE para contar vistas. Si falla, el estado se publica igual.
        var (webhookBase, webhookToken) = await EffectiveWebhookBaseAsync(cancellationToken);
        if (webhookBase is not null && webhookToken is not null)
        {
            await _client.SetWebhookAsync(baseUrl, apiKey, inst, $"{webhookBase}/{line!.TenantId:D}", webhookToken, cancellationToken);
        }

        // La agenda solo se lee si el dueno de la linea lo permitio; si no, Evolution difunde a sus contactos.
        IReadOnlyList<string>? audience = null;
        if (line!.AllowContactImport)
        {
            var contacts = await _client.FetchContactsAsync(baseUrl, apiKey, inst, cancellationToken);
            if (contacts.Ok && contacts.Contacts.Count > 0)
            {
                var owner = await _client.GetOwnerJidAsync(baseUrl, apiKey, inst, cancellationToken);
                var list = WhatsAppJid.BuildStatusAudience(contacts.Contacts.Select(c => c.Jid), owner);
                if (list.Count > 0) { audience = list; }
            }
        }
        var publicBase = webhookBase is null ? null : webhookBase[..^"/webhooks/evolution".Length];
        return new LineStatusSession(true, null, audience, publicBase);
    }

    public async Task<LineSendResult> SendStatusAsync(Guid lineId, string type, string content, string? caption, string? backgroundColor, IReadOnlyList<string>? audience, CancellationToken cancellationToken = default)
    {
        var (line, server, error) = await ResolveStatusLineAsync(lineId, cancellationToken);
        if (error is not null) { return new LineSendResult(false, error); }
        var res = await _client.SendStatusAsync(server!.Value.BaseUrl, server.Value.ApiKey, EvoInstance(line!), type, content, caption,
            backgroundColor, audience, cancellationToken);
        return new LineSendResult(res.Ok, res.Error, res.MessageId);
    }

    private async Task<(WhatsAppLine? Line, (string BaseUrl, string ApiKey)? Server, string? Error)> ResolveStatusLineAsync(Guid lineId, CancellationToken ct)
    {
        var line = await _db.WhatsAppLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lineId, ct);
        if (line is null) { return (null, null, "La linea de WhatsApp no existe."); }
        if (line.Provider != WhatsAppProvider.Evolution) { return (line, null, "Los estados solo se publican desde lineas Evolution (telefono conectado por QR)."); }
        if (line.Status != WhatsAppLineStatus.Connected) { return (line, null, $"La linea {line.InstanceName} no esta conectada. Conectala en Lineas WhatsApp y reintenta."); }
        var server = await ResolveServerAsync(ct);
        if (server is null) { return (line, null, "No hay servidor Evolution configurado."); }
        return (line, (server.Value.baseUrl, server.Value.apiKey), null);
    }

    public async Task<LineSendResult> SendReactionAsync(Guid lineId, string phone, string externalMessageId, string emoji, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(externalMessageId) || string.IsNullOrWhiteSpace(emoji))
        {
            return new LineSendResult(false, "Falta el id del mensaje o el emoji.", null);
        }
        // IgnoreQueryFilters: lo llama el dispatcher del agente (webhook entrante, sin tenant context).
        var line = await _db.WhatsAppLines.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null) { return new LineSendResult(false, "La linea no existe.", null); }
        if (line.Provider == WhatsAppProvider.Emulator)
        {
            return new LineSendResult(true, null, "emu-" + Guid.NewGuid().ToString("N")[..12]);
        }
        // Rama YCloud (BSP oficial): reacciona por el wamid del mensaje entrante (externalMessageId).
        if (line.Provider == WhatsAppProvider.YCloud)
        {
            if (line.Status != WhatsAppLineStatus.Connected) { return new LineSendResult(false, "La linea no esta conectada.", null); }
            var ycKey = YCloudApiKey(line);
            if (ycKey is null || string.IsNullOrWhiteSpace(line.YCloudPhoneNumberId))
            {
                return new LineSendResult(false, "Faltan la API key o el emisor de la linea YCloud.", null);
            }
            var ycDigits = new string(phone.Where(char.IsDigit).ToArray());
            var yr = await _ycloud.SendReactionAsync(ycKey, line.YCloudPhoneNumberId!, ycDigits, externalMessageId, emoji, cancellationToken);
            return new LineSendResult(yr.IsSuccess, yr.Error, yr.MessageId);
        }
        if (line.Provider != WhatsAppProvider.Evolution)
        {
            return new LineSendResult(false, "Las reacciones por id solo aplican a lineas Evolution o YCloud en este corte.", null);
        }
        if (line.Status != WhatsAppLineStatus.Connected) { return new LineSendResult(false, "La linea no esta conectada.", null); }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null) { return new LineSendResult(false, "No hay servidor Evolution configurado.", null); }
        var (baseUrl, apiKey) = server.Value;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        var remoteJid = $"{digits}@s.whatsapp.net";
        var result = await _client.SendReactionAsync(baseUrl, apiKey, EvoInstance(line), remoteJid, externalMessageId, emoji, cancellationToken);
        return new LineSendResult(result.Ok, result.Error, null);
    }

    public async Task<LineSendResult> SendTemplateAsync(
        Guid lineId, string phone, string templateName, string language,
        IReadOnlyList<string> bodyParams, Guid actorUserId,
        string? headerMediaType = null, string? headerMediaUrl = null, string? headerMediaFileName = null,
        IReadOnlyList<WhatsAppUrlButtonParam>? urlButtons = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(templateName))
        {
            return new LineSendResult(false, "Indica el numero y la plantilla.");
        }
        var line = await _db.WhatsAppLines.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.Id == lineId, cancellationToken);
        if (line is null) { return new LineSendResult(false, "La linea no existe."); }
        if (line.Status != WhatsAppLineStatus.Connected && line.Provider != WhatsAppProvider.Emulator)
        {
            return new LineSendResult(false, "La linea no esta conectada.");
        }
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        var lang = string.IsNullOrWhiteSpace(language) ? "es" : language.Trim();

        if (line.Provider == WhatsAppProvider.Emulator)
        {
            return new LineSendResult(true, null, "emu-" + Guid.NewGuid().ToString("N")[..12]);
        }
        if (line.Provider == WhatsAppProvider.YCloud)
        {
            var key = YCloudApiKey(line);
            if (key is null || string.IsNullOrWhiteSpace(line.YCloudPhoneNumberId))
            {
                return new LineSendResult(false, "Faltan la API key o el emisor de la linea YCloud.");
            }
            var yr = await _ycloud.SendTemplateAsync(
                key, line.YCloudPhoneNumberId!, digits,
                templateName.Trim(), lang,
                bodyParams ?? Array.Empty<string>(),
                headerMediaType, headerMediaUrl, headerMediaFileName,
                urlButtons, cancellationToken);
            _audit.Write(actorUserId, "whatsapp-line.send-template", nameof(WhatsAppLine), line.Id,
                previousValue: null, newValue: new { to = digits, template = templateName, ok = yr.IsSuccess }, tenantId: line.TenantId);
            return new LineSendResult(yr.IsSuccess, yr.Error, yr.MessageId);
        }
        // Evolution/Cloud: enviar plantillas HSM aun no esta portado en este corte. Dejamos un error
        // claro para que el caller sepa que debe usar una linea YCloud.
        return new LineSendResult(false, "El envio de plantillas HSM solo esta soportado en lineas YCloud en este corte.");
    }

    public Task<InboundMediaResult> FetchInboundMediaAsync(Guid lineId, string externalMessageId, CancellationToken cancellationToken = default)
    {
        // STUB Fase 2: cuando se porte el endpoint /chat/getBase64FromMediaMessage, este metodo
        // descargara el media. Por ahora los mensajes con adjunto quedan persistidos con MediaUrl=null.
        _ = lineId; _ = externalMessageId; _ = cancellationToken;
        return Task.FromResult(new InboundMediaResult(false, null, null, null, "FetchInboundMediaAsync no implementado aun."));
    }

    public async Task<int> ApplyWebhookToConnectedLinesAsync(Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var (baseWebhookUrl, webhookToken) = await EffectiveWebhookBaseAsync(cancellationToken);
        if (baseWebhookUrl is null || webhookToken is null) { return 0; }
        var server = await ResolveServerAsync(cancellationToken);
        if (server is null) { return 0; }
        var (baseUrl, apiKey) = server.Value;

        var lines = await _db.WhatsAppLines.IgnoreQueryFilters()
            .Where(l => l.Status == WhatsAppLineStatus.Connected).ToListAsync(cancellationToken);
        var applied = 0;
        foreach (var line in lines)
        {
            // El tenantId va en la URL para que ASP.NET Core 10 aplique `.DisableAntiforgery()`
            // (rutas sin parametros no lo hacen bien en el receptor de Blazor Server).
            var webhookUrl = $"{baseWebhookUrl}/{line.TenantId:D}";
            var res = await _client.SetWebhookAsync(baseUrl, apiKey, EvoInstance(line), webhookUrl, webhookToken, cancellationToken);
            if (res.Ok) { applied++; }
        }
        return applied;
    }

    // URL base + token efectivos del webhook segun el modo configurado (dev usa la URL activa del
    // tunel). El tenantId se concatena por linea en ApplyWebhookToConnectedLinesAsync.
    private async Task<(string? Url, string? Token)> EffectiveWebhookBaseAsync(CancellationToken ct)
    {
        var master = await _db.EvolutionMasterConfigs.AsNoTracking().FirstOrDefaultAsync(ct);
        if (master is null || string.IsNullOrWhiteSpace(master.WebhookToken)) { return (null, null); }
        var baseUrl = string.Equals(master.WebhookMode, "Production", StringComparison.OrdinalIgnoreCase)
            ? master.WebhookPublicUrl
            : master.WebhookActiveUrl;
        if (string.IsNullOrWhiteSpace(baseUrl)) { return (null, null); }
        return ($"{baseUrl!.TrimEnd('/')}/webhooks/evolution", master.WebhookToken);
    }

    // Servidor efectivo (URL + API key descifrada) segun la eleccion del tenant.
    private async Task<(string baseUrl, string apiKey)?> ResolveServerAsync(CancellationToken ct)
    {
        var cfg = await _db.TenantEvolutionConfigs.AsNoTracking().FirstOrDefaultAsync(ct);
        if (cfg is not null && !cfg.UseMasterServer)
        {
            if (string.IsNullOrWhiteSpace(cfg.BaseUrl) || string.IsNullOrWhiteSpace(cfg.ApiTokenEncrypted)) { return null; }
            return (cfg.BaseUrl!, _secretProtector.Unprotect(cfg.ApiTokenEncrypted!));
        }
        var master = await _db.EvolutionMasterConfigs.AsNoTracking().FirstOrDefaultAsync(ct);
        if (master is null || string.IsNullOrWhiteSpace(master.BaseUrl) || string.IsNullOrWhiteSpace(master.ApiKeyEncrypted)) { return null; }
        return (master.BaseUrl!, _secretProtector.Unprotect(master.ApiKeyEncrypted!));
    }

    // Nombre de instancia unico en el servidor compartido: cubot_<tenant>_<linea>.
    private static string EvoInstance(WhatsAppLine line) => $"cubot_{line.TenantId:N}_{line.Id:N}";

    private static string? NormalizeBaseUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) { return null; }
        var url = raw.Trim().TrimEnd('/');
        if (url.EndsWith("/manager", StringComparison.OrdinalIgnoreCase)) { url = url[..^"/manager".Length]; }
        return url.TrimEnd('/');
    }

    private string Mask(string encrypted)
    {
        string value;
        try { value = _secretProtector.Unprotect(encrypted); }
        catch { return "(re-ingresar)"; }
        return value.Length <= 4 ? "****" : $"{new string('*', Math.Min(value.Length - 4, 8))}{value[^4..]}";
    }

    private static WhatsAppLineDto Map(WhatsAppLine l) =>
        new(l.Id, l.InstanceName, l.PhoneNumber, l.Status, l.AssignedToTenantUserId, l.LastConnectedAt, l.LastStatusAt,
            l.Provider, l.CloudPhoneNumberId, l.CloudBusinessAccountId,
            !string.IsNullOrEmpty(l.CloudAccessTokenEncrypted),
            !string.IsNullOrEmpty(l.CloudWebhookVerifyTokenEncrypted),
            l.YCloudPhoneNumberId, l.YCloudWabaId, !string.IsNullOrEmpty(l.YCloudApiKeyEncrypted),
            AllowContactImport: l.AllowContactImport, AllowMessageRead: l.AllowMessageRead);
}
