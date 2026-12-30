using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TruckFlow.Application.CheckInQr;
using TruckFlow.Application.Interfaces;
using TruckFlow.Domain.Enums;
using TruckFlow.Test.Integration.Fixtures;

namespace TruckFlow.Test.Integration;

[Collection(IntegrationCollection.Name)]
public class CheckInQrHttpTests : IntegrationTestBase
{
    private const string Senha = "SenhaForte@123";

    public CheckInQrHttpTests(DatabaseFixture fixture)
        : base(fixture) { }

    [Fact]
    public async Task FluxoCompleto_MotoristaMostraQr_PortariaLeConfereEConfirmaCheckIn()
    {
        await using var factory = new TruckFlowApiFactory(Fixture.ConnectionString);
        using var client = factory.CreateApiClient();

        var (empresaId, portaria) = await RegistrarEmpresaAsync(client);
        var (motorista, usuarioId) = await RegistrarMotoristaAsync(client);
        var agendamentoId = await CriarAgendadoAsync(empresaId, usuarioId);

        var qr = await ObterQrAsync(client, motorista, agendamentoId);
        Assert.StartsWith("TF1.", qr.GetProperty("token").GetString());
        Assert.Matches("^[0-9A-Z]{4}-[0-9A-Z]{4}$", qr.GetProperty("codigoCurto").GetString()!);

        var leitura = await LerAsync(client, portaria, qr.GetProperty("token").GetString()!);
        Assert.Equal(HttpStatusCode.OK, leitura.StatusCode);
        var card = await leitura.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(agendamentoId, card.GetProperty("agendamentoId").GetGuid());
        Assert.Equal("Qr", card.GetProperty("lidoPor").GetString());
        Assert.Equal("ABC1D23", card.GetProperty("placaVeiculo").GetString());
        Assert.Equal("Motorista QR", card.GetProperty("motoristaNome").GetString());
        Assert.Equal("Adiantado", card.GetProperty("situacaoChegada").GetString());

        Assert.Equal(StatusAgendamento.Agendado, await StatusAsync(agendamentoId));

        var checkIn = await client.SendAsync(Req(HttpMethod.Patch, $"/v1/AgendamentoAdmin/{agendamentoId}/check-in", portaria));
        Assert.Equal(HttpStatusCode.NoContent, checkIn.StatusCode);
        Assert.Equal(StatusAgendamento.EmAndamento, await StatusAsync(agendamentoId));

        await AssertErroAsync(await LerAsync(client, portaria, qr.GetProperty("token").GetString()!),
            HttpStatusCode.BadRequest, "Check-in já realizado");
    }

    [Fact]
    public async Task CodigoCurtoDigitado_ResolveOMesmoAgendamento()
    {
        await using var factory = new TruckFlowApiFactory(Fixture.ConnectionString);
        using var client = factory.CreateApiClient();

        var (empresaId, portaria) = await RegistrarEmpresaAsync(client);
        var (motorista, usuarioId) = await RegistrarMotoristaAsync(client);
        var agendamentoId = await CriarAgendadoAsync(empresaId, usuarioId);
        await CriarAgendadoAsync(empresaId, usuarioId, inicio: DateTime.UtcNow.AddHours(3));

        var qr = await ObterQrAsync(client, motorista, agendamentoId);
        var digitado = qr.GetProperty("codigoCurto").GetString()!.Replace("-", "").ToLowerInvariant();

        var leitura = await LerAsync(client, portaria, digitado);
        Assert.Equal(HttpStatusCode.OK, leitura.StatusCode);
        var card = await leitura.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(agendamentoId, card.GetProperty("agendamentoId").GetGuid());
        Assert.Equal("CodigoCurto", card.GetProperty("lidoPor").GetString());
    }

    [Fact]
    public async Task QrDeOutraEmpresa_PortariaNaoEncontra()
    {
        await using var factory = new TruckFlowApiFactory(Fixture.ConnectionString);
        using var client = factory.CreateApiClient();

        var (empresaA, _) = await RegistrarEmpresaAsync(client);
        var (_, portariaB) = await RegistrarEmpresaAsync(client);
        var (motorista, usuarioId) = await RegistrarMotoristaAsync(client);
        var agendamentoA = await CriarAgendadoAsync(empresaA, usuarioId);

        var qr = await ObterQrAsync(client, motorista, agendamentoA);

        await AssertErroAsync(await LerAsync(client, portariaB, qr.GetProperty("token").GetString()!),
            HttpStatusCode.NotFound, "não encontrado nesta empresa");
        await AssertErroAsync(await LerAsync(client, portariaB, qr.GetProperty("codigoCurto").GetString()!),
            HttpStatusCode.NotFound, "Nenhum agendamento desta empresa");
        Assert.Equal(StatusAgendamento.Agendado, await StatusAsync(agendamentoA));
    }

    [Fact]
    public async Task QrVencido_Rejeitado()
    {
        await using var factory = new TruckFlowApiFactory(Fixture.ConnectionString);
        using var client = factory.CreateApiClient();

        var (empresaId, portaria) = await RegistrarEmpresaAsync(client);
        var (_, usuarioId) = await RegistrarMotoristaAsync(client);
        var agendamentoId = await CriarAgendadoAsync(empresaId, usuarioId);

        var tokens = factory.Services.GetRequiredService<ICheckInQrTokenService>();
        var vencido = tokens.GerarToken(agendamentoId, DateTimeOffset.UtcNow.AddMinutes(-1));

        await AssertErroAsync(await LerAsync(client, portaria, vencido), HttpStatusCode.BadRequest, "QR vencido");
    }

    [Fact]
    public async Task QrAdulterado_Rejeitado()
    {
        await using var factory = new TruckFlowApiFactory(Fixture.ConnectionString);
        using var client = factory.CreateApiClient();

        var (empresaId, portaria) = await RegistrarEmpresaAsync(client);
        var (motorista, usuarioId) = await RegistrarMotoristaAsync(client);
        var agendamentoId = await CriarAgendadoAsync(empresaId, usuarioId);
        var outroId = await CriarAgendadoAsync(empresaId, usuarioId, inicio: DateTime.UtcNow.AddHours(3));

        var token = (await ObterQrAsync(client, motorista, agendamentoId)).GetProperty("token").GetString()!;
        var outro = (await ObterQrAsync(client, motorista, outroId)).GetProperty("token").GetString()!;

        var trocado = $"TF1.{outro.Split('.')[1]}.{token.Split('.')[2]}";
        await AssertErroAsync(await LerAsync(client, portaria, trocado), HttpStatusCode.BadRequest, "QR inválido");

        var forjado = new CheckInQrTokenService(
            Microsoft.Extensions.Options.Options.Create(new CheckInQrOptions { SecurityKey = new string('x', 64) }),
            TimeProvider.System).GerarToken(agendamentoId, DateTimeOffset.UtcNow.AddHours(1));
        await AssertErroAsync(await LerAsync(client, portaria, forjado), HttpStatusCode.BadRequest, "QR inválido");

        await AssertErroAsync(await LerAsync(client, portaria, "ZZZZ-ZZZZ"), HttpStatusCode.NotFound, "Nenhum agendamento desta empresa");
    }

    [Fact]
    public async Task AgendamentoCancelado_LeituraRecusada_EMotoristaNaoRecebeQr()
    {
        await using var factory = new TruckFlowApiFactory(Fixture.ConnectionString);
        using var client = factory.CreateApiClient();

        var (empresaId, portaria) = await RegistrarEmpresaAsync(client);
        var (motorista, usuarioId) = await RegistrarMotoristaAsync(client);
        var agendamentoId = await CriarAgendadoAsync(empresaId, usuarioId);

        var token = (await ObterQrAsync(client, motorista, agendamentoId)).GetProperty("token").GetString()!;

        var cancelar = await client.SendAsync(Req(HttpMethod.Patch, $"/v1/AgendamentoAdmin/{agendamentoId}/cancelar", portaria));
        Assert.Equal(HttpStatusCode.NoContent, cancelar.StatusCode);

        await AssertErroAsync(await LerAsync(client, portaria, token), HttpStatusCode.BadRequest, "foi cancelado");
        await AssertErroAsync(
            await client.SendAsync(Req(HttpMethod.Get, $"/v1/AgendamentoMotorista/{agendamentoId}/check-in/qr", motorista)),
            HttpStatusCode.BadRequest, "foi cancelado");
    }

    [Fact]
    public async Task MotoristaNaoPegaQrDeAgendamentoDeOutroMotorista()
    {
        await using var factory = new TruckFlowApiFactory(Fixture.ConnectionString);
        using var client = factory.CreateApiClient();

        var (empresaId, _) = await RegistrarEmpresaAsync(client);
        var (_, donoId) = await RegistrarMotoristaAsync(client);
        var (intruso, _) = await RegistrarMotoristaAsync(client);
        var agendamentoId = await CriarAgendadoAsync(empresaId, donoId);

        await AssertErroAsync(
            await client.SendAsync(Req(HttpMethod.Get, $"/v1/AgendamentoMotorista/{agendamentoId}/check-in/qr", intruso)),
            HttpStatusCode.NotFound, "Agendamento não encontrado");
    }

    [Fact]
    public async Task MotoristaNaoPodeLerQr()
    {
        await using var factory = new TruckFlowApiFactory(Fixture.ConnectionString);
        using var client = factory.CreateApiClient();

        var (motorista, _) = await RegistrarMotoristaAsync(client);

        var resposta = await LerAsync(client, motorista, "ZZZZ-ZZZZ");
        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
    }

    private async Task<Guid> CriarAgendadoAsync(Guid empresaId, Guid usuarioId, DateTime? inicio = null)
    {
        var contexto = ServiceFactory.NewEmpresaContext();
        using var tenant = contexto.WithTenant(empresaId);
        await using var db = Fixture.CreateDbContext(contexto);

        var unidade = TestDataSeeder.NovaUnidadeEntrega(empresaId);
        var doca = TestDataSeeder.NovoLocalDescarga(empresaId, unidade.Id, unidade);
        var produto = TestDataSeeder.NovoProduto(empresaId, doca.Id, doca);
        db.UnidadeEntrega.Add(unidade);
        db.LocalDescarga.Add(doca);
        db.Produto.Add(produto);
        await db.SaveChangesAsync();

        var dataInicio = inicio ?? DateTime.UtcNow.AddMinutes(30);
        var agendamento = TestDataSeeder.NovoAgendamentoAtivoNaDoca(empresaId, doca.Id, unidade.Id, produto.Id, dataInicio, dataInicio.AddMinutes(30));
        agendamento.PlacaVeiculo = "ABC1D23";
        agendamento.UsuarioId = usuarioId;
        db.Agendamento.Add(agendamento);
        await db.SaveChangesAsync();

        return agendamento.Id;
    }

    private async Task<StatusAgendamento> StatusAsync(Guid agendamentoId)
    {
        await using var db = Fixture.CreateDbContext();
        return await db.Agendamento.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.Id == agendamentoId).Select(a => a.StatusAgendamento).SingleAsync();
    }

    private static async Task<JsonElement> ObterQrAsync(HttpClient client, string motorista, Guid agendamentoId)
    {
        var resposta = await client.SendAsync(Req(HttpMethod.Get, $"/v1/AgendamentoMotorista/{agendamentoId}/check-in/qr", motorista));
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync());
        return await resposta.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> LerAsync(HttpClient client, string token, string codigo)
    {
        var request = Req(HttpMethod.Post, "/v1/AgendamentoAdmin/check-in/qr/ler", token);
        request.Content = JsonContent.Create(new { codigo });
        return client.SendAsync(request);
    }

    private static async Task AssertErroAsync(HttpResponseMessage resposta, HttpStatusCode status, string trechoMensagem)
    {
        Assert.Equal(status, resposta.StatusCode);
        var corpo = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(trechoMensagem, corpo.GetProperty("message").GetString());
    }

    private async Task<(string Token, Guid UsuarioId)> RegistrarMotoristaAsync(HttpClient client)
    {
        var username = $"qr-{Guid.NewGuid():N}"[..20];
        var registro = await client.PostAsJsonAsync("/v1/AuthMotorista/register", new
        {
            userName = username,
            nomeReal = "Motorista QR",
            email = $"{username}@teste.com",
            telefone = "41999998888",
            password = Senha,
        });
        Assert.Equal(HttpStatusCode.OK, registro.StatusCode);

        var login = await client.PostAsJsonAsync("/v1/AuthMotorista/login", new { login = username, password = Senha });
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;

        await using var db = Fixture.CreateDbContext();
        var usuarioId = await db.Users.Where(u => u.UserName == username).Select(u => u.Id).SingleAsync();

        return (token, usuarioId);
    }

    private static async Task<(Guid EmpresaId, string Token)> RegistrarEmpresaAsync(HttpClient client)
    {
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var resposta = await client.PostAsJsonAsync("/v1/registro", new
        {
            razaoSocial = $"QR {sufixo} LTDA",
            nomeFantasia = $"QR {sufixo}",
            cnpj = TestDataSeeder.NovoCnpj(),
            emailEmpresa = $"contato-{sufixo}@qr.test",
            nomeAdmin = "Admin QR",
            username = $"admin-qr-{sufixo}",
            emailAdmin = $"admin-{sufixo}@qr.test",
            telefone = "41999999999",
            password = Senha,
            logradouro = "Rua Teste",
            numero = "100",
            bairro = "Centro",
            cidade = "Curitiba",
            estado = "PR",
            cep = "80000-000",
        });

        Assert.True(resposta.StatusCode == HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync());
        var corpo = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        return (corpo.GetProperty("usuario").GetProperty("empresaId").GetGuid(), corpo.GetProperty("token").GetString()!);
    }

    private static HttpRequestMessage Req(HttpMethod metodo, string url, string token)
    {
        var request = new HttpRequestMessage(metodo, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
