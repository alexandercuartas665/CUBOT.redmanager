using CubotRedManager.Domain.Common;

namespace CubotRedManager.Domain.Entities;

// ===========================================================================
// Estudio de contenido (ADR 0005, portado de ECOREX ADR-0217/0219/0227/0229).
// Biblioteca de medios, piezas en Kanban (Idea -> En desarrollo -> Listo -> Programado -> Publicado),
// campanas, calendario y cola de publicacion por canal. Todo pertenece a un Cliente (marca).
// ===========================================================================

public enum MarketingAssetKind
{
    Imagen = 1,
    Video = 2
}

/// <summary>Estado de una pieza. Programado y Publicado los pone el sistema segun su cola.</summary>
public enum MarketingPostStatus
{
    Idea = 1,
    EnDesarrollo = 2,
    Listo = 3,
    Programado = 4,
    Publicado = 5,
    Archivado = 6
}

public enum MarketingChannel
{
    /// <summary>Estado (historia) de WhatsApp desde una linea Evolution.</summary>
    WhatsAppEstado = 1,
    Facebook = 2,
    Instagram = 3,
    LinkedIn = 4,
    TikTok = 5
}

public enum MarketingPublicationStatus
{
    Programada = 1,
    Publicando = 2,
    Publicada = 3,
    Fallida = 4,
    Cancelada = 5,
    /// <summary>Retenida para revision humana (promesas de salud). La cola no la toma hasta aprobarla.</summary>
    RequiereRevision = 6
}

/// <summary>Formato en Facebook/Instagram. WhatsApp siempre es estado; TikTok no lo usa.</summary>
public enum MarketingPublicationFormat
{
    Feed = 1,
    Historia = 2,
    Reel = 3
}

/// <summary>Campana: agrupa piezas de un Cliente con un objetivo y un rango de fechas.</summary>
public sealed class MarketingCampaign : TenantEntity, ISoftDeletable
{
    public Guid ClientId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Objetivo { get; set; }
    /// <summary>Color hex para calendario y etiquetas (ej. "#A03DC9").</summary>
    public string? Color { get; set; }
    public DateOnly? FechaInicio { get; set; }
    public DateOnly? FechaFin { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>
/// Binario de un medio. Tabla aparte de <see cref="MarketingAsset"/> para que listar la biblioteca no cargue
/// binarios. <see cref="PublicToken"/> (aleatorio, no derivable del Id) forma la URL publica /mk/ que
/// descargan Evolution, Meta y TikTok al publicar.
/// </summary>
public sealed class MarketingMediaFile : TenantEntity
{
    public Guid PublicToken { get; set; } = Guid.NewGuid();
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public byte[] Content { get; set; } = Array.Empty<byte>();
}

/// <summary>Medio de la biblioteca (imagen o video) de un Cliente. El binario se conserva al borrar.</summary>
public sealed class MarketingAsset : TenantEntity, ISoftDeletable
{
    public Guid ClientId { get; set; }
    public Guid FileId { get; set; }
    public MarketingAssetKind Kind { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string? MimeType { get; set; }
    public long SizeBytes { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string? Descripcion { get; set; }
    /// <summary>Etiquetas separadas por coma.</summary>
    public string? Etiquetas { get; set; }
    public Guid? CampaignId { get; set; }
    public string? CreatedByName { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Pieza de contenido: texto base, hashtags, enlace y medios en orden.</summary>
public sealed class MarketingPost : TenantEntity, ISoftDeletable, IVersioned
{
    public Guid ClientId { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public string? Texto { get; set; }
    public string? Hashtags { get; set; }
    public string? Enlace { get; set; }
    public MarketingPostStatus Status { get; set; } = MarketingPostStatus.Idea;
    public Guid? CampaignId { get; set; }
    public Guid? ResponsableUserId { get; set; }
    public string? ResponsableNombre { get; set; }
    /// <summary>Dia objetivo de salida (zona del Cliente), informativo para el calendario.</summary>
    public DateOnly? FechaObjetivo { get; set; }
    public int Orden { get; set; }
    /// <summary>Color de fondo para un estado de WhatsApp de solo texto.</summary>
    public string? ColorFondo { get; set; }
    public DateTimeOffset? PublicadoAt { get; set; }
    public string? CreatedByName { get; set; }
    public long Version { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Medio de una pieza, en orden (carrusel / varias historias).</summary>
public sealed class MarketingPostAsset : TenantEntity
{
    public Guid PostId { get; set; }
    public Guid AssetId { get; set; }
    public int Orden { get; set; }
}

/// <summary>
/// Publicacion programada de una pieza en un canal (UTC). WhatsApp usa <see cref="WhatsAppLineId"/>; Facebook,
/// Instagram y TikTok usan la cuenta conectada del Cliente (<see cref="SocialAccountId"/>, Cuentas sociales).
/// <see cref="PartesPublicadas"/> permite reanudar sin repetir medios ya publicados.
/// </summary>
public sealed class MarketingPublication : TenantEntity, IVersioned
{
    public Guid PostId { get; set; }
    public MarketingChannel Channel { get; set; }
    public Guid? WhatsAppLineId { get; set; }
    public Guid? SocialAccountId { get; set; }
    /// <summary>Opciones propias del canal en JSON (TikTok: privacidad, comentarios, modo...).</summary>
    public string? OpcionesCanal { get; set; }
    public MarketingPublicationFormat? Formato { get; set; }
    public string? Permalink { get; set; }
    public DateTimeOffset ScheduledAtUtc { get; set; }
    public MarketingPublicationStatus Status { get; set; } = MarketingPublicationStatus.Programada;
    /// <summary>Texto propio para este canal; null = texto base de la pieza.</summary>
    public string? TextoCanal { get; set; }
    public int Intentos { get; set; }
    public DateTimeOffset? UltimoIntentoAtUtc { get; set; }
    public DateTimeOffset? PublicadaAtUtc { get; set; }
    public int PartesPublicadas { get; set; }
    /// <summary>Ids externos devueltos por el canal, separados por coma.</summary>
    public string? ExternalIds { get; set; }
    public string? Error { get; set; }
    public string? CreatedByName { get; set; }
    public long Version { get; set; }
}

/// <summary>Una persona que vio un estado de WhatsApp. Una fila por (publicacion, persona). Append-only.</summary>
public sealed class MarketingPublicationView : TenantEntity
{
    public Guid PublicationId { get; set; }
    public string ExternalMessageId { get; set; } = string.Empty;
    public string ViewerJid { get; set; } = string.Empty;
    /// <summary>Solo digitos cuando el jid trae numero; null para @lid.</summary>
    public string? ViewerPhone { get; set; }
    public DateTimeOffset VistoAtUtc { get; set; }
}

/// <summary>Cifras de una publicacion en Facebook/Instagram (una fila por publicacion).</summary>
public sealed class MarketingPublicationStats : TenantEntity
{
    public Guid PublicationId { get; set; }
    public long? Vistas { get; set; }
    public long? Alcance { get; set; }
    public long? MeGusta { get; set; }
    public long? Comentarios { get; set; }
    public long? Compartidos { get; set; }
    public long? Guardados { get; set; }
    public DateTimeOffset? ActualizadoAtUtc { get; set; }
    public DateTimeOffset IntentoAtUtc { get; set; }
    public string? Error { get; set; }
}

/// <summary>Bitacora append-only de una pieza.</summary>
public sealed class MarketingPostEvent : TenantEntity
{
    public Guid PostId { get; set; }
    public string Tipo { get; set; } = string.Empty;
    public string? Detalle { get; set; }
    public string? ActorNombre { get; set; }
}
