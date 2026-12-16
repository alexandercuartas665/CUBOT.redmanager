using CubotRedManager.Domain.Entities;

namespace CubotRedManager.Application.Marketing;

// ===========================================================================
// Estudio de contenido (ADR 0005): contratos de la capa de aplicacion. Todo opera sobre un Cliente
// (marca); el Operator solo accede a los Clientes que tiene asignados.
// ===========================================================================

/// <summary>Resultado de una operacion: ok + error legible para el usuario + id afectado.</summary>
public sealed record MarketingResult(bool Ok, string? Error, Guid? Id = null)
{
    public static MarketingResult Bien(Guid? id = null) => new(true, null, id);
    public static MarketingResult Mal(string error) => new(false, error);
}

/// <summary>Cliente (marca) al que el usuario actual tiene acceso en el Estudio.</summary>
public sealed record MarketingClientOptionDto(Guid Id, string Nombre, string? Color);

public sealed record MarketingCampaignDto(
    Guid Id, Guid ClientId, string Nombre, string? Objetivo, string? Color, DateOnly? FechaInicio, DateOnly? FechaFin, int Piezas);

public sealed record MarketingAssetDto(
    Guid Id, Guid FileId, MarketingAssetKind Kind, string FileName, string? MimeType, long SizeBytes,
    int? Width, int? Height, string? Descripcion, string? Etiquetas, Guid? CampaignId, DateTimeOffset CreatedAt,
    string? CreatedByName, int UsosEnPiezas)
{
    /// <summary>URL con sesion para ver el medio dentro de la app.</summary>
    public string Url => MarketingMedia.PrivateUrl(FileId);
}

/// <summary>Tarjeta de una pieza en el tablero.</summary>
public sealed record MarketingPostCardDto(
    Guid Id, string Titulo, string? Texto, MarketingPostStatus Status, Guid? CampaignId, string? CampaignNombre,
    string? CampaignColor, string? ResponsableNombre, DateOnly? FechaObjetivo, int Orden, Guid? PortadaFileId,
    MarketingAssetKind? PortadaKind, int Medios, DateTimeOffset? ProximaPublicacionUtc, int PublicacionesFallidas,
    IReadOnlyList<MarketingChannel> Canales, long Version);

public sealed record MarketingPublicationDto(
    Guid Id, Guid PostId, string PostTitulo, MarketingChannel Channel, Guid? WhatsAppLineId, string? CuentaNombre,
    DateTimeOffset ScheduledAtUtc, MarketingPublicationStatus Status, int Intentos, DateTimeOffset? PublicadaAtUtc,
    string? Error, int PartesPublicadas, string? TextoCanal, Guid? CampaignId, string? CampaignColor, int Vistas = 0,
    Guid? SocialAccountId = null, MarketingPublicationFormat? Formato = null, string? Permalink = null,
    MarketingCifrasDto? Cifras = null);

/// <summary>Cifras de una publicacion en Facebook/Instagram. Null = aun no llegan.</summary>
public sealed record MarketingCifrasDto(long? Vistas, long? Alcance, long? MeGusta, long? Comentarios, long? Compartidos,
    long? Guardados, DateTimeOffset? ActualizadoAtUtc, string? Error);

public sealed record MarketingEventDto(DateTimeOffset At, string Tipo, string? Detalle, string? Actor);

public sealed record MarketingPostDetailDto(
    Guid Id, Guid ClientId, string Titulo, string? Texto, string? Hashtags, string? Enlace, MarketingPostStatus Status,
    Guid? CampaignId, Guid? ResponsableUserId, string? ResponsableNombre, DateOnly? FechaObjetivo, string? ColorFondo,
    DateTimeOffset? PublicadoAt, string? CreatedByName, DateTimeOffset CreatedAt, long Version,
    IReadOnlyList<MarketingAssetDto> Medios, IReadOnlyList<MarketingPublicationDto> Publicaciones,
    IReadOnlyList<MarketingEventDto> Bitacora);

public sealed record MarketingUserOptionDto(Guid Id, string Nombre);

/// <summary>Linea de WhatsApp (Evolution) que puede publicar estados.</summary>
public sealed record MarketingLineOptionDto(Guid Id, string Nombre, string? Numero, bool Conectada);

/// <summary>Persona que vio un estado. Telefono y nombre son null cuando WhatsApp solo da un id privado (@lid).</summary>
public sealed record MarketingViewerDto(string? Telefono, string? Nombre, DateTimeOffset VistoAtUtc);

/// <summary>Programar una pieza en un canal. <see cref="FechaHoraLocal"/> va en la zona del Cliente; null = ya.</summary>
public sealed record ProgramarPublicacionRequest(
    Guid PostId, MarketingChannel Channel, Guid? WhatsAppLineId, DateTime? FechaHoraLocal, string? TextoCanal = null);

public sealed record GuardarCampanaRequest(
    Guid? Id, Guid ClientId, string Nombre, string? Objetivo, string? Color, DateOnly? FechaInicio, DateOnly? FechaFin);

/// <summary>
/// Crear o editar una pieza. <see cref="Version"/> es obligatorio al editar (concurrencia optimista). Los medios
/// se reemplazan por la lista dada, en ese orden.
/// </summary>
public sealed record GuardarPiezaRequest(
    Guid? Id, Guid ClientId, long? Version, string Titulo, string? Texto, string? Hashtags, string? Enlace, Guid? CampaignId,
    Guid? ResponsableUserId, DateOnly? FechaObjetivo, string? ColorFondo, IReadOnlyList<Guid> AssetIds,
    MarketingPostStatus? StatusInicial = null);

public interface IMarketingService
{
    // ---- Clientes ----
    /// <summary>Clientes activos a los que el usuario actual tiene acceso (Operator: solo los asignados).</summary>
    Task<IReadOnlyList<MarketingClientOptionDto>> ClientesAsync(CancellationToken ct = default);

    // ---- Campanas ----
    Task<IReadOnlyList<MarketingCampaignDto>> ListarCampanasAsync(Guid clientId, CancellationToken ct = default);
    Task<MarketingResult> GuardarCampanaAsync(GuardarCampanaRequest req, CancellationToken ct = default);
    Task<MarketingResult> EliminarCampanaAsync(Guid id, CancellationToken ct = default);

    // ---- Biblioteca ----
    Task<IReadOnlyList<MarketingAssetDto>> ListarMediosAsync(Guid clientId, string? buscar = null, MarketingAssetKind? kind = null,
        Guid? campaignId = null, CancellationToken ct = default);
    Task<MarketingResult> SubirMedioAsync(Guid clientId, Stream content, string fileName, Guid? campaignId, CancellationToken ct = default);
    Task<MarketingResult> ActualizarMedioAsync(Guid id, string? descripcion, string? etiquetas, Guid? campaignId, CancellationToken ct = default);
    Task<MarketingResult> EliminarMedioAsync(Guid id, CancellationToken ct = default);

    // ---- Piezas ----
    Task<IReadOnlyList<MarketingPostCardDto>> TableroAsync(Guid clientId, Guid? campaignId = null, string? buscar = null,
        bool incluirArchivadas = false, CancellationToken ct = default);
    Task<MarketingPostDetailDto?> DetalleAsync(Guid id, CancellationToken ct = default);
    Task<MarketingResult> GuardarPiezaAsync(GuardarPiezaRequest req, CancellationToken ct = default);
    Task<MarketingResult> MoverAsync(Guid id, MarketingPostStatus destino, long version, CancellationToken ct = default);
    Task<MarketingResult> MarcarPublicadaAsync(Guid id, string? nota, CancellationToken ct = default);
    Task<MarketingResult> EliminarPiezaAsync(Guid id, CancellationToken ct = default);

    // ---- Publicaciones ----
    Task<IReadOnlyList<MarketingPublicationDto>> ListarPublicacionesAsync(Guid clientId, CancellationToken ct = default);
    Task<MarketingResult> ProgramarAsync(ProgramarPublicacionRequest req, CancellationToken ct = default);
    Task<MarketingResult> CancelarPublicacionAsync(Guid publicationId, CancellationToken ct = default);
    /// <summary>Vuelve a la cola una publicacion fallida; continua desde la parte que falto.</summary>
    Task<MarketingResult> ReintentarPublicacionAsync(Guid publicationId, CancellationToken ct = default);
    /// <summary>Quienes vieron un estado, los mas recientes primero.</summary>
    Task<IReadOnlyList<MarketingViewerDto>> ListarVistasAsync(Guid publicationId, CancellationToken ct = default);
    Task<IReadOnlyList<MarketingLineOptionDto>> LineasEstadoAsync(CancellationToken ct = default);

    // ---- Opciones ----
    Task<IReadOnlyList<MarketingUserOptionDto>> UsuariosAsync(CancellationToken ct = default);
    /// <summary>Zona horaria del Cliente (o de la agencia, o America/Bogota).</summary>
    Task<TimeZoneInfo> ZonaAsync(Guid clientId, CancellationToken ct = default);
}

/// <summary>Un medio de la pieza tal como lo necesita un canal para publicarlo.</summary>
public sealed record MarketingPublishItem(MarketingAssetKind Kind, Guid FileId, string FileName, string? MimeType, long SizeBytes,
    Guid PublicToken = default);

/// <summary>
/// Lo que un canal necesita para publicar. <see cref="AlPublicarParte"/>(partes publicadas en total, id externo) se
/// llama apenas sale cada parte, para que un reintento no la repita.
/// </summary>
public sealed record MarketingPublishRequest(
    MarketingChannel Channel, Guid? WhatsAppLineId, string Texto, string? ColorFondo, IReadOnlyList<MarketingPublishItem> Medios,
    int PartesYaPublicadas, Func<int, string?, Task> AlPublicarParte);

public sealed record MarketingPublishResult(bool Ok, int PartesPublicadas, string? Error);

/// <summary>Publicador de UN canal. Facebook, Instagram y TikTok se agregan como nuevas implementaciones.</summary>
public interface IMarketingChannelPublisher
{
    MarketingChannel Channel { get; }
    Task<MarketingPublishResult> PublishAsync(MarketingPublishRequest request, CancellationToken ct = default);
}

/// <summary>Cola de publicacion: la procesa el worker cada minuto.</summary>
public interface IMarketingPublishService
{
    /// <summary>Barrido de plataforma (sin tenant): tenants con publicaciones vencidas o colgadas. Solo ids.</summary>
    Task<IReadOnlyList<Guid>> FindTenantsWithDueAsync(CancellationToken ct = default);

    /// <summary>Publica lo vencido del tenant activo. Devuelve cuantas publicaciones proceso.</summary>
    Task<int> PublishDueForTenantAsync(CancellationToken ct = default);
}

/// <summary>Rutas de los medios: privada (con sesion) y publica (para que los canales descarguen).</summary>
public static class MarketingMedia
{
    /// <summary>URL con sesion para ver un medio en la app.</summary>
    public static string PrivateUrl(Guid fileId) => $"/estudio/medio/{fileId:N}";

    /// <summary>Ruta PUBLICA (anonima, no adivinable) que descargan los canales. La extension importa: Meta
    /// e Instagram deciden el tipo por ella.</summary>
    public static string PublicPath(Guid publicToken, string fileName)
        => $"/mk/{publicToken:N}{Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant()}";
}
