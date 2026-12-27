using System.Net;
using PVHSAUDE.Application.ViewModels;

namespace Web.Services;

public record ResultadoLoginBeneficiario(LoginResponse? Login, bool SemCadastro);
public sealed record MensalidadeBeneficiarioVm(Guid Id, string Contrato, int Parcela,
    DateTime Vencimento, decimal Valor, decimal Recebido, decimal Saldo, string Situacao,
    bool CobrancaAsaasVinculada, string? MeioAsaas);
public sealed record FinanceiroBeneficiarioVm(bool EhDependente, string NomeTitular,
    IReadOnlyList<MensalidadeBeneficiarioVm> Mensalidades, bool PagamentoOnlineHabilitado = false,string? AmbienteAsaas=null);
public sealed record CheckoutMensalidadeResumoVm(Guid MensalidadeId, decimal Saldo,
    DateTime Vencimento, bool CobrancaExistente, string? MeioExistente, bool EmissaoHabilitada,string? AmbienteAsaas=null);
public sealed record AsaasSegundaViaBeneficiarioVm(string Status, decimal Valor, string Meio,
    string? UrlPagamento, string? PixCopiaCola = null, string? PixQrCodeBase64 = null,
    string? LinhaDigitavel = null,string? AmbienteAsaas=null);

public class AcessoBeneficiarioApiClient(HttpClient client)
{
    public async Task<HttpStatusCode> RegistrarAsync(CadastroAcessoBeneficiarioVm model, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/acesso-beneficiario/cadastro", model, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.Forbidden) return response.StatusCode;
        response.EnsureSuccessStatusCode();
        return response.StatusCode;
    }

    public async Task<bool> AtivarCredencialAsync(AtivacaoCredencialBeneficiarioVm model, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/acesso-beneficiario/ativar", model, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }
    public async Task SolicitarConfirmacaoAsync(string cpf, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/acesso-beneficiario/confirmacao/solicitar", new { cpf }, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> ConfirmarCodigoAsync(string cpf, string codigo, string novaSenha, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/acesso-beneficiario/confirmacao/validar", new { cpf, codigo, novaSenha }, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task SolicitarRecuperacaoAsync(string cpf, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/acesso-beneficiario/senha/solicitar", new { cpf }, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> RedefinirSenhaAsync(string cpf, string codigo, string novaSenha, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/acesso-beneficiario/senha/redefinir", new { cpf, codigo, novaSenha }, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<bool> AlterarSenhaAsync(string senhaAtual, string novaSenha, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/acesso-beneficiario/senha/alterar", new { senhaAtual, novaSenha }, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<ResultadoLoginBeneficiario> LoginCpfAsync(LoginCpfBeneficiarioVm model, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("Auth/beneficiario", model, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return new(null, true);
        if (response.StatusCode == HttpStatusCode.Unauthorized) return new(null, false);
        response.EnsureSuccessStatusCode();
        return new(await response.Content.ReadFromJsonAsync<LoginResponse>(ct), false);
    }

    public async Task<AcessoBeneficiarioEmitidoVm> EmitirAsync(string cpf, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/acesso-beneficiario/emitir", new { cpf }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AcessoBeneficiarioEmitidoVm>(ct))!;
    }
    public async Task<string> TokenCarteirinhaAsync(CancellationToken ct) =>
        (await client.GetFromJsonAsync<TokenResposta>("api/acesso-beneficiario/carteirinha/token", ct))?.Token
        ?? throw new HttpRequestException("Código indisponível.");
    private sealed record TokenResposta(string Token);

    public Task<FinanceiroBeneficiarioVm?> FinanceiroAsync(CancellationToken ct) =>
        client.GetFromJsonAsync<FinanceiroBeneficiarioVm>("api/acesso-beneficiario/financeiro", ct);

    public Task<CheckoutMensalidadeResumoVm?> CheckoutMensalidadeAsync(Guid mensalidadeId, CancellationToken ct) =>
        client.GetFromJsonAsync<CheckoutMensalidadeResumoVm>(
            $"api/acesso-beneficiario/financeiro/mensalidades/{mensalidadeId:D}/checkout", ct);

    public async Task<CheckoutMensalidadeResumoVm?> ConfirmarCheckoutMensalidadeAsync(
        Guid mensalidadeId, string meio, CancellationToken ct,string? ambienteAsaas=null)
    {
        using var resposta = await client.PostAsJsonAsync(
            $"api/acesso-beneficiario/financeiro/mensalidades/{mensalidadeId:D}/checkout",
            new { Meio = meio, Confirmar = true,AmbienteAsaas=ambienteAsaas }, ct);
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<CheckoutMensalidadeResumoVm>(ct);
    }

    public Task<AsaasSegundaViaBeneficiarioVm?> SegundaViaAsaasAsync(Guid mensalidadeId, CancellationToken ct) =>
        client.GetFromJsonAsync<AsaasSegundaViaBeneficiarioVm>(
            $"api/acesso-beneficiario/financeiro/mensalidades/{mensalidadeId:D}/segunda-via", ct);

    public Task<AreaBeneficiarioVm?> MinhaAreaAsync(CancellationToken ct) =>
        client.GetFromJsonAsync<AreaBeneficiarioVm>("api/acesso-beneficiario/me", ct);

    public async Task<List<ContaAcessoBeneficiarioVm>> ContasAsync(CancellationToken ct) =>
        await client.GetFromJsonAsync<List<ContaAcessoBeneficiarioVm>>("api/acesso-beneficiario/contas", ct) ?? [];

    public async Task DefinirBloqueioAsync(Guid usuarioId, bool bloquear, CancellationToken ct)
    {
        var acao = bloquear ? "bloquear" : "reativar";
        using var response = await client.PostAsync($"api/acesso-beneficiario/contas/{usuarioId}/{acao}", null, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<AcessoBeneficiarioPendenteVm>> PendentesAsync(CancellationToken ct) =>
        await client.GetFromJsonAsync<List<AcessoBeneficiarioPendenteVm>>("api/acesso-beneficiario/pendentes", ct) ?? [];

    public async Task AprovarAsync(Guid usuarioId, Guid beneficiarioId, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync($"api/acesso-beneficiario/pendentes/{usuarioId}/aprovar", new { beneficiarioId }, ct);
        response.EnsureSuccessStatusCode();
    }
}
