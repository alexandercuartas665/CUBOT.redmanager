using CubotRedManager.Application.Abstractions;
using CubotRedManager.Domain.Entities;
using CubotRedManager.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CubotRedManager.Application.Marketing;

/// <summary>
/// Casos de uso del Estudio de contenido (ADR 0005): campanas, biblioteca y piezas de cada Cliente. No lanza por
/// reglas de negocio: devuelve <see cref="MarketingResult"/> con el mensaje para la persona. Toda operacion valida
/// que el Cliente sea accesible para el usuario actual (Operator: solo Clientes asignados).
/// </summary>
public sealed class MarketingService : IMarketingService
{
    private readonly IApplicationDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly TimeProvider _clock;

    public MarketingService(IApplicationDbContext db, ITenantContext tenant, TimeProvider clock)
    {
        _db = db;
        _tenant = tenant;
        _clock = clock;
    }

    // ============================================ Clientes ============================================

    public async Task<IReadOnlyList<MarketingClientOptionDto>> ClientesAsync(CancellationToken ct = default)
    {
        var permitidos = await PermitidosAsync(ct);
        var clientes = await _db.Clients.AsNoTracking()
            .Where(c => c.IsActive && permitidos.Contains(c.Id))
            .OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, c.BrandColorsJson })
            .ToListAsync(ct);
        return clientes.Select(c => new MarketingClientOptionDto(c.Id, c.Name, PrimerColor(c.BrandColorsJson))).ToList();
    }

    // ============================================ Campanas ============================================

    public async Task<IReadOnlyList<MarketingCampaignDto>> ListarCampanasAsync(Guid clientId, CancellationToken ct = default)
    {
        if (!await PuedeAsync(clientId, ct)) { return Array.Empty<MarketingCampaignDto>(); }
        var campanas = await _db.MarketingCampaigns.AsNoTracking().Where(c => c.ClientId == clientId)
            .OrderBy(c => c.Nombre).ToListAsync(ct);
        var conteos = await _db.MarketingPosts.AsNoTracking().Where(p => p.ClientId == clientId && p.CampaignId != null)
            .GroupBy(p => p.CampaignId!.Value).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        var porCampana = conteos.ToDictionary(x => x.Key, x => x.N);
        return campanas.Select(c => new MarketingCampaignDto(c.Id, c.ClientId, c.Nombre, c.Objetivo, c.Color, c.FechaInicio,
            c.FechaFin, porCampana.TryGetValue(c.Id, out var n) ? n : 0)).ToList();
    }

    public async Task<MarketingResult> GuardarCampanaAsync(GuardarCampanaRequest req, CancellationToken ct = default)
    {
        _db.ClearTracking();
        if (_tenant.TenantId is not Guid tenantId) { return MarketingResult.Mal("No hay agencia activa."); }
        var nombre = Clip(req.Nombre, 150);
        if (nombre is null) { return MarketingResult.Mal("La campana necesita un nombre."); }
        if (req.FechaInicio is DateOnly ini && req.FechaFin is DateOnly fin && fin < ini)
        {
            return MarketingResult.Mal("La fecha final no puede ser anterior a la inicial.");
        }
        MarketingCampaign c;
        if (req.Id is Guid id)
        {
            var existente = await _db.MarketingCampaigns.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (existente is null || !await PuedeAsync(existente.ClientId, ct)) { return MarketingResult.Mal("La campana no existe."); }
            c = existente;
        }
        else
        {
            if (!await PuedeAsync(req.ClientId, ct)) { return MarketingResult.Mal("No tienes acceso a ese cliente."); }
            c = new MarketingCampaign { TenantId = tenantId, ClientId = req.ClientId };
            _db.MarketingCampaigns.Add(c);
        }
        c.Nombre = nombre;
        c.Objetivo = Clip(req.Objetivo, 1000);
        c.Color = ColorValido(req.Color) ?? "#A03DC9";
        c.FechaInicio = req.FechaInicio;
        c.FechaFin = req.FechaFin;
        await _db.SaveChangesAsync(ct);
        return MarketingResult.Bien(c.Id);
    }

    public async Task<MarketingResult> EliminarCampanaAsync(Guid id, CancellationToken ct = default)
    {
        _db.ClearTracking();
        var c = await _db.MarketingCampaigns.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null || !await PuedeAsync(c.ClientId, ct)) { return MarketingResult.Mal("La campana no existe."); }
        // Las piezas y medios quedan sin campana (no se borran).
        var piezas = await _db.MarketingPosts.Where(p => p.CampaignId == id).ToListAsync(ct);
        foreach (var p in piezas) { p.CampaignId = null; }
        var medios = await _db.MarketingAssets.Where(a => a.CampaignId == id).ToListAsync(ct);
        foreach (var a in medios) { a.CampaignId = null; }
        c.DeletedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(ct);
        return MarketingResult.Bien(id);
    }

    // ============================================ Biblioteca ============================================

    public async Task<IReadOnlyList<MarketingAssetDto>> ListarMediosAsync(Guid clientId, string? buscar = null, MarketingAssetKind? kind = null,
        Guid? campaignId = null, CancellationToken ct = default)
    {
        if (!await PuedeAsync(clientId, ct)) { return Array.Empty<MarketingAssetDto>(); }
        var q = _db.MarketingAssets.AsNoTracking().Where(a => a.ClientId == clientId);
        if (kind is MarketingAssetKind k) { q = q.Where(a => a.Kind == k); }
        if (campaignId is Guid cid) { q = q.Where(a => a.CampaignId == cid); }
        var medios = await q.OrderByDescending(a => a.CreatedAt).ToListAsync(ct);
        var ids = medios.Select(a => a.Id).ToList();
        var usos = await _db.MarketingPostAssets.AsNoTracking().Where(x => ids.Contains(x.AssetId))
            .GroupBy(x => x.AssetId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        var porMedio = usos.ToDictionary(x => x.Key, x => x.N);
        var lista = medios.Select(a => Map(a, porMedio.TryGetValue(a.Id, out var n) ? n : 0));
        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var t = buscar.Trim();
            lista = lista.Where(a => Contiene(a.FileName, t) || Contiene(a.Descripcion, t) || Contiene(a.Etiquetas, t));
        }
        return lista.ToList();
    }

    public async Task<MarketingResult> SubirMedioAsync(Guid clientId, Stream content, string fileName, Guid? campaignId, CancellationToken ct = default)
    {
        _db.ClearTracking();
        if (_tenant.TenantId is not Guid tenantId) { return MarketingResult.Mal("No hay agencia activa."); }
        if (!await PuedeAsync(clientId, ct)) { return MarketingResult.Mal("No tienes acceso a ese cliente."); }
        var kind = MarketingRules.TipoPorExtension(fileName);
        if (kind is null)
        {
            return MarketingResult.Mal("Formato no admitido. Imagenes: jpg, png, gif o webp. Videos: mp4, m4v, mov o webm.");
        }
        if (campaignId is Guid cid && !await _db.MarketingCampaigns.AnyAsync(c => c.Id == cid && c.ClientId == clientId, ct)) { campaignId = null; }

        var nombre = Clip(Path.GetFileName(fileName), 255) ?? "medio";
        var max = kind == MarketingAssetKind.Imagen ? MarketingRules.MaxImagenBytes : MarketingRules.MaxVideoBytes;
        var bytes = await LeerTodoAsync(content, max, ct);
        if (bytes is null) { return MarketingResult.Mal($"El archivo supera el limite de {max / (1024 * 1024)} MB."); }
        string mime;
        int? width = null, height = null;
        if (kind == MarketingAssetKind.Imagen)
        {
            var detectado = MarketingRules.MimeImagen(bytes);
            if (detectado is null) { return MarketingResult.Mal("El archivo no es una imagen valida (jpg, png, gif o webp)."); }
            mime = detectado;
            (width, height) = Dimensiones(bytes);
        }
        else
        {
            mime = MarketingRules.MimeVideo(nombre);
        }

        var file = new MarketingMediaFile { TenantId = tenantId, FileName = nombre, ContentType = mime, SizeBytes = bytes.LongLength, Content = bytes };
        _db.MarketingMediaFiles.Add(file);
        var asset = new MarketingAsset
        {
            TenantId = tenantId,
            ClientId = clientId,
            FileId = file.Id,
            Kind = kind.Value,
            FileName = nombre,
            MimeType = mime,
            SizeBytes = bytes.LongLength,
            Width = width,
            Height = height,
            CampaignId = campaignId,
            Descripcion = Clip(Path.GetFileNameWithoutExtension(nombre).Replace('_', ' ').Replace('-', ' '), 500),
            CreatedByName = await NombreActualAsync(ct)
        };
        _db.MarketingAssets.Add(asset);
        await _db.SaveChangesAsync(ct);
        return MarketingResult.Bien(asset.Id);
    }

    public async Task<MarketingResult> ActualizarMedioAsync(Guid id, string? descripcion, string? etiquetas, Guid? campaignId, CancellationToken ct = default)
    {
        _db.ClearTracking();
        var a = await _db.MarketingAssets.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null || !await PuedeAsync(a.ClientId, ct)) { return MarketingResult.Mal("El medio no existe."); }
        if (campaignId is Guid cid && !await _db.MarketingCampaigns.AnyAsync(c => c.Id == cid && c.ClientId == a.ClientId, ct)) { campaignId = null; }
        a.Descripcion = Clip(descripcion, 500);
        a.Etiquetas = Clip(etiquetas, 300);
        a.CampaignId = campaignId;
        await _db.SaveChangesAsync(ct);
        return MarketingResult.Bien(id);
    }

    public async Task<MarketingResult> EliminarMedioAsync(Guid id, CancellationToken ct = default)
    {
        _db.ClearTracking();
        var a = await _db.MarketingAssets.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null || !await PuedeAsync(a.ClientId, ct)) { return MarketingResult.Mal("El medio no existe."); }
        var vinculos = await _db.MarketingPostAssets.Where(x => x.AssetId == id).ToListAsync(ct);
        var postIds = vinculos.Select(v => v.PostId).Distinct().ToList();
        var posts = await _db.MarketingPosts.AsNoTracking().Where(p => postIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Titulo, p.Status }).ToListAsync(ct);
        var programada = posts.FirstOrDefault(p => p.Status == MarketingPostStatus.Programado);
        if (programada is not null)
        {
            return MarketingResult.Mal($"El medio esta en la pieza programada \"{programada.Titulo}\". Cancela su publicacion o quita el medio primero.");
        }
        // Se suelta de las piezas no publicadas; las publicadas conservan su historia. El binario se conserva.
        var publicadas = posts.Where(p => p.Status == MarketingPostStatus.Publicado).Select(p => p.Id).ToHashSet();
        foreach (var v in vinculos.Where(v => !publicadas.Contains(v.PostId))) { _db.MarketingPostAssets.Remove(v); }
        a.DeletedAt = _clock.GetUtcNow();
        await _db.SaveChangesAsync(ct);
        return MarketingResult.Bien(id);
    }

    // ============================================ Piezas ============================================

    public async Task<IReadOnlyList<MarketingPostCardDto>> TableroAsync(Guid clientId, Guid? campaignId = null, string? buscar = null,
        bool incluirArchivadas = false, CancellationToken ct = default)
    {
        if (!await PuedeAsync(clientId, ct)) { return Array.Empty<MarketingPostCardDto>(); }
        var q = _db.MarketingPosts.AsNoTracking().Where(p => p.ClientId == clientId);
        if (!incluirArchivadas) { q = q.Where(p => p.Status != MarketingPostStatus.Archivado); }
        if (campaignId is Guid cid) { q = q.Where(p => p.CampaignId == cid); }
        var posts = await q.OrderBy(p => p.Orden).ThenByDescending(p => p.CreatedAt).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var t = buscar.Trim();
            posts = posts.Where(p => Contiene(p.Titulo, t) || Contiene(p.Texto, t) || Contiene(p.Hashtags, t)).ToList();
        }
        if (posts.Count == 0) { return Array.Empty<MarketingPostCardDto>(); }

        var ids = posts.Select(p => p.Id).ToList();
        var medios = await (from pa in _db.MarketingPostAssets.AsNoTracking()
                            join a in _db.MarketingAssets.IgnoreQueryFilters().AsNoTracking() on pa.AssetId equals a.Id
                            where ids.Contains(pa.PostId) && a.TenantId == pa.TenantId
                            orderby pa.Orden
                            select new { pa.PostId, a.FileId, a.Kind }).ToListAsync(ct);
        var pubs = await _db.MarketingPublications.AsNoTracking().Where(x => ids.Contains(x.PostId))
            .Select(x => new { x.PostId, x.Status, x.ScheduledAtUtc, x.Channel }).ToListAsync(ct);
        var campanas = await _db.MarketingCampaigns.AsNoTracking().Where(c => c.ClientId == clientId).ToDictionaryAsync(c => c.Id, ct);

        return posts.Select(p =>
        {
            var mis = medios.Where(m => m.PostId == p.Id).ToList();
            var portada = mis.FirstOrDefault();
            var misPubs = pubs.Where(x => x.PostId == p.Id).ToList();
            var proxima = misPubs.Where(x => x.Status == MarketingPublicationStatus.Programada)
                .Select(x => (DateTimeOffset?)x.ScheduledAtUtc).OrderBy(x => x).FirstOrDefault();
            MarketingCampaign? camp = p.CampaignId is Guid c && campanas.TryGetValue(c, out var cc) ? cc : null;
            return new MarketingPostCardDto(p.Id, p.Titulo, p.Texto, p.Status, p.CampaignId, camp?.Nombre, camp?.Color,
                p.ResponsableNombre, p.FechaObjetivo, p.Orden, portada?.FileId, portada?.Kind, mis.Count, proxima,
                misPubs.Count(x => x.Status == MarketingPublicationStatus.Fallida),
                misPubs.Where(x => x.Status != MarketingPublicationStatus.Cancelada).Select(x => x.Channel).Distinct().ToList(),
                p.Version);
        }).ToList();
    }

    public async Task<MarketingPostDetailDto?> DetalleAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _db.MarketingPosts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null || !await PuedeAsync(p.ClientId, ct)) { return null; }
        // Los medios borrados de la biblioteca siguen visibles en piezas publicadas (conservan su historia).
        var medios = await (from pa in _db.MarketingPostAssets.AsNoTracking()
                            join a in _db.MarketingAssets.IgnoreQueryFilters().AsNoTracking() on pa.AssetId equals a.Id
                            where pa.PostId == id && a.TenantId == pa.TenantId
                            orderby pa.Orden
                            select a).ToListAsync(ct);
        var eventos = await _db.MarketingPostEvents.AsNoTracking().Where(e => e.PostId == id)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id).Take(100)
            .Select(e => new MarketingEventDto(e.CreatedAt, e.Tipo, e.Detalle, e.ActorNombre)).ToListAsync(ct);
        var pubDtos = await MapPublicacionesAsync(_db.MarketingPublications.AsNoTracking().Where(x => x.PostId == id), ct);
        return new MarketingPostDetailDto(p.Id, p.ClientId, p.Titulo, p.Texto, p.Hashtags, p.Enlace, p.Status, p.CampaignId,
            p.ResponsableUserId, p.ResponsableNombre, p.FechaObjetivo, p.ColorFondo, p.PublicadoAt, p.CreatedByName,
            p.CreatedAt, p.Version, medios.Select(a => Map(a, 0)).ToList(), pubDtos, eventos);
    }

    public async Task<MarketingResult> GuardarPiezaAsync(GuardarPiezaRequest req, CancellationToken ct = default)
    {
        _db.ClearTracking();
        if (_tenant.TenantId is not Guid tenantId) { return MarketingResult.Mal("No hay agencia activa."); }
        var titulo = Clip(req.Titulo, 200);
        if (titulo is null) { return MarketingResult.Mal("La pieza necesita un titulo."); }
        var actor = await NombreActualAsync(ct);

        MarketingPost p;
        var nueva = req.Id is null;
        if (req.Id is Guid id)
        {
            var existente = await _db.MarketingPosts.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (existente is null || !await PuedeAsync(existente.ClientId, ct)) { return MarketingResult.Mal("La pieza no existe."); }
            if (req.Version is long v && existente.Version != v)
            {
                return MarketingResult.Mal("Otra persona cambio esta pieza mientras la editabas. Recarga para ver la version actual.");
            }
            p = existente;
        }
        else
        {
            if (!await PuedeAsync(req.ClientId, ct)) { return MarketingResult.Mal("No tienes acceso a ese cliente."); }
            var inicial = req.StatusInicial is MarketingPostStatus s && MarketingRules.Manuales.Contains(s) ? s : MarketingPostStatus.Idea;
            var maxOrden = await _db.MarketingPosts.Where(x => x.ClientId == req.ClientId && x.Status == inicial)
                .Select(x => (int?)x.Orden).MaxAsync(ct) ?? 0;
            p = new MarketingPost { TenantId = tenantId, ClientId = req.ClientId, Status = inicial, Orden = maxOrden + 1, CreatedByName = actor };
            _db.MarketingPosts.Add(p);
        }

        p.Titulo = titulo;
        p.Texto = Clip(req.Texto, 4000);
        p.Hashtags = Clip(req.Hashtags, 500);
        p.Enlace = Clip(req.Enlace, 500);
        p.FechaObjetivo = req.FechaObjetivo;
        p.ColorFondo = ColorValido(req.ColorFondo);
        p.CampaignId = req.CampaignId is Guid cid && await _db.MarketingCampaigns.AnyAsync(c => c.Id == cid && c.ClientId == p.ClientId, ct) ? cid : null;
        if (req.ResponsableUserId is Guid uid)
        {
            var u = (await UsuariosAsync(ct)).FirstOrDefault(x => x.Id == uid);
            p.ResponsableUserId = u?.Id;
            p.ResponsableNombre = Clip(u?.Nombre, 150);
        }
        else
        {
            p.ResponsableUserId = null;
            p.ResponsableNombre = null;
        }

        // Medios: se reemplaza la lista por la dada (solo medios vivos del mismo Cliente), en ese orden.
        var pedidos = (req.AssetIds ?? Array.Empty<Guid>()).Distinct().Take(MarketingRules.MaxCarruselInstagram).ToList();
        var validos = await _db.MarketingAssets.AsNoTracking().Where(a => pedidos.Contains(a.Id) && a.ClientId == p.ClientId)
            .Select(a => a.Id).ToListAsync(ct);
        var actuales = nueva ? new List<MarketingPostAsset>() : await _db.MarketingPostAssets.Where(x => x.PostId == p.Id).ToListAsync(ct);
        foreach (var v in actuales) { _db.MarketingPostAssets.Remove(v); }
        var orden = 0;
        foreach (var assetId in pedidos.Where(validos.Contains))
        {
            _db.MarketingPostAssets.Add(new MarketingPostAsset { TenantId = tenantId, PostId = p.Id, AssetId = assetId, Orden = orden++ });
        }
        if (!nueva) { _db.MarketingPosts.Entry(p).State = EntityState.Modified; } // sube la version aunque solo cambien medios

        AddEvento(tenantId, p.Id, nueva ? "creada" : "editada",
            nueva ? $"Pieza creada en {MarketingRules.Etiqueta(p.Status)}." : "Contenido actualizado.", actor);
        return await GuardarConConcurrenciaAsync(p.Id, ct);
    }

    public async Task<MarketingResult> MoverAsync(Guid id, MarketingPostStatus destino, long version, CancellationToken ct = default)
    {
        _db.ClearTracking();
        if (_tenant.TenantId is not Guid tenantId) { return MarketingResult.Mal("No hay agencia activa."); }
        var p = await _db.MarketingPosts.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null || !await PuedeAsync(p.ClientId, ct)) { return MarketingResult.Mal("La pieza no existe."); }
        if (p.Version != version) { return MarketingResult.Mal("Otra persona cambio esta pieza. Recarga el tablero."); }
        var error = MarketingRules.ValidarMovimiento(p.Status, destino);
        if (error is not null) { return MarketingResult.Mal(error); }
        if (p.Status == destino) { return MarketingResult.Bien(id); }
        var desde = p.Status;
        p.Status = destino;
        p.Orden = (await _db.MarketingPosts.Where(x => x.ClientId == p.ClientId && x.Status == destino)
            .Select(x => (int?)x.Orden).MaxAsync(ct) ?? 0) + 1;
        AddEvento(tenantId, id, "estado", $"{MarketingRules.Etiqueta(desde)} -> {MarketingRules.Etiqueta(destino)}", await NombreActualAsync(ct));
        return await GuardarConConcurrenciaAsync(id, ct);
    }

    public async Task<MarketingResult> MarcarPublicadaAsync(Guid id, string? nota, CancellationToken ct = default)
    {
        _db.ClearTracking();
        if (_tenant.TenantId is not Guid tenantId) { return MarketingResult.Mal("No hay agencia activa."); }
        var p = await _db.MarketingPosts.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null || !await PuedeAsync(p.ClientId, ct)) { return MarketingResult.Mal("La pieza no existe."); }
        if (p.Status is not (MarketingPostStatus.Listo or MarketingPostStatus.Programado))
        {
            return MarketingResult.Mal("Solo una pieza en Listo (o Programado) se puede marcar como publicada.");
        }
        if (p.Status == MarketingPostStatus.Programado)
        {
            if (await _db.MarketingPublications.AnyAsync(x => x.PostId == id && x.Status == MarketingPublicationStatus.Publicando, ct))
            {
                return MarketingResult.Mal("La pieza se esta publicando en este momento. Espera a que termine.");
            }
            var pendientes = await _db.MarketingPublications
                .Where(x => x.PostId == id && (x.Status == MarketingPublicationStatus.Programada || x.Status == MarketingPublicationStatus.Fallida
                    || x.Status == MarketingPublicationStatus.RequiereRevision))
                .ToListAsync(ct);
            foreach (var x in pendientes)
            {
                x.Status = MarketingPublicationStatus.Cancelada;
                x.Error = "Cancelada al marcar la pieza como publicada a mano.";
            }
        }
        p.Status = MarketingPostStatus.Publicado;
        p.PublicadoAt = _clock.GetUtcNow();
        AddEvento(tenantId, id, "publicada_manual", Clip(string.IsNullOrWhiteSpace(nota) ? "Marcada como publicada a mano." : nota, 1000),
            await NombreActualAsync(ct));
        return await GuardarConConcurrenciaAsync(id, ct);
    }

    public async Task<MarketingResult> EliminarPiezaAsync(Guid id, CancellationToken ct = default)
    {
        _db.ClearTracking();
        var p = await _db.MarketingPosts.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null || !await PuedeAsync(p.ClientId, ct)) { return MarketingResult.Mal("La pieza no existe."); }
        if (await _db.MarketingPublications.AnyAsync(x => x.PostId == id && x.Status == MarketingPublicationStatus.Publicando, ct))
        {
            return MarketingResult.Mal("La pieza se esta publicando en este momento. Espera a que termine.");
        }
        var pendientes = await _db.MarketingPublications
            .Where(x => x.PostId == id && (x.Status == MarketingPublicationStatus.Programada || x.Status == MarketingPublicationStatus.Fallida
                || x.Status == MarketingPublicationStatus.RequiereRevision))
            .ToListAsync(ct);
        foreach (var x in pendientes)
        {
            x.Status = MarketingPublicationStatus.Cancelada;
            x.Error = "Cancelada al eliminar la pieza.";
        }
        p.DeletedAt = _clock.GetUtcNow();
        if (_tenant.TenantId is Guid tenantId) { AddEvento(tenantId, id, "eliminada", "Pieza eliminada.", await NombreActualAsync(ct)); }
        return await GuardarConConcurrenciaAsync(id, ct);
    }

    // ============================================ Publicaciones ============================================

    public async Task<IReadOnlyList<MarketingPublicationDto>> ListarPublicacionesAsync(Guid clientId, CancellationToken ct = default)
    {
        if (!await PuedeAsync(clientId, ct)) { return Array.Empty<MarketingPublicationDto>(); }
        // Las de piezas eliminadas no salen: el filtro global de piezas las excluye.
        return await MapPublicacionesAsync(_db.MarketingPublications.AsNoTracking()
            .Where(x => _db.MarketingPosts.Any(p => p.Id == x.PostId && p.ClientId == clientId)), ct);
    }

    private async Task<List<MarketingPublicationDto>> MapPublicacionesAsync(IQueryable<MarketingPublication> q, CancellationToken ct)
    {
        var pubs = await q.OrderByDescending(x => x.ScheduledAtUtc).ThenByDescending(x => x.Id).Take(500).ToListAsync(ct);
        if (pubs.Count == 0) { return new List<MarketingPublicationDto>(); }
        var postIds = pubs.Select(x => x.PostId).Distinct().ToList();
        var posts = await _db.MarketingPosts.AsNoTracking().Where(p => postIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Titulo, p.CampaignId }).ToDictionaryAsync(p => p.Id, ct);
        var campIds = posts.Values.Where(p => p.CampaignId != null).Select(p => p.CampaignId!.Value).Distinct().ToList();
        var colores = await _db.MarketingCampaigns.AsNoTracking().Where(c => campIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Color, ct);
        var lineIds = pubs.Where(x => x.WhatsAppLineId != null).Select(x => x.WhatsAppLineId!.Value).Distinct().ToList();
        var lineas = await _db.WhatsAppLines.AsNoTracking().Where(l => lineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.InstanceName, ct);
        var pubIds = pubs.Select(x => x.Id).ToList();
        var vistas = await _db.MarketingPublicationViews.AsNoTracking().Where(v => pubIds.Contains(v.PublicationId))
            .GroupBy(v => v.PublicationId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return pubs.Select(x =>
        {
            var post = posts.GetValueOrDefault(x.PostId);
            return new MarketingPublicationDto(x.Id, x.PostId, post?.Titulo ?? "(pieza eliminada)", x.Channel, x.WhatsAppLineId,
                x.WhatsAppLineId is Guid l ? lineas.GetValueOrDefault(l) ?? "(linea eliminada)" : null,
                x.ScheduledAtUtc, x.Status, x.Intentos, x.PublicadaAtUtc, x.Error, x.PartesPublicadas, x.TextoCanal, post?.CampaignId,
                post?.CampaignId is Guid c ? colores.GetValueOrDefault(c) : null, vistas.GetValueOrDefault(x.Id),
                x.SocialAccountId, x.Formato, x.Permalink);
        }).ToList();
    }

    public async Task<MarketingResult> ProgramarAsync(ProgramarPublicacionRequest req, CancellationToken ct = default)
    {
        _db.ClearTracking();
        if (_tenant.TenantId is not Guid tenantId) { return MarketingResult.Mal("No hay agencia activa."); }
        var p = await _db.MarketingPosts.FirstOrDefaultAsync(x => x.Id == req.PostId, ct);
        if (p is null || !await PuedeAsync(p.ClientId, ct)) { return MarketingResult.Mal("La pieza no existe."); }
        if (!MarketingRules.Programable(p.Status))
        {
            return MarketingResult.Mal("Solo se programan piezas en Listo. Termina la pieza y muevela a Listo.");
        }
        if (req.Channel != MarketingChannel.WhatsAppEstado)
        {
            return MarketingResult.Mal($"{MarketingRules.Etiqueta(req.Channel)} aun no publica desde el Estudio: por ahora solo estados de WhatsApp.");
        }
        if (req.WhatsAppLineId is not Guid lineId) { return MarketingResult.Mal("Elige la linea de WhatsApp que publica el estado."); }
        if ((await LineasEstadoAsync(ct)).All(l => l.Id != lineId)) { return MarketingResult.Mal("Esa linea no puede publicar estados: debe ser una linea Evolution."); }

        var medios = await MarketingPublishService.MediosDeAsync(_db, p.Id, ct);
        var textoCanal = Clip(req.TextoCanal, 4000);
        var error = MarketingRules.ValidarParaCanal(req.Channel, MarketingRules.ComponerTexto(textoCanal ?? p.Texto, p.Hashtags, p.Enlace), medios);
        if (error is not null) { return MarketingResult.Mal(error); }

        var zona = await ZonaAsync(p.ClientId, ct);
        var ahora = _clock.GetUtcNow();
        var cuando = ahora;
        if (req.FechaHoraLocal is DateTime local)
        {
            var l = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            if (zona.IsInvalidTime(l)) { return MarketingResult.Mal("Esa hora no existe en la zona del cliente (cambio de horario). Elige otra."); }
            cuando = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(l, zona), TimeSpan.Zero);
            if (cuando < ahora.AddMinutes(-1)) { return MarketingResult.Mal("Esa fecha y hora ya pasaron. Elige una futura o publica ahora."); }
        }

        var repetida = await AvisoRepetidaAsync(p.Id, req.Channel, lineId, null, cuando, zona, ct);
        if (repetida is not null) { return MarketingResult.Mal(repetida); }

        var actor = await NombreActualAsync(ct);
        var pub = new MarketingPublication
        {
            TenantId = tenantId,
            PostId = p.Id,
            Channel = req.Channel,
            WhatsAppLineId = lineId,
            ScheduledAtUtc = cuando,
            TextoCanal = textoCanal,
            CreatedByName = actor
        };
        _db.MarketingPublications.Add(pub);
        p.Status = MarketingPostStatus.Programado;
        p.UpdatedAt = ahora; // sube la version aunque ya este en Programado: dos pestanas a la vez no crean dos envios
        AddEvento(tenantId, p.Id, "programada",
            $"{MarketingRules.Etiqueta(req.Channel)} para {TimeZoneInfo.ConvertTime(cuando, zona):yyyy-MM-dd HH:mm}.", actor);
        var r = await GuardarConConcurrenciaAsync(p.Id, ct);
        return r.Ok ? MarketingResult.Bien(pub.Id) : r;
    }

    public async Task<MarketingResult> CancelarPublicacionAsync(Guid publicationId, CancellationToken ct = default)
    {
        _db.ClearTracking();
        if (_tenant.TenantId is not Guid tenantId) { return MarketingResult.Mal("No hay agencia activa."); }
        var (pub, p) = await PublicacionAsync(publicationId, ct);
        if (pub is null || p is null) { return MarketingResult.Mal("La publicacion no existe."); }
        if (pub.Status is not (MarketingPublicationStatus.Programada or MarketingPublicationStatus.Fallida or MarketingPublicationStatus.RequiereRevision))
        {
            return MarketingResult.Mal($"No se puede cancelar una publicacion {MarketingRules.Etiqueta(pub.Status).ToLowerInvariant()}.");
        }
        pub.Status = MarketingPublicationStatus.Cancelada;
        // Si ya salio alguna parte, la pieza si se publico (aunque incompleta).
        if (pub.PartesPublicadas > 0) { p.PublicadoAt ??= pub.UltimoIntentoAtUtc ?? _clock.GetUtcNow(); }
        var otras = await _db.MarketingPublications.AsNoTracking().Where(x => x.PostId == p.Id && x.Id != pub.Id).Select(x => x.Status).ToListAsync(ct);
        p.Status = MarketingRules.EstadoSegunPublicaciones(p.Status, otras.Append(pub.Status), p.PublicadoAt is not null);
        AddEvento(tenantId, p.Id, "cancelada", $"{MarketingRules.Etiqueta(pub.Channel)}: publicacion cancelada.", await NombreActualAsync(ct));
        return await GuardarConConcurrenciaAsync(p.Id, ct);
    }

    public async Task<MarketingResult> ReintentarPublicacionAsync(Guid publicationId, CancellationToken ct = default)
    {
        _db.ClearTracking();
        if (_tenant.TenantId is not Guid tenantId) { return MarketingResult.Mal("No hay agencia activa."); }
        var (pub, p) = await PublicacionAsync(publicationId, ct);
        if (pub is null || p is null) { return MarketingResult.Mal("La publicacion no existe."); }
        if (pub.Status != MarketingPublicationStatus.Fallida) { return MarketingResult.Mal("Solo se reintenta una publicacion fallida."); }
        var ahora = _clock.GetUtcNow();
        var repetida = await AvisoRepetidaAsync(p.Id, pub.Channel, pub.WhatsAppLineId, pub.Id, ahora, await ZonaAsync(p.ClientId, ct), ct);
        if (repetida is not null) { return MarketingResult.Mal(repetida); }
        p.UpdatedAt = ahora;
        pub.Status = MarketingPublicationStatus.Programada;
        pub.ScheduledAtUtc = ahora;
        pub.Error = null;
        AddEvento(tenantId, p.Id, "reintento", $"{MarketingRules.Etiqueta(pub.Channel)}: reintento desde la parte {pub.PartesPublicadas + 1}.",
            await NombreActualAsync(ct));
        return await GuardarConConcurrenciaAsync(p.Id, ct);
    }

    public async Task<IReadOnlyList<MarketingViewerDto>> ListarVistasAsync(Guid publicationId, CancellationToken ct = default)
    {
        var (pub, p) = await PublicacionAsync(publicationId, ct);
        if (pub is null || p is null) { return Array.Empty<MarketingViewerDto>(); }
        var vistas = await _db.MarketingPublicationViews.AsNoTracking().Where(v => v.PublicationId == publicationId)
            .OrderByDescending(v => v.VistoAtUtc).Take(2000).ToListAsync(ct);
        if (vistas.Count == 0) { return Array.Empty<MarketingViewerDto>(); }
        // Nombre desde Contactos y, si no, desde la bandeja. Los chats @lid guardan los digitos del lid como telefono.
        static string Digitos(string jid) => jid.Split('@')[0];
        var digitos = vistas.Select(v => Digitos(v.ViewerJid)).Distinct().ToList();
        var nombres = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in await _db.Contacts.AsNoTracking().Where(c => digitos.Contains(c.Phone)).Select(c => new { c.Phone, c.Name }).ToListAsync(ct))
        {
            if (!string.IsNullOrWhiteSpace(c.Name) && c.Name != c.Phone) { nombres.TryAdd(c.Phone, c.Name); }
        }
        foreach (var c in await _db.Conversations.AsNoTracking().Where(c => c.ContactName != null && digitos.Contains(c.ContactPhone))
            .OrderByDescending(c => c.LastMessageAt).Select(c => new { c.ContactPhone, c.ContactName }).ToListAsync(ct))
        {
            if (!string.IsNullOrWhiteSpace(c.ContactName)) { nombres.TryAdd(c.ContactPhone, c.ContactName); }
        }
        return vistas.Select(v => new MarketingViewerDto(v.ViewerPhone, nombres.GetValueOrDefault(Digitos(v.ViewerJid)), v.VistoAtUtc)).ToList();
    }

    public async Task<IReadOnlyList<MarketingLineOptionDto>> LineasEstadoAsync(CancellationToken ct = default)
        => await _db.WhatsAppLines.AsNoTracking().Where(l => l.Provider == WhatsAppProvider.Evolution)
            .OrderByDescending(l => l.Status == WhatsAppLineStatus.Connected).ThenBy(l => l.InstanceName)
            .Select(l => new MarketingLineOptionDto(l.Id, l.InstanceName, l.PhoneNumber, l.Status == WhatsAppLineStatus.Connected))
            .ToListAsync(ct);

    /// <summary>Publicacion y su pieza, solo si el usuario tiene acceso al Cliente.</summary>
    private async Task<(MarketingPublication?, MarketingPost?)> PublicacionAsync(Guid publicationId, CancellationToken ct)
    {
        var pub = await _db.MarketingPublications.FirstOrDefaultAsync(x => x.Id == publicationId, ct);
        var p = pub is null ? null : await _db.MarketingPosts.FirstOrDefaultAsync(x => x.Id == pub.PostId, ct);
        return p is null || !await PuedeAsync(p.ClientId, ct) ? (null, null) : (pub, p);
    }

    // ============================================ Opciones ============================================

    public async Task<IReadOnlyList<MarketingUserOptionDto>> UsuariosAsync(CancellationToken ct = default)
    {
        var usuarios = await _db.TenantUsers.AsNoTracking()
            .Where(u => u.Status == PlatformUserStatus.Active)
            .Select(u => new { u.Id, Email = u.PlatformUser != null ? u.PlatformUser.Email : null, Nombre = u.PlatformUser != null ? u.PlatformUser.DisplayName : null })
            .ToListAsync(ct);
        return usuarios.Select(u => new MarketingUserOptionDto(u.Id, string.IsNullOrWhiteSpace(u.Nombre) ? (u.Email ?? "usuario") : u.Nombre!))
            .OrderBy(u => u.Nombre, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<TimeZoneInfo> ZonaAsync(Guid clientId, CancellationToken ct = default)
    {
        var tz = await _db.Clients.AsNoTracking().Where(c => c.Id == clientId).Select(c => c.TimeZone).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(tz) && _tenant.TenantId is Guid t)
        {
            tz = await _db.Tenants.AsNoTracking().Where(x => x.Id == t).Select(x => x.TimeZone).FirstOrDefaultAsync(ct);
        }
        return ResolverZona(tz);
    }

    /// <summary>Zona por id IANA o Windows; America/Bogota si no se reconoce.</summary>
    public static TimeZoneInfo ResolverZona(string? id)
    {
        foreach (var candidato in new[] { id, "America/Bogota", "SA Pacific Standard Time" })
        {
            if (string.IsNullOrWhiteSpace(candidato)) { continue; }
            try { return TimeZoneInfo.FindSystemTimeZoneById(candidato); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("COT", TimeSpan.FromHours(-5), "Colombia", "Colombia");
    }

    // ============================================ Internos ============================================

    private HashSet<Guid>? _permitidos;

    /// <summary>Clientes accesibles: Owner/Admin todos los del tenant; Operator solo los asignados.</summary>
    private async Task<HashSet<Guid>> PermitidosAsync(CancellationToken ct)
    {
        if (_permitidos is not null) { return _permitidos; }
        if (_tenant.TenantId is null) { return _permitidos = new HashSet<Guid>(); }
        var usuario = _tenant.UserId is Guid uid
            ? await _db.TenantUsers.AsNoTracking().Where(u => u.PlatformUserId == uid).Select(u => new { u.Id, u.TenantRole }).FirstOrDefaultAsync(ct)
            : null;
        if (usuario is not null && usuario.TenantRole == TenantRole.Operator)
        {
            var asignados = await _db.UserClientLinks.AsNoTracking().Where(l => l.TenantUserId == usuario.Id).Select(l => l.ClientId).ToListAsync(ct);
            return _permitidos = asignados.ToHashSet();
        }
        var todos = await _db.Clients.AsNoTracking().Select(c => c.Id).ToListAsync(ct);
        return _permitidos = todos.ToHashSet();
    }

    private async Task<bool> PuedeAsync(Guid clientId, CancellationToken ct) => (await PermitidosAsync(ct)).Contains(clientId);

    private void AddEvento(Guid tenantId, Guid postId, string tipo, string? detalle, string? actor)
        => _db.MarketingPostEvents.Add(new MarketingPostEvent
        {
            TenantId = tenantId,
            PostId = postId,
            Tipo = Clip(tipo, 40) ?? "evento",
            Detalle = Clip(detalle, 1000),
            ActorNombre = Clip(actor, 150)
        });

    /// <summary>Mensaje si la misma pieza ya sale por ese canal y linea cerca de esa hora; null si se puede publicar.</summary>
    private async Task<string?> AvisoRepetidaAsync(Guid postId, MarketingChannel canal, Guid? lineId, Guid? excepto, DateTimeOffset cuando,
        TimeZoneInfo zona, CancellationToken ct)
    {
        var ahora = _clock.GetUtcNow();
        var activas = await _db.MarketingPublications.AsNoTracking()
            .Where(x => x.PostId == postId && x.Channel == canal && x.WhatsAppLineId == lineId && x.Id != excepto
                && (x.Status == MarketingPublicationStatus.Programada || x.Status == MarketingPublicationStatus.Publicando))
            .Select(x => new { x.Status, x.ScheduledAtUtc }).ToListAsync(ct);
        var otra = activas.FirstOrDefault(x => MarketingRules.Repite(x.Status, x.ScheduledAtUtc, cuando, ahora));
        if (otra is null) { return null; }
        return MarketingRules.EnCamino(otra.Status, otra.ScheduledAtUtc, ahora)
            ? "Esta pieza ya se esta enviando por esa linea. Puede tardar 5 minutos o mas: espera a que diga Publicada."
            : $"Esta pieza ya sale por esa linea el {TimeZoneInfo.ConvertTime(otra.ScheduledAtUtc, zona):yyyy-MM-dd HH:mm}. Cancela esa publicacion o elige otra hora.";
    }

    private async Task<MarketingResult> GuardarConConcurrenciaAsync(Guid id, CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
            return MarketingResult.Bien(id);
        }
        catch (DbUpdateConcurrencyException)
        {
            return MarketingResult.Mal("Otra persona (o la cola de publicacion) cambio esta pieza al mismo tiempo. Recarga e intenta de nuevo.");
        }
    }

    private async Task<string?> NombreActualAsync(CancellationToken ct)
    {
        if (_tenant.UserId is not Guid platformUserId) { return null; }
        var u = await _db.PlatformUsers.AsNoTracking().Where(x => x.Id == platformUserId)
            .Select(x => new { x.Email, x.DisplayName }).FirstOrDefaultAsync(ct);
        return u is null ? null : Clip(string.IsNullOrWhiteSpace(u.DisplayName) ? u.Email : u.DisplayName, 150);
    }

    private static MarketingAssetDto Map(MarketingAsset a, int usos)
        => new(a.Id, a.FileId, a.Kind, a.FileName, a.MimeType, a.SizeBytes, a.Width, a.Height, a.Descripcion, a.Etiquetas,
            a.CampaignId, a.CreatedAt, a.CreatedByName, usos);

    private static bool Contiene(string? s, string t) => s is not null && s.Contains(t, StringComparison.OrdinalIgnoreCase);

    internal static string? Clip(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) { return null; }
        var t = s.Trim();
        return t.Length > max ? t[..max] : t;
    }

    /// <summary>Color hex #RGB o #RRGGBB; null si no es valido.</summary>
    internal static string? ColorValido(string? c)
    {
        if (string.IsNullOrWhiteSpace(c)) { return null; }
        var t = c.Trim();
        if (t[0] != '#' || (t.Length != 4 && t.Length != 7)) { return null; }
        return t.Skip(1).All(Uri.IsHexDigit) ? t.ToUpperInvariant() : null;
    }

    private static string? PrimerColor(string? brandColorsJson)
    {
        if (string.IsNullOrWhiteSpace(brandColorsJson)) { return null; }
        var m = System.Text.RegularExpressions.Regex.Match(brandColorsJson, "#[0-9a-fA-F]{6}");
        return m.Success ? m.Value.ToUpperInvariant() : null;
    }

    private static async Task<byte[]?> LeerTodoAsync(Stream s, long max, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = await s.ReadAsync(buffer, ct)) > 0)
        {
            if (ms.Length + n > max) { return null; }
            ms.Write(buffer, 0, n);
        }
        return ms.ToArray();
    }

    /// <summary>Ancho y alto de PNG, GIF o JPEG leyendo la cabecera; (null, null) si no se reconoce.</summary>
    internal static (int?, int?) Dimensiones(byte[] d)
    {
        try
        {
            if (d.Length >= 24 && d[0] == 0x89 && d[1] == (byte)'P')
            {
                return ((d[16] << 24) | (d[17] << 16) | (d[18] << 8) | d[19], (d[20] << 24) | (d[21] << 16) | (d[22] << 8) | d[23]);
            }
            if (d.Length >= 10 && d[0] == (byte)'G' && d[1] == (byte)'I')
            {
                return (d[6] | (d[7] << 8), d[8] | (d[9] << 8));
            }
            if (d.Length >= 4 && d[0] == 0xFF && d[1] == 0xD8)
            {
                var i = 2;
                while (i + 9 < d.Length)
                {
                    if (d[i] != 0xFF) { i++; continue; }
                    var marker = d[i + 1];
                    var len = (d[i + 2] << 8) | d[i + 3];
                    if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                    {
                        return ((d[i + 7] << 8) | d[i + 8], (d[i + 5] << 8) | d[i + 6]);
                    }
                    i += 2 + len;
                }
            }
        }
        catch (IndexOutOfRangeException) { }
        return (null, null);
    }
}
