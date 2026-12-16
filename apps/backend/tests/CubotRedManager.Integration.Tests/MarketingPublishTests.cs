using CubotRedManager.Application.Abstractions;
using CubotRedManager.Application.Marketing;
using CubotRedManager.Domain.Entities;
using CubotRedManager.Domain.Enums;
using CubotRedManager.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace CubotRedManager.Integration.Tests;

/// <summary>Cola de publicacion del Estudio y conteo de vistas de estados (ADR 0005) contra Postgres real.</summary>
public class MarketingPublishTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine").WithDatabase("cubot_redmanager_test").WithUsername("test").WithPassword("test").Build();

    private readonly TestTenantProvider _tenant = new();
    private readonly Ctx _ctx;
    private readonly Canal _canal = new();
    private readonly Guid _agencia = Guid.CreateVersion7();
    private readonly Guid _otraAgencia = Guid.CreateVersion7();
    private readonly Client _cliente;
    private readonly WhatsAppLine _linea;

    public MarketingPublishTests()
    {
        _ctx = new Ctx(_tenant);
        _cliente = new Client { TenantId = _agencia, Name = "Cafe del Norte" };
        _linea = new WhatsAppLine { TenantId = _agencia, InstanceName = "Principal", Status = WhatsAppLineStatus.Connected };
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var db = Db();
        await db.Database.EnsureCreatedAsync();
        db.Tenants.AddRange(new Tenant { Id = _agencia, Name = "A" }, new Tenant { Id = _otraAgencia, Name = "B" });
        await db.SaveChangesAsync();
        db.Clients.Add(_cliente);
        db.WhatsAppLines.Add(_linea);
        await db.SaveChangesAsync();
        _tenant.CurrentTenantId = _agencia;
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    private CubotRedManagerDbContext Db() => new(new DbContextOptionsBuilder<CubotRedManagerDbContext>()
        .UseNpgsql(_postgres.GetConnectionString()).UseSnakeCaseNamingConvention().Options, _tenant);

    private MarketingService Estudio(CubotRedManagerDbContext db) => new(db, _ctx, TimeProvider.System);
    private MarketingPublishService Cola(CubotRedManagerDbContext db) => new(db, _ctx, [_canal], TimeProvider.System);
    private MarketingStatusViewRecorder Vistas(CubotRedManagerDbContext db) => new(db, _ctx, TimeProvider.System);

    /// <summary>Pieza en Listo con dos imagenes.</summary>
    private async Task<Guid> PiezaAsync()
    {
        await using var db = Db();
        var svc = Estudio(db);
        var medios = new List<Guid>();
        foreach (var n in new[] { "uno.png", "dos.png" })
        {
            var r = await svc.SubirMedioAsync(_cliente.Id, new MemoryStream([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1]), n, null);
            r.Ok.Should().BeTrue(r.Error);
            medios.Add(r.Id!.Value);
        }
        var p = await svc.GuardarPiezaAsync(new GuardarPiezaRequest(null, _cliente.Id, null, "Promo", "Hola", "cafe", null, null, null, null, null,
            medios, MarketingPostStatus.Listo));
        p.Ok.Should().BeTrue(p.Error);
        return p.Id!.Value;
    }

    private async Task<Guid> ProgramarAsync(Guid pieza)
    {
        await using var db = Db();
        var r = await Estudio(db).ProgramarAsync(new(pieza, MarketingChannel.WhatsAppEstado, _linea.Id, null));
        r.Ok.Should().BeTrue(r.Error);
        return r.Id!.Value;
    }

    private async Task<int> CorrerColaAsync()
    {
        await using var db = Db();
        return await Cola(db).PublishDueForTenantAsync();
    }

    private async Task<MarketingPostDetailDto> DetalleAsync(Guid pieza)
    {
        await using var db = Db();
        return (await Estudio(db).DetalleAsync(pieza))!;
    }

    [Fact]
    public async Task Publica_CuentaCadaPersonaUnaVez_YAislaElTenant()
    {
        var pieza = await PiezaAsync();
        var pub = await ProgramarAsync(pieza);
        (await DetalleAsync(pieza)).Status.Should().Be(MarketingPostStatus.Programado);

        _tenant.CurrentTenantId = null;
        await using (var db = Db()) { (await Cola(db).FindTenantsWithDueAsync()).Should().Equal(_agencia); }
        _tenant.CurrentTenantId = _agencia;

        (await CorrerColaAsync()).Should().Be(1);
        (await CorrerColaAsync()).Should().Be(0, "lo publicado no vuelve a salir");
        _canal.Enviados.Should().Equal("uno.png", "dos.png");
        _canal.Tokens.Should().OnlyContain(t => t != Guid.Empty).And.OnlyHaveUniqueItems();

        async Task<StatusViewOutcome> Ver(string id, string jid, Guid? linea = null)
        {
            await using var db = Db();
            return await Vistas(db).RegistrarAsync(linea ?? _linea.Id, id, jid, DateTimeOffset.UtcNow);
        }
        (await Ver("ID1", "573001112233@s.whatsapp.net")).Should().Be(StatusViewOutcome.Registrada);
        (await Ver("ID2", "573001112233:5@s.whatsapp.net")).Should().Be(StatusViewOutcome.Duplicada, "es la misma persona en otra parte");
        (await Ver("ID2", "143890195693574@lid")).Should().Be(StatusViewOutcome.Registrada);
        (await Ver("ID", "573009998877@s.whatsapp.net")).Should().Be(StatusViewOutcome.SinPublicacion, "un id parcial no cuenta");
        (await Ver("ID1", "573009998877@s.whatsapp.net", Guid.NewGuid())).Should().Be(StatusViewOutcome.SinPublicacion);
        _tenant.CurrentTenantId = _otraAgencia;
        (await Ver("ID1", "573009998877@s.whatsapp.net")).Should().Be(StatusViewOutcome.SinPublicacion, "otra agencia no ve la publicacion");
        _tenant.CurrentTenantId = _agencia;

        var d = await DetalleAsync(pieza);
        d.Status.Should().Be(MarketingPostStatus.Publicado);
        d.Publicaciones.Single().Should().Match<MarketingPublicationDto>(x => x.Vistas == 2 && x.PartesPublicadas == 2
            && x.Status == MarketingPublicationStatus.Publicada && x.CuentaNombre == "Principal");

        await using var db2 = Db();
        db2.Contacts.Add(new Contact { TenantId = _agencia, Name = "Laura", Phone = "573001112233" });
        await db2.SaveChangesAsync();
        (await Estudio(db2).ListarVistasAsync(pub)).Select(v => (v.Nombre, v.Telefono))
            .Should().BeEquivalentTo(new (string?, string?)[] { ("Laura", "573001112233"), (null, null) });
        (await Estudio(db2).ListarPublicacionesAsync(_cliente.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task SiFallaUnaParte_ElReintentoSigueDondeQuedo()
    {
        var pieza = await PiezaAsync();
        var pub = await ProgramarAsync(pieza);
        _canal.FallarEn = "dos.png";
        await CorrerColaAsync();
        var d = await DetalleAsync(pieza);
        d.Status.Should().Be(MarketingPostStatus.Programado);
        d.Publicaciones.Single().Should().Match<MarketingPublicationDto>(x => x.Status == MarketingPublicationStatus.Fallida && x.PartesPublicadas == 1 && x.Error != null);

        _canal.FallarEn = null;
        await using (var db = Db()) { (await Estudio(db).ReintentarPublicacionAsync(pub)).Ok.Should().BeTrue(); }
        await CorrerColaAsync();
        _canal.Enviados.Should().Equal("uno.png", "dos.png");
        (await DetalleAsync(pieza)).Status.Should().Be(MarketingPostStatus.Publicado);
    }

    [Fact]
    public async Task SiEditanLaPiezaMientrasSale_ElResultadoNoSePierde()
    {
        var pieza = await PiezaAsync();
        await ProgramarAsync(pieza);
        _canal.AlEnviar = async () =>
        {
            await using var db = Db();
            var p = await db.MarketingPosts.SingleAsync(x => x.Id == pieza);
            p.Titulo = "Promo editada";
            await db.SaveChangesAsync();
        };
        await CorrerColaAsync();
        var d = await DetalleAsync(pieza);
        (d.Titulo, d.Status).Should().Be(("Promo editada", MarketingPostStatus.Publicado));
    }

    [Fact]
    public async Task Cancelar_DevuelveAListo_YNoPublica()
    {
        var pieza = await PiezaAsync();
        var pub = await ProgramarAsync(pieza);
        await using (var db = Db()) { (await Estudio(db).CancelarPublicacionAsync(pub)).Ok.Should().BeTrue(); }
        (await CorrerColaAsync()).Should().Be(0);
        _canal.Enviados.Should().BeEmpty();
        (await DetalleAsync(pieza)).Status.Should().Be(MarketingPostStatus.Listo);
    }

    [Fact]
    public async Task Colgada_PasaAFallida_SinReintentarSola()
    {
        var pieza = await PiezaAsync();
        var pub = await ProgramarAsync(pieza);
        await using (var db = Db())
        {
            var x = await db.MarketingPublications.SingleAsync(p => p.Id == pub);
            x.Status = MarketingPublicationStatus.Publicando;
            x.UltimoIntentoAtUtc = DateTimeOffset.UtcNow.AddHours(-1);
            await db.SaveChangesAsync();
        }
        await CorrerColaAsync();
        await CorrerColaAsync();
        _canal.Enviados.Should().BeEmpty();
        (await DetalleAsync(pieza)).Publicaciones.Single().Status.Should().Be(MarketingPublicationStatus.Fallida);
    }

    [Fact]
    public async Task MientrasSeEnvia_NoSePublicaOtraVez()
    {
        var pieza = await PiezaAsync();
        var otraLinea = new WhatsAppLine { TenantId = _agencia, InstanceName = "Segunda", Status = WhatsAppLineStatus.Connected };
        await using (var db = Db()) { db.WhatsAppLines.Add(otraLinea); await db.SaveChangesAsync(); }
        async Task<MarketingResult> Publicar(Guid linea, DateTime? cuando = null)
        {
            await using var db = Db();
            return await Estudio(db).ProgramarAsync(new(pieza, MarketingChannel.WhatsAppEstado, linea, cuando));
        }

        var pub = await ProgramarAsync(pieza);
        var enCola = await Publicar(_linea.Id);
        enCola.Ok.Should().BeFalse();
        enCola.Error.Should().Contain("ya se esta enviando");

        MarketingResult? durante = null;
        _canal.AlEnviar = async () => durante ??= await Publicar(_linea.Id);
        await CorrerColaAsync();
        durante!.Ok.Should().BeFalse();
        _canal.Enviados.Should().Equal("uno.png", "dos.png");

        // Terminado el envio se puede repetir a proposito; otra linea u otro dia nunca estuvieron bloqueados.
        (await Publicar(_linea.Id)).Ok.Should().BeTrue();
        (await Publicar(otraLinea.Id)).Ok.Should().BeTrue();
        var manana = DateTime.UtcNow.AddDays(1);
        (await Publicar(_linea.Id, manana)).Ok.Should().BeTrue();
        (await Publicar(_linea.Id, manana.AddMinutes(5))).Error.Should().Contain("ya sale por esa linea");

        // Reintentar una fallida tampoco duplica lo que ya va en camino.
        await using (var db = Db())
        {
            (await db.MarketingPublications.SingleAsync(x => x.Id == pub)).Status = MarketingPublicationStatus.Fallida;
            await db.SaveChangesAsync();
        }
        await using (var db = Db()) { (await Estudio(db).ReintentarPublicacionAsync(pub)).Error.Should().Contain("ya se esta enviando"); }
    }

    [Fact]
    public async Task DosPestanasALaVez_SoloUnaPublica()
    {
        var pieza = await PiezaAsync();
        for (var i = 0; i < 5; i++)
        {
            await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
            {
                await using var db = Db();
                return await Estudio(db).ProgramarAsync(new(pieza, MarketingChannel.WhatsAppEstado, _linea.Id, null));
            }));
            (await DetalleAsync(pieza)).Publicaciones.Count(x => x.Status == MarketingPublicationStatus.Programada).Should().Be(1);
            await CorrerColaAsync(); // deja la pieza en Publicado para la vuelta siguiente
        }
    }

    [Fact]
    public async Task OperadorSinElClienteAsignado_NoProgramaNiVe()
    {
        var pieza = await PiezaAsync();
        var pub = await ProgramarAsync(pieza);
        await using var db = Db();
        var user = new PlatformUser { Email = "op@agencia.test", DisplayName = "Op", PasswordHash = "x" };
        db.PlatformUsers.Add(user);
        db.TenantUsers.Add(new TenantUser { TenantId = _agencia, PlatformUserId = user.Id, TenantRole = TenantRole.Operator });
        await db.SaveChangesAsync();
        _ctx.UserId = user.Id;
        (await Estudio(db).ProgramarAsync(new(pieza, MarketingChannel.WhatsAppEstado, _linea.Id, null))).Ok.Should().BeFalse();
        (await Estudio(db).CancelarPublicacionAsync(pub)).Ok.Should().BeFalse();
        (await Estudio(db).ListarPublicacionesAsync(_cliente.Id)).Should().BeEmpty();
        (await Estudio(db).ListarVistasAsync(pub)).Should().BeEmpty();
    }

    private sealed class Ctx(TestTenantProvider p) : ITenantContext
    {
        public Guid? TenantId => p.CurrentTenantId;
        public Guid? UserId { get; set; }
    }

    /// <summary>Canal de prueba: registra lo enviado y devuelve ID1, ID2...</summary>
    private sealed class Canal : IMarketingChannelPublisher
    {
        public MarketingChannel Channel => MarketingChannel.WhatsAppEstado;
        public List<string> Enviados { get; } = [];
        public List<Guid> Tokens { get; } = [];
        public string? FallarEn { get; set; }
        public Func<Task>? AlEnviar { get; set; }

        public async Task<MarketingPublishResult> PublishAsync(MarketingPublishRequest r, CancellationToken ct = default)
        {
            var n = r.PartesYaPublicadas;
            foreach (var m in r.Medios.Skip(n))
            {
                if (m.FileName == FallarEn) { return new(false, n, "fallo de prueba"); }
                Enviados.Add(m.FileName);
                Tokens.Add(m.PublicToken);
                if (AlEnviar is not null) { await AlEnviar(); }
                await r.AlPublicarParte(++n, "ID" + n);
            }
            return new(true, n, null);
        }
    }
}
