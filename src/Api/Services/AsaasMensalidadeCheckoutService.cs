using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

public sealed record CheckoutMensalidadeResumoVm(Guid MensalidadeId, decimal Saldo,
    DateTime Vencimento, bool CobrancaExistente, string? MeioExistente,
    bool EmissaoHabilitada,string AmbienteAsaas="Sandbox");

/// <summary>Checkout familiar com confirmacao explicita, lock SQL e opt-in exclusivo Sandbox.</summary>
public sealed class AsaasMensalidadeCheckoutService(Context db,
    AsaasCobrancaReservaStore reservas, AsaasCobrancaOrquestrador orquestrador,
    IConfiguration config,AsaasProductionRuntimeService? runtime=null)
{
    private bool Habilitado() => config.GetValue<bool>("Asaas:Enabled") &&
        config["Asaas:Environment"] == "Sandbox" &&
        config.GetValue<bool>("Asaas:SandboxWritesEnabled") &&
        config.GetValue<bool>("Asaas:SandboxMensalidadeCheckoutEnabled") &&
        AsaasApiRequestPolicy.TemChaveSandbox(config);

    public string? AmbienteAsaas => config["Asaas:Environment"] is string a && a is ("Sandbox" or "Production") ? a : null;
    public bool EmissaoDisponivel => AmbienteAsaas=="Production"?runtime?.CheckoutDisponivel("MensalidadeCheckout")==true:Habilitado();
    public async Task<CheckoutMensalidadeResumoVm?> ResumoAsync(Guid usuarioId,
        Guid mensalidadeId, CancellationToken ct)
    {
        if (usuarioId == Guid.Empty || mensalidadeId == Guid.Empty) return null;
        if(config["Asaas:Environment"]==AsaasEnvironmentPolicy.Production)
            return runtime is null?null:await runtime.ResumoMensalidadeAsync(usuarioId,mensalidadeId,ct);
        var area = await new FinanceiroBeneficiarioConsultaService(db).ConsultarAsync(usuarioId, ct);
        var parcela = area?.Mensalidades.SingleOrDefault(x => x.Id == mensalidadeId);
        if (parcela is null || parcela.Saldo <= 0 ||
            parcela.Situacao is not ("Pendente" or "Vencida" or "Vencido")) return null;
        var mensalidade = await db.Mensalidades.AsNoTracking().Include(x => x.Contrato)
            .SingleAsync(x => x.Id == mensalidadeId, ct);
        if (mensalidade.DataCancelamento is not null ||
            mensalidade.Contrato.DataCancelamento is not null) return null;
        var vinculo = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.MensalidadeId == mensalidadeId, ct);
        if (vinculo is not null) vinculo.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        return new CheckoutMensalidadeResumoVm(mensalidadeId, parcela.Saldo,
            mensalidade.DataVencimento, vinculo is not null, vinculo?.Meio,
            Habilitado() && vinculo is null);
    }

    public async Task<CheckoutMensalidadeResumoVm?> ConfirmarAsync(Guid usuarioId,
        Guid mensalidadeId, string meio, CancellationToken ct)
    {
        if (meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new ArgumentException("Forma de pagamento invalida.", nameof(meio));
        if(config["Asaas:Environment"]==AsaasEnvironmentPolicy.Production)
            return runtime is null?null:await runtime.ConfirmarMensalidadeAsync(usuarioId,mensalidadeId,meio,ct);
        var resumo = await ResumoAsync(usuarioId, mensalidadeId, ct);
        if (resumo is null) return null;
        if (!Habilitado()) throw new InvalidOperationException("Emissao de mensalidades indisponivel em homologacao.");
        if (resumo.CobrancaExistente)
            throw new InvalidOperationException("Ja existe uma cobranca reservada. Consulte a segunda via ou a conciliacao.");
        var cliente = await (from vinculo in db.AsaasClientes.AsNoTracking()
            join contrato in db.Contratos.AsNoTracking() on vinculo.BeneficiarioId equals (Guid?)contrato.BeneficiarioId
            join mensalidade in db.Mensalidades.AsNoTracking() on contrato.Id equals mensalidade.ContratoId
            where mensalidade.Id == mensalidadeId && vinculo.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox
            select vinculo.ClienteAsaasId).SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(cliente))
            throw new InvalidOperationException("Cliente Asaas do plano ainda nao homologado.");
        var scope = AsaasSandboxFinanceiroScope.ExigirEmissao(config);
        await scope.VerificarBancoAsync(db, ct);
        // Solicitacao deterministica por mensalidade: nunca reservar outra origem em um retry.
        var reserva = await reservas.ReservarAsync(mensalidadeId, mensalidadeId, null,
            resumo.Saldo, resumo.Vencimento, meio, ct);
        await orquestrador.ProcessarAsync(reserva.SolicitacaoId, cliente, ct);
        return await ResumoAsync(usuarioId, mensalidadeId, ct);
    }
}
