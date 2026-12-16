namespace CubotRedManager.Application.Tenancy;

/// <summary>
/// Conecta las lineas WhatsApp del tenant activo con el servidor Evolution (maestro de la
/// plataforma o propio de la agencia): crea instancias, entrega el QR, refresca el estado y
/// desconecta. Resuelve el servidor efectivo segun la eleccion de la agencia.
/// </summary>
public interface IWhatsAppConnectorService
{
    Task<EvolutionServerSettingDto> GetServerAsync(CancellationToken cancellationToken = default);

    /// <summary>Define si la agencia usa el servidor maestro o uno propio (URL + API key). Null si no hay tenant.</summary>
    Task<EvolutionServerSettingDto?> SetServerAsync(SetEvolutionServerRequest request, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Crea/recupera la instancia de la linea en Evolution y devuelve el QR para escanear.</summary>
    Task<LineConnectResult> ConnectLineAsync(Guid lineId, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Consulta el estado real en Evolution y actualiza el estado de la linea. Null si la linea no existe.</summary>
    Task<WhatsAppLineDto?> RefreshAsync(Guid lineId, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Cierra sesion y elimina la instancia; deja la linea como desconectada.</summary>
    Task<bool> DisconnectAsync(Guid lineId, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Elimina la linea por completo: borra la instancia en Evolution y quita la fila del tenant.</summary>
    Task<bool> DeleteLineAsync(Guid lineId, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>(Re)aplica el webhook configurado a todas las lineas conectadas. Devuelve cuantas se actualizaron.</summary>
    Task<int> ApplyWebhookToConnectedLinesAsync(Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Envia un mensaje de prueba desde la linea a un numero (con codigo de pais).</summary>
    Task<LineSendResult> SendTestAsync(Guid lineId, string phone, string text, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Envia un adjunto (imagen/video/audio/documento) en base64 desde la linea al numero.</summary>
    Task<LineSendResult> SendMediaAsync(Guid lineId, string phone, Domain.Enums.MessageMediaType mediaType, string base64, string? mimeType, string? fileName, string? caption, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Envia una ubicacion desde la linea al numero.</summary>
    Task<LineSendResult> SendLocationAsync(Guid lineId, string phone, double latitude, double longitude, string? name, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Lista los grupos de WhatsApp visibles desde la instancia Evolution asociada a la
    /// linea (para poblar dropdowns de destinatario). Devuelve lista vacia + error si aplica.</summary>
    Task<LineGroupsResult> FetchGroupsAsync(Guid lineId, CancellationToken cancellationToken = default);

    /// <summary>Lista los contactos individuales del telefono conectado a una linea Evolution
    /// (agenda sincronizada + chats), normalizados a digitos y sin duplicados.</summary>
    Task<LineContactsResult> FetchContactsAsync(Guid lineId, CancellationToken cancellationToken = default);

    /// <summary>Historial de mensajes con un numero, leido del telefono conectado a cada linea Evolution
    /// que tenga AllowMessageRead. Combina lineas y ordena cronologicamente (mas antiguo primero).</summary>
    Task<PhoneHistoryResult> FetchPhoneHistoryAsync(string phone, int take, CancellationToken cancellationToken = default);

    /// <summary>Chats individuales guardados por la instancia de una linea Evolution con AllowMessageRead
    /// (incluye chats "@lid" sin numero visible; excluye grupos, estados y canales).</summary>
    Task<LineChatsResult> FetchLineChatsAsync(Guid lineId, CancellationToken cancellationToken = default);

    /// <summary>Una pagina del historial de un chat de la linea. page 1 = los mas recientes; dentro de la
    /// pagina los mensajes van del mas antiguo al mas reciente. pageSize 1-500.</summary>
    Task<LineMessagesPage> FetchLineMessagesPageAsync(Guid lineId, string remoteJid, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Deja lista una linea Evolution conectada para publicar estados: suscribe el webhook a las vistas,
    /// arma la audiencia y resuelve la URL publica de la que Evolution descarga los medios.</summary>
    Task<LineStatusSession> PrepareStatusAsync(Guid lineId, CancellationToken cancellationToken = default);

    /// <summary>Publica UN estado (text | image | video) desde la linea. <paramref name="content"/> es el texto o la
    /// URL https publica del medio. <paramref name="audience"/> null = todos los contactos de la linea.</summary>
    Task<LineSendResult> SendStatusAsync(Guid lineId, string type, string content, string? caption, string? backgroundColor, IReadOnlyList<string>? audience, CancellationToken cancellationToken = default);

    /// <summary>Envia una reaccion (emoji) al mensaje entrante identificado por externalId.</summary>
    Task<LineSendResult> SendReactionAsync(Guid lineId, string phone, string externalMessageId, string emoji, CancellationToken cancellationToken = default);

    /// <summary>Envia una plantilla HSM aprobada por Meta. Solo soportado en lineas YCloud en este
    /// corte. <paramref name="bodyParams"/> son los valores de las variables en orden. Header de
    /// media opcional (image/document/video) via <paramref name="headerMediaType"/> + <paramref name="headerMediaUrl"/>.
    /// Botones URL dinamicos opcionales via <paramref name="urlButtons"/>.</summary>
    Task<LineSendResult> SendTemplateAsync(
        Guid lineId, string phone, string templateName, string language,
        IReadOnlyList<string> bodyParams, Guid actorUserId,
        string? headerMediaType = null, string? headerMediaUrl = null, string? headerMediaFileName = null,
        IReadOnlyList<WhatsAppUrlButtonParam>? urlButtons = null,
        CancellationToken cancellationToken = default);

    /// <summary>Descarga el contenido binario (base64) de un mensaje entrante con adjunto, cuando
    /// Evolution no lo incluyo en el webhook. Devuelve Ok=false si no se pudo obtener.</summary>
    Task<InboundMediaResult> FetchInboundMediaAsync(Guid lineId, string externalMessageId, CancellationToken cancellationToken = default);
}

/// <summary>Configuracion de servidor Evolution de la agencia: maestro de la plataforma o propio.</summary>
public sealed record EvolutionServerSettingDto(
    bool UseMasterServer,
    bool MasterReady,
    string? MasterBaseUrl,
    string? OwnBaseUrl,
    string? OwnTokenMasked,
    bool HasOwnToken);

public sealed record SetEvolutionServerRequest(
    bool UseMasterServer,
    string? OwnBaseUrl = null,
    string? OwnApiToken = null);

/// <summary>Resultado de conectar/refrescar una linea: QR a escanear (base64) o error.</summary>
public sealed record LineConnectResult(bool Ok, string? QrBase64, string? Error);

/// <summary>Resultado de un envio de mensaje de prueba. MessageId es el id real de WhatsApp
/// devuelto por el provider (opcional; permite eliminar "para todos" desde la UI).</summary>
public sealed record LineSendResult(bool Ok, string? Error, string? MessageId = null);

/// <summary>Preparacion de una linea para publicar estados. Audience null = todos los contactos (allContacts).</summary>
public sealed record LineStatusSession(bool Ok, string? Error, IReadOnlyList<string>? Audience = null, string? PublicBaseUrl = null);

/// <summary>Contenido binario descargado de un mensaje entrante con adjunto.</summary>
public sealed record InboundMediaResult(bool Ok, string? Base64, string? MimeType, string? FileName, string? Error);

public sealed record LineGroupDto(string Jid, string Name, int? ParticipantCount);
public sealed record LineGroupsResult(bool Ok, IReadOnlyList<LineGroupDto> Groups, string? Error);

/// <summary>Contacto del telefono: Phone en digitos con indicativo (573001234567).</summary>
public sealed record LineContactDto(string Phone, string? Name, string? ProfilePicUrl);
public sealed record LineContactsResult(bool Ok, IReadOnlyList<LineContactDto> Contacts, string? Error);

/// <summary>Mensaje del historial del telefono. Direction: "in" (del contacto) | "out" (enviado por la linea).</summary>
public sealed record PhoneHistoryMessageDto(string? ExternalId, Guid LineId, string LineName, string Direction, DateTimeOffset? SentAt, string Type, string Text);

/// <summary>LinesRead = lineas consultadas; Error describe fallos parciales (ninguna linea habilitada, etc.).</summary>
public sealed record PhoneHistoryResult(int LinesRead, IReadOnlyList<PhoneHistoryMessageDto> Messages, string? Error);

/// <summary>Kind: "user" (RemoteJid con numero, Phone lleno) | "lid" (identificador de privacidad, Phone null).</summary>
/// Para "lid", Phone se llena con el numero real si Evolution lo informa (key.remoteJidAlt) y AltJid lo trae completo.
public sealed record LineChatDto(string RemoteJid, string Kind, string? Phone, string? Name, DateTimeOffset? LastMessageAt, string? AltJid = null);
public sealed record LineChatsResult(bool Ok, IReadOnlyList<LineChatDto> Chats, string? Error);

/// <summary>Pagina del historial de un chat. Total/Pages = conteo del store de Evolution (null si no lo informa).</summary>
public sealed record LineMessagesPage(bool Ok, Guid LineId, string? LineName, string RemoteJid, int Page, int PageSize,
    int? Total, int? Pages, bool HasMore, IReadOnlyList<LineMessageDto> Items, string? Error,
    IReadOnlyList<string>? RemoteJids = null);

public sealed record LineMessageDto(string? Id, DateTimeOffset? SentAt, string Direction, string Type, string Text, string? RemoteJid);
