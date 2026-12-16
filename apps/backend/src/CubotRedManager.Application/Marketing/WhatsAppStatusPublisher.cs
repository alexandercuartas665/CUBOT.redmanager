using CubotRedManager.Application.Tenancy;
using CubotRedManager.Domain.Entities;

namespace CubotRedManager.Application.Marketing;

/// <summary>
/// Publica una pieza como ESTADO de WhatsApp desde una linea Evolution. Solo texto: un estado con color de fondo.
/// Con medios: cada imagen o video sale como un estado aparte, en orden, y el texto va como pie del primero.
/// </summary>
public sealed class WhatsAppStatusPublisher : IMarketingChannelPublisher
{
    private readonly IWhatsAppConnectorService _connector;

    public WhatsAppStatusPublisher(IWhatsAppConnectorService connector) => _connector = connector;

    public MarketingChannel Channel => MarketingChannel.WhatsAppEstado;

    public async Task<MarketingPublishResult> PublishAsync(MarketingPublishRequest request, CancellationToken ct = default)
    {
        var partes = request.PartesYaPublicadas;
        if (request.WhatsAppLineId is not Guid lineId) { return new(false, partes, "La publicacion no tiene linea de WhatsApp."); }
        if (partes >= Math.Max(1, request.Medios.Count)) { return new(true, partes, null); }

        var sesion = await _connector.PrepareStatusAsync(lineId, ct);
        if (!sesion.Ok) { return new(false, partes, sesion.Error); }

        if (request.Medios.Count == 0)
        {
            var r = await _connector.SendStatusAsync(lineId, "text", request.Texto, null, request.ColorFondo, sesion.Audience, ct);
            if (!r.Ok) { return new(false, partes, r.Error); }
            await request.AlPublicarParte(1, r.MessageId);
            return new(true, 1, null);
        }

        for (var i = partes; i < request.Medios.Count; i++)
        {
            var m = request.Medios[i];
            var (url, urlError) = UrlPublica(sesion.PublicBaseUrl, m);
            if (urlError is not null) { return new(false, partes, urlError); }
            var r = await _connector.SendStatusAsync(lineId, m.Kind == MarketingAssetKind.Video ? "video" : "image", url!,
                i == 0 ? request.Texto : null, request.ColorFondo, sesion.Audience, ct);
            if (!r.Ok)
            {
                return new(false, partes, request.Medios.Count == 1 ? r.Error : $"Parte {i + 1} de {request.Medios.Count} ({m.FileName}): {r.Error}");
            }
            partes++;
            await request.AlPublicarParte(partes, r.MessageId);
        }
        return new(true, partes, null);
    }

    /// <summary>URL https publica del medio: Evolution la descarga desde internet.</summary>
    public static (string? Url, string? Error) UrlPublica(string? baseUrl, MarketingPublishItem m)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var b) || b.Scheme != Uri.UriSchemeHttps || b.IsLoopback)
        {
            return (null, "Falta la URL publica https del sistema (Administracion, Servidor Evolution, Webhook): Evolution la necesita para descargar los medios.");
        }
        return (baseUrl!.TrimEnd('/') + MarketingMedia.PublicPath(m.PublicToken, m.FileName), null);
    }
}
