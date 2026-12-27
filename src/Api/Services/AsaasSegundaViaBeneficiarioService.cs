using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

public sealed record AsaasSegundaViaBeneficiarioVm(string Status, decimal Valor, string Meio,
    string? UrlPagamento, string? PixCopiaCola = null, string? PixQrCodeBase64 = null,
    string? LinhaDigitavel = null,string AmbienteAsaas="Sandbox");

/// <summary>Segunda via apenas de cobranca preexistente e validada, nunca cria pagamento.</summary>
public sealed class AsaasSegundaViaBeneficiarioService(Context db, AsaasSandboxOperacoesClient asaas,
    IConfiguration config,AsaasProductionRuntimeService? runtime=null)
{
    public async Task<AsaasSegundaViaBeneficiarioVm?> ConsultarAsync(Guid usuarioId,
        Guid mensalidadeId, CancellationToken ct)
    {
        if (usuarioId == Guid.Empty || mensalidadeId == Guid.Empty) return null;
        if(config["Asaas:Environment"]==AsaasEnvironmentPolicy.Production)
            return runtime is null?null:await runtime.SegundaViaAsync(usuarioId,mensalidadeId,ct);
        // Uma conta desabilitada, falsa ou vinculada a outro titular nao consulta faturas.
        var escopo = new FinanceiroBeneficiarioConsultaService(db);
        var area = await escopo.ConsultarAsync(usuarioId, ct);
        if (area is null || !area.Mensalidades.Any(x => x.Id == mensalidadeId)) return null;
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            !string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) ||
            !config.GetValue<bool>("Asaas:SandboxSegundaViaBeneficiarioEnabled")) return null;

        var mensalidade = await db.Mensalidades.AsNoTracking().Include(x => x.Contrato)
            .SingleOrDefaultAsync(x => x.Id == mensalidadeId, ct);
        if (mensalidade is null || mensalidade.DataCancelamento is not null ||
            mensalidade.Contrato.DataCancelamento is not null) return null;
        var cobranca = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.MensalidadeId == mensalidadeId, ct);
        if (cobranca is not null) cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (cobranca?.Estado != "Criada" || string.IsNullOrWhiteSpace(cobranca.CobrancaAsaasId) ||
            cobranca.Vencimento.Date != mensalidade.DataVencimento.Date || cobranca.Valor != mensalidade.Valor)
            return null;
        if (await db.AsaasBaixas.AsNoTracking().AnyAsync(x =>
            x.MensalidadeId == mensalidadeId && x.EstornadoEmUtc == null, ct)) return null;
        if (await db.Pagamentos.AsNoTracking().AnyAsync(x =>
            x.MensalidadeId == mensalidadeId && x.EstornadoEmUtc == null, ct)) return null;

        var remoto = await asaas.BuscarCobrancaAsync(cobranca.ReferenciaExterna, ct);
        if (remoto is null || remoto.Id != cobranca.CobrancaAsaasId || remoto.Valor != cobranca.Valor ||
            (remoto.Meio is not null && remoto.Meio != cobranca.Meio) ||
            remoto.Status is not ("PENDING" or "OVERDUE")) return null;
        // O cliente da fatura deve ser o cliente vinculado ao mesmo titular.
        var cliente = await db.AsaasClientes.AsNoTracking()
            .SingleOrDefaultAsync(x => x.BeneficiarioId == mensalidade.Contrato.BeneficiarioId, ct);
        if (cliente?.ClienteAsaasId is null || remoto.ClienteId != cliente.ClienteAsaasId) return null;
        var url = cobranca.Meio == "CREDIT_CARD"
            ? AsaasCartaoFaturaPolicy.UrlSandboxSegura(remoto.UrlFatura)
            : UrlSandboxSegura(remoto.UrlFatura);
        if (url is null) return null;
        string? pix = null, qr = null, boleto = null;
        if (cobranca.Meio is "PIX" or "BOLETO")
        {
            try { (pix, qr, boleto) = await asaas.ConsultarInstrucaoPagamentoAsync(
                cobranca.CobrancaAsaasId, cobranca.Meio, ct); }
            catch (HttpRequestException) { }
            catch (System.Text.Json.JsonException) { }
        }
        return new AsaasSegundaViaBeneficiarioVm("Aguardando pagamento", cobranca.Valor,
            cobranca.Meio, url, pix, qr, boleto);
    }

    public static string? UrlSandboxSegura(string? endereco)
    {
        if (!Uri.TryCreate(endereco, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 ||
            uri.Host != "sandbox.asaas.com" || !string.IsNullOrEmpty(uri.UserInfo)) return null;
        return uri.AbsoluteUri;
    }
}
