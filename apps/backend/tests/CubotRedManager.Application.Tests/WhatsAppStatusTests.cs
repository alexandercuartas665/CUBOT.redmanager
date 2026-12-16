using System.Text.Json;
using CubotRedManager.Application.Admin;
using CubotRedManager.Application.Marketing;
using CubotRedManager.Application.Tenancy;
using CubotRedManager.Domain.Entities;

namespace CubotRedManager.Application.Tests;

/// <summary>Estados de WhatsApp (ADR 0005): cuerpo de sendStatus, audiencia, vistas del webhook y URL de medios.</summary>
public class WhatsAppStatusTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Line = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly string Instance = $"cubot_{Tenant:N}_{Line:N}";

    private static ParsedStatusView? Parse(object data, string ev = "messages.update", string? instance = null)
        => EvolutionWebhookParser.ParseStatusView(JsonSerializer.SerializeToElement(new { @event = ev, instance = instance ?? Instance, data }));

    [Fact]
    public void Payload_ParaTodos_OmiteLaLista_YCaptionNuncaEsNull()
    {
        var p = EvolutionStatusPayload.Build("image", "https://x/mk/a.jpg", null, null, null);
        Assert.Equal(true, p["allContacts"]);
        Assert.False(p.ContainsKey("statusJidList"));
        Assert.Equal(string.Empty, p["caption"]);
        Assert.False(EvolutionStatusPayload.Build("text", "hola", null, "#112233", []).ContainsKey("statusJidList"));
    }

    [Fact]
    public void Payload_ConAudiencia_NoPideTodosLosContactos()
    {
        var p = EvolutionStatusPayload.Build("text", "hola", null, "#112233", ["573001112233@s.whatsapp.net"]);
        Assert.Equal(false, p["allContacts"]);
        Assert.Single((IReadOnlyList<string>)p["statusJidList"]);
        Assert.Equal("#112233", p["backgroundColor"]);
    }

    [Theory]
    [InlineData("""{"key":{"id":"3EB0AA"}}""", "3EB0AA")]
    [InlineData("""{"status":"PENDING"}""", null)]
    [InlineData("<html>", null)]
    [InlineData("", null)]
    public void LeeElIdDelEstado(string json, string? esperado) => Assert.Equal(esperado, EvolutionStatusPayload.ReadMessageId(json));

    [Fact]
    public void Audiencia_PropioPrimero_SinGruposNiRepetidos()
    {
        var lista = WhatsAppJid.BuildStatusAudience(
            ["573001112233:4@s.whatsapp.net", "573001112233@s.whatsapp.net", "1203630@g.us", "status@broadcast", "13135550002@bot", "143890195693574@lid", null],
            "573188678522:12@s.whatsapp.net");
        Assert.Equal(["573188678522@s.whatsapp.net", "573001112233@s.whatsapp.net", "143890195693574@lid"], lista);
    }

    [Fact]
    public void Vista_FormatoDelParche()
    {
        var v = Parse(new { keyId = "3EB0AA", remoteJid = "status@broadcast", fromMe = true, participant = "573001112233:7@s.whatsapp.net", status = "READ", readTimestamp = 1764763200, statusView = true });
        Assert.NotNull(v);
        Assert.Equal((Tenant, Line, "3EB0AA", "573001112233@s.whatsapp.net"), (v.TenantId, v.LineId, v.MessageId, v.ViewerJid));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1764763200), v.ViewedAt);
    }

    [Fact]
    public void Vista_EnMilisegundosYEnArreglo()
        => Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1764763200),
            Parse(new[] { new { keyId = "A", remoteJid = "status@broadcast", participant = "143890195693574@lid", readTimestamp = "1764763200000" } }, "MESSAGES_UPDATE")!.ViewedAt);

    [Fact]
    public void NoEsVista_SiEsEntrega_OtroChat_OtroEventoOInstanciaAjena()
    {
        const string persona = "573001112233@s.whatsapp.net";
        Assert.Null(Parse(new { keyId = "A", remoteJid = "status@broadcast", participant = persona, status = "DELIVERY_ACK" }));
        Assert.Null(Parse(new { keyId = "A", remoteJid = persona, participant = persona, status = "READ" }));
        Assert.Null(Parse(new { keyId = "A", remoteJid = "status@broadcast", status = "READ" }));
        Assert.Null(Parse(new { keyId = "A", remoteJid = "status@broadcast", participant = persona, status = "READ" }, "messages.upsert"));
        Assert.Null(Parse(new { keyId = "A", remoteJid = "status@broadcast", participant = persona, status = "READ" }, instance: "otra"));
    }

    [Fact]
    public void UnAcuseNoSeIngestaComoMensaje()
    {
        var root = JsonSerializer.SerializeToElement(new { @event = "messages.update", instance = Instance, data = new { keyId = "A", remoteJid = "status@broadcast" } });
        Assert.True(EvolutionWebhookParser.IsMessagesUpdate(root));
        Assert.Null(EvolutionWebhookParser.Parse(root));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://red.cubot.com.co")]
    [InlineData("https://localhost:5001")]
    public void UrlDelMedio_DebeSerPublicaYHttps(string? baseUrl)
        => Assert.NotNull(WhatsAppStatusPublisher.UrlPublica(baseUrl, new(MarketingAssetKind.Imagen, Guid.Empty, "a.jpg", null, 1)).Error);

    [Fact]
    public void UrlDelMedio_UsaElTokenPublicoYLaExtension()
        => Assert.Equal($"https://red.cubot.com.co/mk/{Tenant:N}.jpg",
            WhatsAppStatusPublisher.UrlPublica("https://red.cubot.com.co/", new(MarketingAssetKind.Imagen, Line, "Foto.JPG", null, 1, Tenant)).Url);
}
