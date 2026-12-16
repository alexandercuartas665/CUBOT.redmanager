using CubotRedManager.Application.Abstractions;
using CubotRedManager.Application.Marketing;

namespace CubotRedManager.Web.BackgroundJobs;

/// <summary>
/// Cola de publicacion del Estudio de contenido (ADR 0005). Cada minuto busca los tenants con publicaciones vencidas y
/// publica lo de cada uno en su propio scope con el tenant fijado, asi el filtro global de EF lo aisla.
/// </summary>
public sealed class MarketingPublishWorker : BackgroundService
{
    private static readonly TimeSpan Period = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MarketingPublishWorker> _logger;

    public MarketingPublishWorker(IServiceScopeFactory scopeFactory, ILogger<MarketingPublishWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Deja terminar el arranque y las migraciones.
        try { await Task.Delay(TimeSpan.FromSeconds(25), stoppingToken); }
        catch (OperationCanceledException) { return; }
        _logger.LogInformation("MarketingPublishWorker arrancado; barrido cada {Period}.", Period);

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunCycleAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { _logger.LogError(ex, "Fallo el ciclo de publicacion del Estudio."); }

            try { await Task.Delay(Period, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task RunCycleAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> tenants;
        using (var scope = _scopeFactory.CreateScope())
        {
            tenants = await scope.ServiceProvider.GetRequiredService<IMarketingPublishService>().FindTenantsWithDueAsync(ct);
        }
        foreach (var tenantId in tenants)
        {
            if (ct.IsCancellationRequested) { return; }
            try
            {
                using var scope = _scopeFactory.CreateScope();
                scope.ServiceProvider.GetRequiredService<IAmbientTenantOverride>().Set(tenantId, null);
                var n = await scope.ServiceProvider.GetRequiredService<IMarketingPublishService>().PublishDueForTenantAsync(ct);
                if (n > 0) { _logger.LogInformation("Estudio: {Count} publicacion(es) procesada(s) del tenant {Tenant}.", n, tenantId); }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "Fallo la publicacion del Estudio en el tenant {Tenant}.", tenantId);
            }
        }
    }
}
