using CubotRedManager.Application.Abstractions;
using CubotRedManager.Application.Tenancy;
using CubotRedManager.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CubotRedManager.Application.Marketing;

public enum StatusViewOutcome
{
    /// <summary>Persona nueva contada para la publicacion.</summary>
    Registrada = 1,
    /// <summary>Esa persona ya estaba contada (otra parte del mismo estado o acuse repetido).</summary>
    Duplicada,
    /// <summary>El id no es de ninguna publicacion reciente de la linea (estado publicado fuera del Estudio).</summary>
    SinPublicacion,
    SinTenant
}

/// <summary>Registra quien vio un estado de WhatsApp publicado desde el Estudio.</summary>
public interface IMarketingStatusViewRecorder
{
    /// <summary>Requiere el tenant activo (lo fija el webhook).</summary>
    Task<StatusViewOutcome> RegistrarAsync(Guid lineId, string messageId, string viewerJid, DateTimeOffset? vistoAtUtc, CancellationToken ct = default);
}

public sealed class MarketingStatusViewRecorder : IMarketingStatusViewRecorder
{
    /// <summary>Un estado vive 24 h; se deja margen para acuses tardios.</summary>
    private static readonly TimeSpan Ventana = TimeSpan.FromDays(3);

    private readonly IApplicationDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly TimeProvider _clock;

    public MarketingStatusViewRecorder(IApplicationDbContext db, ITenantContext tenant, TimeProvider clock)
    {
        _db = db;
        _tenant = tenant;
        _clock = clock;
    }

    public async Task<StatusViewOutcome> RegistrarAsync(Guid lineId, string messageId, string viewerJid, DateTimeOffset? vistoAtUtc, CancellationToken ct = default)
    {
        if (_tenant.TenantId is not Guid tenantId) { return StatusViewOutcome.SinTenant; }
        messageId = (messageId ?? string.Empty).Trim();
        if (messageId.Length is 0 or > 100 || WhatsAppJid.NormalizePerson(viewerJid) is not { } viewer) { return StatusViewOutcome.SinPublicacion; }

        // Prefiltro en BD y verificacion exacta en memoria: ExternalIds es "id1,id2,...".
        var now = _clock.GetUtcNow();
        var desde = now - Ventana;
        var candidatas = await _db.MarketingPublications.AsNoTracking()
            .Where(p => p.WhatsAppLineId == lineId && p.Channel == MarketingChannel.WhatsAppEstado
                && p.UltimoIntentoAtUtc >= desde && p.ExternalIds != null && p.ExternalIds.Contains(messageId))
            .Select(p => new { p.Id, p.ExternalIds })
            .ToListAsync(ct);
        var pub = candidatas.FirstOrDefault(p => p.ExternalIds!.Split(',').Contains(messageId, StringComparer.Ordinal));
        if (pub is null) { return StatusViewOutcome.SinPublicacion; }

        if (await _db.MarketingPublicationViews.AnyAsync(v => v.PublicationId == pub.Id && v.ViewerJid == viewer, ct))
        {
            return StatusViewOutcome.Duplicada;
        }
        _db.MarketingPublicationViews.Add(new MarketingPublicationView
        {
            TenantId = tenantId,
            PublicationId = pub.Id,
            ExternalMessageId = messageId,
            ViewerJid = viewer,
            ViewerPhone = WhatsAppJid.Phone(viewer),
            VistoAtUtc = vistoAtUtc is DateTimeOffset at && at <= now.AddMinutes(5) ? at : now
        });
        try
        {
            await _db.SaveChangesAsync(ct);
            return StatusViewOutcome.Registrada;
        }
        catch (DbUpdateException)
        {
            // Dos partes del mismo estado vistas a la vez: el indice unico deja una sola fila. Si no fue eso, se propaga.
            _db.ClearTracking();
            if (await _db.MarketingPublicationViews.AnyAsync(v => v.PublicationId == pub.Id && v.ViewerJid == viewer, ct))
            {
                return StatusViewOutcome.Duplicada;
            }
            throw;
        }
    }
}
