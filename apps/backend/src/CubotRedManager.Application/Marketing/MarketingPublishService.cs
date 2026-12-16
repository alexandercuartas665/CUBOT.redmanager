using CubotRedManager.Application.Abstractions;
using CubotRedManager.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CubotRedManager.Application.Marketing;

/// <summary>
/// Cola de publicacion del Estudio de contenido (ADR 0005). El worker barre cada minuto los tenants con algo vencido.
///
/// Garantias:
/// - Una publicacion se "toma" (Programada -> Publicando) con concurrencia optimista antes de llamar al canal: dos
///   ciclos no publican lo mismo.
/// - Con varios medios, cada parte que sale se guarda de inmediato con su id: el reintento sigue donde quedo y las
///   vistas que llegan mientras sale el resto ya se cuentan.
/// - Una publicacion colgada en Publicando (reinicio del servidor) pasa a Fallida y NO se reintenta sola: la persona
///   revisa el canal y decide, para no duplicar.
/// </summary>
public sealed class MarketingPublishService : IMarketingPublishService
{
    /// <summary>Mayor que el peor caso entre dos guardados (un estado puede tardar 10 min mas la preparacion).</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(45);
    private const int BatchCap = 10;

    private readonly IApplicationDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IEnumerable<IMarketingChannelPublisher> _publishers;
    private readonly TimeProvider _clock;

    public MarketingPublishService(IApplicationDbContext db, ITenantContext tenant,
        IEnumerable<IMarketingChannelPublisher> publishers, TimeProvider clock)
    {
        _db = db;
        _tenant = tenant;
        _publishers = publishers;
        _clock = clock;
    }

    public async Task<IReadOnlyList<Guid>> FindTenantsWithDueAsync(CancellationToken ct = default)
    {
        // Barrido de plataforma: solo ids de tenant; el trabajo corre despues con el tenant fijado.
        var now = _clock.GetUtcNow();
        var stale = now - StaleAfter;
        return await _db.MarketingPublications.IgnoreQueryFilters().AsNoTracking()
            .Where(x => (x.Status == MarketingPublicationStatus.Programada && x.ScheduledAtUtc <= now)
                || (x.Status == MarketingPublicationStatus.Publicando && x.UltimoIntentoAtUtc < stale))
            .Select(x => x.TenantId).Distinct().ToListAsync(ct);
    }

    public async Task<int> PublishDueForTenantAsync(CancellationToken ct = default)
    {
        if (_tenant.TenantId is not Guid tenantId) { return 0; }
        var now = _clock.GetUtcNow();
        var stale = now - StaleAfter;
        var procesadas = 0;

        var colgadas = await _db.MarketingPublications.AsNoTracking()
            .Where(x => x.Status == MarketingPublicationStatus.Publicando && x.UltimoIntentoAtUtc < stale).Select(x => x.Id).ToListAsync(ct);
        foreach (var id in colgadas)
        {
            await TerminarAsync(tenantId, id, ok: false, "Se interrumpio la publicacion (reinicio del servidor). Revisa el canal antes de reintentar.", ct);
            procesadas++;
        }

        var vencidas = await _db.MarketingPublications.AsNoTracking()
            .Where(x => x.Status == MarketingPublicationStatus.Programada && x.ScheduledAtUtc <= now)
            .OrderBy(x => x.ScheduledAtUtc).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => x.Id).Take(BatchCap).ToListAsync(ct);
        foreach (var id in vencidas)
        {
            if (ct.IsCancellationRequested) { break; }
            if (await ProcesarAsync(tenantId, id, ct)) { procesadas++; }
        }
        return procesadas;
    }

    private async Task<bool> ProcesarAsync(Guid tenantId, Guid publicationId, CancellationToken ct)
    {
        _db.ClearTracking();
        var pub = await _db.MarketingPublications.FirstOrDefaultAsync(x => x.Id == publicationId, ct);
        if (pub is null || pub.Status != MarketingPublicationStatus.Programada) { return false; }

        pub.Status = MarketingPublicationStatus.Publicando;
        pub.Intentos++;
        pub.UltimoIntentoAtUtc = _clock.GetUtcNow();
        try { await _db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return false; } // otro ciclo la tomo o alguien la cancelo

        var post = await _db.MarketingPosts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pub.PostId, ct);
        if (post is null)
        {
            pub.Status = MarketingPublicationStatus.Cancelada;
            pub.Error = "La pieza fue eliminada.";
            await _db.SaveChangesAsync(CancellationToken.None);
            return true;
        }

        var medios = await MediosDeAsync(_db, post.Id, ct);
        var texto = MarketingRules.ComponerTexto(pub.TextoCanal ?? post.Texto, post.Hashtags, post.Enlace);
        var error = MarketingRules.ValidarParaCanal(pub.Channel, pub.Formato, texto, medios);
        var publisher = _publishers.FirstOrDefault(p => p.Channel == pub.Channel);
        if (error is null && publisher is null) { error = $"{MarketingRules.Etiqueta(pub.Channel)} aun no tiene publicador."; }

        MarketingPublishResult result;
        if (error is not null)
        {
            result = new(false, pub.PartesPublicadas, error);
        }
        else
        {
            // Sin el token del apagado: la parte ya salio y hay que dejarla registrada.
            async Task AlPublicarParte(int partes, string? externalId)
            {
                pub.PartesPublicadas = partes;
                pub.UltimoIntentoAtUtc = _clock.GetUtcNow();
                if (!string.IsNullOrWhiteSpace(externalId))
                {
                    pub.ExternalIds = string.IsNullOrEmpty(pub.ExternalIds) ? externalId : $"{pub.ExternalIds},{externalId}";
                }
                await _db.SaveChangesAsync(CancellationToken.None);
            }

            try
            {
                result = await publisher!.PublishAsync(new MarketingPublishRequest(pub.Channel, pub.WhatsAppLineId, texto,
                    post.ColorFondo, medios, pub.PartesPublicadas, AlPublicarParte), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw; // apagado: queda en Publicando y el barrido la marca Fallida
            }
            catch (Exception ex)
            {
                result = new(false, pub.PartesPublicadas, "Error inesperado del canal: " + ex.Message);
            }
        }
        await TerminarAsync(tenantId, pub.Id, result.Ok, result.Error, CancellationToken.None);
        return true;
    }

    /// <summary>Guarda el resultado, recalcula el estado de la pieza y deja bitacora. Si alguien edito la pieza en
    /// paralelo se relee y reintenta: el resultado de una publicacion no se pierde.</summary>
    private async Task TerminarAsync(Guid tenantId, Guid publicationId, bool ok, string? error, CancellationToken ct)
    {
        for (var intento = 1; ; intento++)
        {
            _db.ClearTracking();
            var pub = await _db.MarketingPublications.FirstAsync(x => x.Id == publicationId, ct);
            var canal = MarketingRules.Etiqueta(pub.Channel);
            pub.Status = ok ? MarketingPublicationStatus.Publicada : MarketingPublicationStatus.Fallida;
            pub.Error = ok ? null : MarketingService.Clip(error ?? "El canal no publico la pieza.", 1000);
            if (ok) { pub.PublicadaAtUtc = _clock.GetUtcNow(); }

            var post = await _db.MarketingPosts.FirstOrDefaultAsync(x => x.Id == pub.PostId, ct);
            if (post is not null)
            {
                var otras = await _db.MarketingPublications.AsNoTracking().Where(x => x.PostId == post.Id && x.Id != pub.Id)
                    .Select(x => x.Status).ToListAsync(ct);
                var nuevo = MarketingRules.EstadoSegunPublicaciones(post.Status, otras.Append(pub.Status), post.PublicadoAt is not null);
                if (ok) { post.PublicadoAt ??= _clock.GetUtcNow(); }
                post.Status = nuevo;
                _db.MarketingPostEvents.Add(new MarketingPostEvent
                {
                    TenantId = tenantId,
                    PostId = post.Id,
                    Tipo = ok ? "publicada" : "fallo",
                    Detalle = MarketingService.Clip(ok ? $"{canal}: publicada ({Math.Max(1, pub.PartesPublicadas)} parte(s))." : $"{canal}: {pub.Error}", 1000),
                    ActorNombre = "Cola de publicacion"
                });
            }
            try
            {
                await _db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateConcurrencyException) when (intento < 4) { }
        }
    }

    /// <summary>Medios de la pieza en orden, con el token publico de su archivo. Incluye los que se quitaron de la
    /// biblioteca despues de publicar: la pieza sale completa o no sale.</summary>
    internal static Task<List<MarketingPublishItem>> MediosDeAsync(IApplicationDbContext db, Guid postId, CancellationToken ct)
        => (from pa in db.MarketingPostAssets.AsNoTracking()
            join a in db.MarketingAssets.IgnoreQueryFilters().AsNoTracking() on pa.AssetId equals a.Id
            join f in db.MarketingMediaFiles.AsNoTracking() on a.FileId equals f.Id
            where pa.PostId == postId && a.TenantId == pa.TenantId && f.TenantId == pa.TenantId
            orderby pa.Orden
            select new MarketingPublishItem(a.Kind, a.FileId, a.FileName, a.MimeType, a.SizeBytes, f.PublicToken)).ToListAsync(ct);
}
