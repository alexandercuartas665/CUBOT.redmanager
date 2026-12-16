using CubotRedManager.Domain.Enums;

namespace CubotRedManager.Application.Admin;

public sealed record EvolutionMasterDto(
    string? BaseUrl,
    string? ApiKeyMasked,
    bool HasApiKey,
    EvolutionIntegrationStatus Status,
    DateTimeOffset? LastValidatedAt);

public sealed record SaveEvolutionMasterRequest(string? BaseUrl, string? ApiKey);

public sealed record EvolutionValidationResult(bool Ok, string Message);

/// <summary>Resultado de comprobar la conexion contra un servidor Evolution API.</summary>
public sealed record EvolutionPingResult(bool Reachable, bool Authenticated, int? StatusCode, string? Detail);

/// <summary>Resultado de operaciones sobre una instancia (crear/conectar). QrBase64 es el codigo QR a escanear.</summary>
public sealed record EvolutionInstanceResult(bool Ok, string? QrBase64, string? State, string? PhoneNumber, string? Error);

public sealed record EvolutionSendResult(bool Ok, string? Error);

/// <summary>Resultado de publicar un estado. MessageId = key.id, con el que Evolution reporta las vistas.</summary>
public sealed record EvolutionStatusResult(bool Ok, string? MessageId, string? Error);

public sealed record EvolutionGroupInfo(string Jid, string Name, int? ParticipantCount);

public sealed record EvolutionGroupsResult(bool Ok, IReadOnlyList<EvolutionGroupInfo> Groups, string? Error);

/// <summary>Contacto conocido por la instancia (agenda sincronizada del telefono + chats).
/// Jid suele ser "573001234567@s.whatsapp.net"; PushName puede ser el nombre de la agenda o el
/// nombre de perfil de WhatsApp, segun lo que el telefono haya sincronizado.</summary>
public sealed record EvolutionContactInfo(string Jid, string? PushName, string? ProfilePicUrl);

public sealed record EvolutionContactsResult(bool Ok, IReadOnlyList<EvolutionContactInfo> Contacts, string? Error);

/// <summary>Mensaje del historial de un chat guardado por la instancia. Text es el texto o el caption;
/// para audio/sticker/etc. sin texto se devuelve una etiqueta tipo "[audio]".</summary>
/// RemoteJidAlt: en chats "@lid" WhatsApp manda el JID real con numero ("573...@s.whatsapp.net") en key.remoteJidAlt.
public sealed record EvolutionMessageInfo(string? Id, bool FromMe, DateTimeOffset? SentAt, string Type, string Text, string? RemoteJid = null, string? RemoteJidAlt = null);

/// <summary>Total/Pages vienen del store de Evolution (messages.total / messages.pages) cuando los informa.</summary>
public sealed record EvolutionMessagesResult(bool Ok, IReadOnlyList<EvolutionMessageInfo> Messages, string? Error, int? Total = null, int? Pages = null);

/// <summary>Chat guardado por la instancia. RemoteJid puede ser "...@s.whatsapp.net" (numero) o "...@lid"
/// (identificador de privacidad de WhatsApp, sin numero visible).</summary>
/// AltJid: JID con numero asociado a un chat "@lid" (sale de lastMessage.key.remoteJidAlt); null si no se conoce.
public sealed record EvolutionChatInfo(string RemoteJid, string? Name, DateTimeOffset? LastMessageAt, string? AltJid = null);

public sealed record EvolutionChatsResult(bool Ok, IReadOnlyList<EvolutionChatInfo> Chats, string? Error);

/// <summary>Cliente HTTP del servidor Evolution API. Implementacion en Infrastructure.</summary>
public interface IEvolutionApiClient
{
    Task<EvolutionPingResult> CheckAsync(string baseUrl, string apiKey, CancellationToken cancellationToken = default);
    Task<EvolutionInstanceResult> CreateInstanceAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default);
    Task<EvolutionInstanceResult> ConnectAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default);
    Task<EvolutionInstanceResult> GetStateAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default);
    Task<bool> DeleteInstanceAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default);
    Task<EvolutionSendResult> SendTextAsync(string baseUrl, string apiKey, string instanceName, string phone, string text, CancellationToken cancellationToken = default);
    Task<EvolutionSendResult> SendMediaAsync(string baseUrl, string apiKey, string instanceName, string phone, string mediatype, string base64, string? mimeType, string? fileName, string? caption, CancellationToken cancellationToken = default);
    Task<EvolutionSendResult> SendAudioAsync(string baseUrl, string apiKey, string instanceName, string phone, string base64, CancellationToken cancellationToken = default);
    Task<EvolutionSendResult> SendLocationAsync(string baseUrl, string apiKey, string instanceName, string phone, double latitude, double longitude, string? name, string? address, CancellationToken cancellationToken = default);
    Task<EvolutionSendResult> SendReactionAsync(string baseUrl, string apiKey, string instanceName, string remoteJid, string messageId, string emoji, CancellationToken cancellationToken = default);
    Task<EvolutionSendResult> SetWebhookAsync(string baseUrl, string apiKey, string instanceName, string webhookUrl, string token, CancellationToken cancellationToken = default);

    /// <summary>Publica un estado (POST /message/sendStatus/{instance}). <paramref name="type"/>: text | image | video.
    /// <paramref name="content"/>: el texto, o la URL https publica del medio (Evolution la descarga).
    /// <paramref name="audience"/>: jids destino; null o vacio = todos los contactos de la linea.</summary>
    Task<EvolutionStatusResult> SendStatusAsync(string baseUrl, string apiKey, string instanceName, string type, string content, string? caption, string? backgroundColor, IReadOnlyList<string>? audience, CancellationToken cancellationToken = default);

    /// <summary>Jid del numero propio de la instancia (ownerJid); null si no se pudo leer.</summary>
    Task<string?> GetOwnerJidAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default);

    /// <summary>Lista los grupos de WhatsApp de la instancia (dropdown de destinatarios de resumen).</summary>
    Task<EvolutionGroupsResult> FetchGroupsAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default);

    /// <summary>Lista los contactos de la instancia (POST /chat/findContacts/{instance}).</summary>
    Task<EvolutionContactsResult> FetchContactsAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default);

    /// <summary>Historial de mensajes de un chat (POST /chat/findMessages/{instance}), los mas recientes primero.</summary>
    Task<EvolutionMessagesResult> FetchMessagesAsync(string baseUrl, string apiKey, string instanceName, string remoteJid, int limit, CancellationToken cancellationToken = default);

    /// <summary>Una pagina del historial de un chat (page 1 = los mas recientes). pageSize 1-500.</summary>
    Task<EvolutionMessagesResult> FetchMessagesPageAsync(string baseUrl, string apiKey, string instanceName, string remoteJid, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Lista los chats guardados por la instancia (POST /chat/findChats/{instance}).</summary>
    Task<EvolutionChatsResult> FetchChatsAsync(string baseUrl, string apiKey, string instanceName, CancellationToken cancellationToken = default);
}

public interface IEvolutionMasterConfigService
{
    Task<EvolutionMasterDto?> GetAsync(CancellationToken cancellationToken = default);
    Task<EvolutionMasterDto> SaveAsync(SaveEvolutionMasterRequest request, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Valida contra el servidor real (reachability + API key). Null si no hay config.</summary>
    Task<EvolutionValidationResult?> ValidateAsync(Guid actorUserId, CancellationToken cancellationToken = default);
}
