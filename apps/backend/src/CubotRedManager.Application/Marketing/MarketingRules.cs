using CubotRedManager.Domain.Entities;

namespace CubotRedManager.Application.Marketing;

/// <summary>
/// Reglas PURAS del Estudio de contenido (ADR 0005, portado de ECOREX ADR-0217): transiciones de estado de una pieza, estado derivado de su
/// cola de publicaciones, composicion del texto y que medios admite cada canal. Sin BD: se prueban solas.
/// </summary>
public static class MarketingRules
{

    public const long MaxImagenBytes = 20L * 1024 * 1024;
    public const long MaxVideoBytes = 100L * 1024 * 1024;

    /// <summary>Tope practico de un video en estados de WhatsApp (por encima suele fallar o recortarse).</summary>
    public const long MaxVideoEstadoBytes = 64L * 1024 * 1024;

    /// <summary>Facebook /photos acepta hasta 4 MB por foto (ADR-0227).</summary>
    public const long MaxFotoFacebookBytes = 4L * 1024 * 1024;

    /// <summary>Instagram acepta imagenes JPEG de hasta 8 MB.</summary>
    public const long MaxImagenInstagramBytes = 8L * 1024 * 1024;

    public const int MaxFotosFacebook = 10;
    public const int MaxCarruselInstagram = 20;
    public const int MaxHistoriasPorPieza = 10;
    public const int MaxTextoInstagram = 2200;
    public const int MaxHashtagsInstagram = 30;

    /// <summary>TikTok (ADR-0229): fotos JPEG/WebP de hasta 20 MB, 1 a 35 por publicacion; video hasta 4 GB.</summary>
    public const long MaxImagenTikTokBytes = 20L * 1024 * 1024;
    public const int MaxFotosTikTok = 35;
    public const int MaxTextoTikTokVideo = 2200;
    public const int MaxTextoTikTokFotos = 4000;

    public static readonly string[] ImagenExt = [".jpg", ".jpeg", ".png", ".gif", ".webp"];
    public static readonly string[] VideoExt = [".mp4", ".m4v", ".mov", ".webm"];

    /// <summary>Etapas manuales del tablero (las que el usuario mueve a mano).</summary>
    public static readonly MarketingPostStatus[] Manuales =
        [MarketingPostStatus.Idea, MarketingPostStatus.EnDesarrollo, MarketingPostStatus.Listo];

    /// <summary>
    /// Estados en que la pieza se puede programar. Una ya publicada tambien: la misma pieza sale por otra red
    /// (p. ej. primero Facebook y despues Instagram) sin tener que copiarla.
    /// </summary>
    public static bool Programable(MarketingPostStatus s)
        => s is MarketingPostStatus.Listo or MarketingPostStatus.Programado or MarketingPostStatus.Publicado;

    /// <summary>
    /// Margen para no repetir la misma pieza por el mismo canal y linea: cubre lo maximo que un envio puede seguir en
    /// Publicando (difundir un estado a miles de contactos tarda minutos).
    /// </summary>
    public static readonly TimeSpan MargenRepeticion = MarketingPublishService.StaleAfter;

    /// <summary>La publicacion esta saliendo, o sale en cuanto pase la cola.</summary>
    public static bool EnCamino(MarketingPublicationStatus s, DateTimeOffset programada, DateTimeOffset ahora)
        => s == MarketingPublicationStatus.Publicando || (s == MarketingPublicationStatus.Programada && programada <= ahora);

    /// <summary>Publicar a la hora <paramref name="cuando"/> repetiria esta otra publicacion de la misma pieza y linea.</summary>
    public static bool Repite(MarketingPublicationStatus s, DateTimeOffset programada, DateTimeOffset cuando, DateTimeOffset ahora)
        => s is MarketingPublicationStatus.Programada or MarketingPublicationStatus.Publicando
            && ((EnCamino(s, programada, ahora) ? ahora : programada) - cuando).Duration() < MargenRepeticion;

    public static string Etiqueta(MarketingPostStatus s) => s switch
    {
        MarketingPostStatus.Idea => "Idea",
        MarketingPostStatus.EnDesarrollo => "En desarrollo",
        MarketingPostStatus.Listo => "Listo",
        MarketingPostStatus.Programado => "Programado",
        MarketingPostStatus.Publicado => "Publicado",
        MarketingPostStatus.Archivado => "Archivado",
        _ => s.ToString()
    };

    public static string Etiqueta(MarketingChannel c) => c switch
    {
        MarketingChannel.WhatsAppEstado => "Estado de WhatsApp",
        MarketingChannel.Facebook => "Facebook",
        MarketingChannel.Instagram => "Instagram",
        MarketingChannel.LinkedIn => "LinkedIn",
        MarketingChannel.TikTok => "TikTok",
        _ => c.ToString()
    };

    public static string Etiqueta(MarketingPublicationStatus s) => s switch
    {
        MarketingPublicationStatus.Programada => "Programada",
        MarketingPublicationStatus.Publicando => "Publicando",
        MarketingPublicationStatus.Publicada => "Publicada",
        MarketingPublicationStatus.Fallida => "Fallida",
        MarketingPublicationStatus.Cancelada => "Cancelada",
        MarketingPublicationStatus.RequiereRevision => "Requiere revision",
        _ => s.ToString()
    };

    public static string Etiqueta(MarketingPublicationFormat f) => f switch
    {
        MarketingPublicationFormat.Feed => "Publicacion",
        MarketingPublicationFormat.Historia => "Historia",
        MarketingPublicationFormat.Reel => "Reel",
        _ => f.ToString()
    };

    /// <summary>Canales de Meta: publican por una pagina conectada (MarketingMetaConnection).</summary>
    public static bool EsMeta(MarketingChannel c) => c is MarketingChannel.Facebook or MarketingChannel.Instagram;

    /// <summary>Canales que ya publican de verdad. El resto se muestra como "proximamente".</summary>
    public static bool CanalDisponible(MarketingChannel c)
        => c is MarketingChannel.WhatsAppEstado or MarketingChannel.Facebook or MarketingChannel.Instagram or MarketingChannel.TikTok;

    /// <summary>TikTok publica por una cuenta conectada (MarketingTikTokConnection, ADR-0229).</summary>
    public static bool EsTikTok(MarketingChannel c) => c == MarketingChannel.TikTok;

    /// <summary>Canales que publican por una cuenta conectada (pausa, ritmo y revision de salud).</summary>
    public static bool UsaConexion(MarketingChannel c) => EsMeta(c) || EsTikTok(c);

    /// <summary>
    /// Valida un movimiento MANUAL en el tablero. Programado y Publicado no se ponen a mano (los pone la cola o
    /// "Marcar publicada"); una pieza Programado no se mueve hasta cancelar sus publicaciones.
    /// Devuelve null si se permite, o el error para el usuario.
    /// </summary>
    public static string? ValidarMovimiento(MarketingPostStatus desde, MarketingPostStatus hacia)
    {
        if (desde == hacia) { return null; }
        if (hacia is MarketingPostStatus.Programado)
        {
            return "Para programar una pieza usa \"Programar publicacion\" (debe estar en Listo).";
        }
        if (hacia is MarketingPostStatus.Publicado)
        {
            return "Una pieza pasa a Publicado cuando sale por un canal o con \"Marcar como publicada\".";
        }
        if (desde is MarketingPostStatus.Programado)
        {
            return "La pieza tiene publicaciones programadas: cancelalas antes de moverla.";
        }
        if (desde is MarketingPostStatus.Publicado && hacia is not MarketingPostStatus.Archivado)
        {
            return "Una pieza publicada solo se puede archivar.";
        }
        return null;
    }

    /// <summary>
    /// Estado de la pieza segun su cola: con algo pendiente (programada, publicando o fallida) queda Programado;
    /// si todo salio (o se cancelo y algo salio) queda Publicado; si todo se cancelo vuelve a Listo. Las piezas que
    /// no estaban en la cola (Idea/En desarrollo/Archivado) no cambian si no tienen publicaciones activas.
    /// <paramref name="yaPublicada"/>: la pieza ya habia salido (incluso marcada a mano); si se cancela lo demas,
    /// vuelve a Publicado y no a Listo.
    /// </summary>
    public static MarketingPostStatus EstadoSegunPublicaciones(MarketingPostStatus actual,
        IEnumerable<MarketingPublicationStatus> publicaciones, bool yaPublicada = false)
    {
        var lista = publicaciones.ToList();
        if (lista.Any(s => s is MarketingPublicationStatus.Programada or MarketingPublicationStatus.Publicando or MarketingPublicationStatus.Fallida
            or MarketingPublicationStatus.RequiereRevision))
        {
            return MarketingPostStatus.Programado;
        }
        if (yaPublicada || lista.Any(s => s == MarketingPublicationStatus.Publicada))
        {
            return actual == MarketingPostStatus.Archivado ? actual : MarketingPostStatus.Publicado;
        }
        return actual == MarketingPostStatus.Programado ? MarketingPostStatus.Listo : actual;
    }

    /// <summary>
    /// Texto final de la publicacion: texto (del canal o base) + hashtags normalizados (#palabra) + enlace, en
    /// bloques separados por una linea en blanco. Vacios se omiten.
    /// </summary>
    public static string ComponerTexto(string? texto, string? hashtags, string? enlace)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(texto)) { partes.Add(texto.Trim()); }
        var tags = NormalizarHashtags(hashtags);
        if (tags.Length > 0) { partes.Add(tags); }
        if (!string.IsNullOrWhiteSpace(enlace)) { partes.Add(enlace.Trim()); }
        return string.Join("\n\n", partes);
    }

    /// <summary>"marca, #oferta  verano" -> "#marca #oferta #verano" (sin duplicados, orden de aparicion).</summary>
    public static string NormalizarHashtags(string? hashtags)
    {
        if (string.IsNullOrWhiteSpace(hashtags)) { return string.Empty; }
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var salida = new List<string>();
        foreach (var raw in hashtags.Split([' ', ',', ';', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var t = raw.Trim().TrimStart('#');
            if (t.Length == 0) { continue; }
            var tag = "#" + t;
            if (vistos.Add(tag)) { salida.Add(tag); }
        }
        return string.Join(' ', salida);
    }

    /// <summary>Tipo de medio por extension; null si no se admite en la biblioteca.</summary>
    public static MarketingAssetKind? TipoPorExtension(string? fileName)
    {
        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (ImagenExt.Contains(ext)) { return MarketingAssetKind.Imagen; }
        if (VideoExt.Contains(ext)) { return MarketingAssetKind.Video; }
        return null;
    }

    /// <summary>MIME de una imagen por su CONTENIDO (no por el nombre). Null si no es PNG/JPEG/GIF/WEBP.</summary>
    public static string? MimeImagen(ReadOnlySpan<byte> d)
    {
        if (d.Length >= 8 && d[0] == 0x89 && d[1] == (byte)'P' && d[2] == (byte)'N' && d[3] == (byte)'G') { return "image/png"; }
        if (d.Length >= 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) { return "image/jpeg"; }
        if (d.Length >= 6 && d[0] == (byte)'G' && d[1] == (byte)'I' && d[2] == (byte)'F') { return "image/gif"; }
        if (d.Length >= 12 && d[0] == (byte)'R' && d[1] == (byte)'I' && d[2] == (byte)'F' && d[3] == (byte)'F'
            && d[8] == (byte)'W' && d[9] == (byte)'E' && d[10] == (byte)'B' && d[11] == (byte)'P') { return "image/webp"; }
        return null;
    }

    public static string MimeVideo(string? fileName) => Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant() switch
    {
        ".webm" => "video/webm",
        ".mov" => "video/quicktime",
        _ => "video/mp4"
    };

    /// <summary>
    /// Que admite cada canal. Estados de WhatsApp: texto solo, o imagenes JPG/PNG y videos MP4 (cada medio sale
    /// como un estado aparte, en orden). Devuelve null si se puede publicar, o el error para el usuario.
    /// </summary>
    public static string? ValidarParaCanal(MarketingChannel canal, string textoCompuesto, IReadOnlyList<MarketingPublishItem> medios)
        => ValidarParaCanal(canal, null, textoCompuesto, medios);

    /// <summary>
    /// Igual, con el formato de Meta (ADR-0227). Facebook: publicacion de texto, fotos (hasta 10, 4 MB c/u) o UN
    /// video; historias = un medio por historia. Instagram: siempre con medio; imagen JPEG (8 MB) o video; 2 a 20
    /// medios = carrusel; Reel = un video; historias = un medio por historia.
    /// </summary>
    public static string? ValidarParaCanal(MarketingChannel canal, MarketingPublicationFormat? formato, string textoCompuesto,
        IReadOnlyList<MarketingPublishItem> medios)
    {
        if (!CanalDisponible(canal))
        {
            return $"{Etiqueta(canal)} aun no esta disponible: llega en una fase siguiente del modulo.";
        }
        if (medios.Count == 0 && string.IsNullOrWhiteSpace(textoCompuesto))
        {
            return "La pieza no tiene texto ni medios: no hay nada que publicar.";
        }
        if (canal == MarketingChannel.WhatsAppEstado)
        {
            foreach (var m in medios)
            {
                var ext = Path.GetExtension(m.FileName).ToLowerInvariant();
                if (m.Kind == MarketingAssetKind.Imagen && ext is not (".jpg" or ".jpeg" or ".png"))
                {
                    return $"\"{m.FileName}\": los estados de WhatsApp admiten imagenes JPG o PNG.";
                }
                if (m.Kind == MarketingAssetKind.Video && ext is not (".mp4" or ".m4v"))
                {
                    return $"\"{m.FileName}\": los estados de WhatsApp admiten videos MP4.";
                }
                if (m.Kind == MarketingAssetKind.Video && m.SizeBytes > MaxVideoEstadoBytes)
                {
                    return $"\"{m.FileName}\" pesa mas de {MaxVideoEstadoBytes / (1024 * 1024)} MB: es muy pesado para un estado de WhatsApp.";
                }
            }
        }
        if (canal == MarketingChannel.Facebook) { return ValidarFacebook(formato, medios); }
        if (canal == MarketingChannel.Instagram) { return ValidarInstagram(formato, textoCompuesto, medios); }
        if (canal == MarketingChannel.TikTok) { return ValidarTikTok(textoCompuesto, medios); }
        return null;
    }

    /// <summary>
    /// TikTok (ADR-0229): siempre con medio; UN video (MP4, MOV o WebM) o de 1 a 35 fotos JPEG/WebP de hasta 20 MB,
    /// sin mezclar. Texto: 2200 caracteres en video, 4000 en fotos (el titulo de las fotos es la primera linea).
    /// </summary>
    private static string? ValidarTikTok(string texto, IReadOnlyList<MarketingPublishItem> medios)
    {
        if (medios.Count == 0) { return "TikTok no publica solo texto: agrega un video o fotos a la pieza."; }
        var videos = medios.Count(m => m.Kind == MarketingAssetKind.Video);
        if (videos > 0 && medios.Count > 1) { return "TikTok publica UN video, o de 1 a 35 fotos (sin mezclar fotos y video)."; }
        foreach (var m in medios)
        {
            var ext = Path.GetExtension(m.FileName).ToLowerInvariant();
            if (m.Kind == MarketingAssetKind.Imagen && ext is not (".jpg" or ".jpeg" or ".webp"))
            {
                return $"\"{m.FileName}\": TikTok solo acepta fotos JPG o WebP. Exportala como JPG y vuelve a subirla.";
            }
            if (m.Kind == MarketingAssetKind.Imagen && m.SizeBytes > MaxImagenTikTokBytes)
            {
                return $"\"{m.FileName}\" pesa mas de 20 MB: TikTok no la acepta.";
            }
            if (m.Kind == MarketingAssetKind.Video && ext is not (".mp4" or ".m4v" or ".mov" or ".webm"))
            {
                return $"\"{m.FileName}\": TikTok admite videos MP4, MOV o WebM.";
            }
        }
        if (medios.Count > MaxFotosTikTok) { return $"Una publicacion de fotos en TikTok lleva maximo {MaxFotosTikTok} fotos."; }
        var max = videos > 0 ? MaxTextoTikTokVideo : MaxTextoTikTokFotos;
        return texto.Length > max ? $"El texto pasa de {max} caracteres: TikTok lo rechaza." : null;
    }

    private static string? ValidarFacebook(MarketingPublicationFormat? formato, IReadOnlyList<MarketingPublishItem> medios)
    {
        if (formato is null) { return "Elige el formato de Facebook: publicacion o historia."; }
        if (formato == MarketingPublicationFormat.Reel) { return "Los Reels se publican en Instagram; en Facebook usa publicacion o historia."; }
        foreach (var m in medios)
        {
            var ext = Path.GetExtension(m.FileName).ToLowerInvariant();
            if (m.Kind == MarketingAssetKind.Imagen && ext is not (".jpg" or ".jpeg" or ".png" or ".gif"))
            {
                return $"\"{m.FileName}\": Facebook admite fotos JPG, PNG o GIF.";
            }
            if (m.Kind == MarketingAssetKind.Imagen && m.SizeBytes > MaxFotoFacebookBytes)
            {
                return $"\"{m.FileName}\" pesa mas de 4 MB: Facebook no acepta fotos tan pesadas. Reducela y vuelve a subirla.";
            }
            if (m.Kind == MarketingAssetKind.Video && ext is not (".mp4" or ".m4v" or ".mov"))
            {
                return $"\"{m.FileName}\": Facebook admite videos MP4 o MOV.";
            }
        }
        if (formato == MarketingPublicationFormat.Historia)
        {
            if (medios.Count == 0) { return "Una historia de Facebook necesita una imagen o un video."; }
            return medios.Count > MaxHistoriasPorPieza ? $"Maximo {MaxHistoriasPorPieza} historias por pieza (una por medio)." : null;
        }
        if (medios.Any(m => m.Kind == MarketingAssetKind.Video) && medios.Count > 1)
        {
            return "Una publicacion de Facebook lleva fotos O un video (no ambos, ni varios videos). Separa la pieza o usa historias.";
        }
        return medios.Count > MaxFotosFacebook ? $"Una publicacion de Facebook lleva maximo {MaxFotosFacebook} fotos." : null;
    }

    private static string? ValidarInstagram(MarketingPublicationFormat? formato, string texto, IReadOnlyList<MarketingPublishItem> medios)
    {
        if (formato is null) { return "Elige el formato de Instagram: publicacion, reel o historia."; }
        if (medios.Count == 0) { return "Instagram no publica solo texto: agrega una imagen o un video a la pieza."; }
        foreach (var m in medios)
        {
            var ext = Path.GetExtension(m.FileName).ToLowerInvariant();
            if (m.Kind == MarketingAssetKind.Imagen && ext is not (".jpg" or ".jpeg"))
            {
                return $"\"{m.FileName}\": Instagram solo acepta imagenes JPEG (.jpg). Exportala como JPG y vuelve a subirla.";
            }
            if (m.Kind == MarketingAssetKind.Imagen && m.SizeBytes > MaxImagenInstagramBytes)
            {
                return $"\"{m.FileName}\" pesa mas de 8 MB: Instagram no la acepta.";
            }
            if (m.Kind == MarketingAssetKind.Video && ext is not (".mp4" or ".m4v" or ".mov"))
            {
                return $"\"{m.FileName}\": Instagram admite videos MP4 o MOV.";
            }
        }
        if (formato != MarketingPublicationFormat.Historia)
        {
            if (texto.Length > MaxTextoInstagram) { return $"El texto pasa de {MaxTextoInstagram} caracteres: Instagram lo rechaza."; }
            var hashtags = texto.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries).Count(w => w.StartsWith('#'));
            if (hashtags > MaxHashtagsInstagram) { return $"Instagram admite maximo {MaxHashtagsInstagram} hashtags por publicacion."; }
        }
        return formato switch
        {
            MarketingPublicationFormat.Reel when medios.Count != 1 || medios[0].Kind != MarketingAssetKind.Video
                => "Un Reel es exactamente UN video.",
            MarketingPublicationFormat.Historia when medios.Count > MaxHistoriasPorPieza
                => $"Maximo {MaxHistoriasPorPieza} historias por pieza (una por medio).",
            MarketingPublicationFormat.Feed when medios.Count > MaxCarruselInstagram
                => $"Un carrusel de Instagram lleva maximo {MaxCarruselInstagram} medios.",
            _ => null
        };
    }

    // ------------------------------------------------------------------ promesas de salud (ADR-0227)

    private static readonly (string Patron, string Frase)[] PromesasSalud =
    [
        (@"\bcura(r|n|mos|ra|cion|tiva|tivo)?\b", "curar"),
        (@"\bsana(r|n|cion)\b", "sanar"), // "sana" sola es adjetivo (comida sana): no cuenta
        (@"\b(tratar|trata|tratamiento para|tratamiento de)\s+(la |el |las |los |tu |su )?(enfermedad|diabetes|cancer|artritis|hipertension|depresion|ansiedad|obesidad)", "tratar enfermedades"),
        (@"\belimina(r|n)?\s+(la |el |las |los |tu |su )?(enfermedad|enfermedades|dolor|diabetes|cancer|artritis|hipertension|celulitis|grasa)", "eliminar enfermedades o dolor"),
        (@"\b(baja|bajar|bajas|pierde|perder|pierdes|adelgaza|adelgazar|adelgazas)\s+(hasta\s+)?\d+\s*(kilos|kg|kgs|libras|lb|tallas)\b", "bajar de peso con cifra"),
        (@"\bresultados?\s+(100\s*%\s*)?garantizad[oa]s?\b", "resultados garantizados"),
        (@"\bgarantia\s+de\s+resultados?\b", "resultados garantizados"),
        (@"\b100\s*%\s*(efectivo|efectiva|garantizado|garantizada)\b", "100% efectivo"),
        (@"\bantes\s+y\s+despues\b", "antes y despues"),
        (@"\bmilagros[oa]s?\b", "milagroso"),
    ];

    /// <summary>
    /// Frases de promesas de salud en el texto (sin tildes ni mayusculas): curar, sanar, tratar o eliminar
    /// enfermedades, bajar X kilos, resultados garantizados, antes y despues, milagroso. Vacio si no hay. Meta las
    /// restringe; la cola manda la publicacion a revision humana si la pagina lo pide.
    /// </summary>
    public static IReadOnlyList<string> DetectarPromesasSalud(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) { return Array.Empty<string>(); }
        var norm = SinTildes(texto).ToLowerInvariant();
        var halladas = new List<string>();
        foreach (var (patron, frase) in PromesasSalud)
        {
            if (!halladas.Contains(frase) && System.Text.RegularExpressions.Regex.IsMatch(norm, patron,
                System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)))
            {
                halladas.Add(frase);
            }
        }
        return halladas;
    }

    private static string SinTildes(string s)
    {
        var d = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(d.Length);
        foreach (var ch in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }
        return sb.ToString().Normalize(System.Text.NormalizationForm.FormC);
    }
}
