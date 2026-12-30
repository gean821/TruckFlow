using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using TruckFlow.Application.CheckInQr;
using TruckFlow.Domain.Enums;

namespace TruckFlow.Test.Application;

public class CheckInQrTokenServiceTests
{
    private const string Chave = "chave-de-teste-do-qr-de-check-in-com-mais-de-32-caracteres";
    private static readonly DateTimeOffset Agora = new(2026, 12, 18, 13, 0, 0, TimeSpan.Zero);

    private static CheckInQrTokenService Criar(string chave = Chave, FakeTimeProvider? relogio = null) =>
        new(Options.Create(new CheckInQrOptions { SecurityKey = chave }), relogio ?? new FakeTimeProvider(Agora));

    [Fact]
    public void TokenGerado_LidoDentroDaValidade_DevolveOAgendamento()
    {
        var servico = Criar();
        var id = Guid.NewGuid();

        var token = servico.GerarToken(id, Agora.AddHours(1));
        var lido = servico.LerToken(token);

        Assert.StartsWith(CheckInQrTokenService.Prefixo, token);
        Assert.True(token.Length < 80, $"QR deve ser pequeno, veio com {token.Length} caracteres.");
        Assert.Equal(QrTokenStatus.Valido, lido.Status);
        Assert.Equal(id, lido.AgendamentoId);
    }

    [Fact]
    public void TokenVencido_DevolveExpirado()
    {
        var relogio = new FakeTimeProvider(Agora);
        var servico = Criar(relogio: relogio);
        var token = servico.GerarToken(Guid.NewGuid(), Agora.AddMinutes(30));

        relogio.Advance(TimeSpan.FromMinutes(30));

        Assert.Equal(QrTokenStatus.Expirado, servico.LerToken(token).Status);
    }

    [Fact]
    public void PayloadAdulterado_DevolveInvalido()
    {
        var servico = Criar();
        var token = servico.GerarToken(Guid.NewGuid(), Agora.AddHours(1));

        var outro = servico.GerarToken(Guid.NewGuid(), Agora.AddHours(1));
        var adulterado = outro.Split('.')[0] + "." + outro.Split('.')[1] + "." + token.Split('.')[2];

        Assert.Equal(QrTokenStatus.Invalido, servico.LerToken(adulterado).Status);
    }

    [Fact]
    public void ValidadeEstendidaNoPayload_SemReassinar_DevolveInvalido()
    {
        var servico = Criar();
        var token = servico.GerarToken(Guid.NewGuid(), Agora.AddMinutes(-5));
        var partes = token.Split('.');

        var payload = Convert.FromBase64String(partes[1].Replace('-', '+').Replace('_', '/'));
        payload[^1] ^= 0xFF;
        var payloadB64 = Convert.ToBase64String(payload).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        Assert.Equal(QrTokenStatus.Invalido, servico.LerToken($"TF1.{payloadB64}.{partes[2]}").Status);
    }

    [Fact]
    public void TokenAssinadoComOutraChave_DevolveInvalido()
    {
        var token = Criar("outra-chave-qualquer-com-mais-de-32-caracteres!!").GerarToken(Guid.NewGuid(), Agora.AddHours(1));

        Assert.Equal(QrTokenStatus.Invalido, Criar().LerToken(token).Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("TF1.")]
    [InlineData("TF1.abc")]
    [InlineData("TF1.abc.def")]
    [InlineData("TF1.!!!.@@@")]
    [InlineData("https://exemplo.com/qualquer-qr")]
    public void EntradaMalformada_DevolveInvalido(string entrada)
    {
        Assert.Equal(QrTokenStatus.Invalido, Criar().LerToken(entrada).Status);
    }

    [Fact]
    public void CodigoCurto_EhDeterministicoLegivelEDependeDaChave()
    {
        var id = Guid.NewGuid();

        var codigo = Criar().GerarCodigoCurto(id);

        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$", codigo);
        Assert.Equal(codigo, Criar().GerarCodigoCurto(id));
        Assert.NotEqual(codigo, Criar().GerarCodigoCurto(Guid.NewGuid()));
        Assert.NotEqual(codigo, Criar("outra-chave-qualquer-com-mais-de-32-caracteres!!").GerarCodigoCurto(id));
    }

    [Theory]
    [InlineData("k7m29qxp", "K7M2-9QXP")]
    [InlineData(" K7M2-9QXP ", "K7M2-9QXP")]
    [InlineData("k7m2 9qxp", "K7M2-9QXP")]
    [InlineData("O1IL-AAAA", "0111-AAAA")]
    public void NormalizarCodigoCurto_AceitaDigitacaoComum(string entrada, string esperado)
    {
        Assert.Equal(esperado, CheckInQrTokenService.NormalizarCodigoCurto(entrada));
    }

    [Theory]
    [InlineData("K7M2-9QX")]
    [InlineData("K7M2-9QXPA")]
    [InlineData("K7M2-9QU!")]
    [InlineData("")]
    public void NormalizarCodigoCurto_RejeitaForaDoFormato(string entrada)
    {
        Assert.Null(CheckInQrTokenService.NormalizarCodigoCurto(entrada));
    }

    [Fact]
    public void ChaveCurta_NaoInicializa()
    {
        Assert.Throws<InvalidOperationException>(() => Criar("curta"));
    }
}
