using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Services;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Projeta uma confirmacao reconciliada do Asaas para o livro financeiro proprio.
/// Sem ligacao ao Pagamento manual ou ativacao de carteirinhas nesta etapa.
/// Cada cobranca Asaas produz no maximo uma baixa; estornos nunca apagam o historico.
/// </summary>
public sealed class AsaasBaixaFinanceiraService(
    Context db, AsaasSandboxOperacoesClient asaas, IConfiguration config)
{
    public async Task<bool> AplicarAsync(string eventoId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150)
            throw new ArgumentException("Evento financeiro invalido.", nameof(eventoId));
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            !config.GetValue<bool>("Asaas:SandboxWebhooksEnabled") ||
            !config.GetValue<bool>("Asaas:SandboxFinancialPostingEnabled") ||
            !string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) ||
            !AsaasApiRequestPolicy.TemChaveSandbox(config))
            throw new InvalidOperationException("Baixa automatica Asaas Sandbox desabilitada.");

        var eventoPendente = await db.AsaasEventos.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EventoId == eventoId, ct)
            ?? throw new InvalidOperationException("Evento nao encontrado.");
        eventoPendente.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (!eventoPendente.ProcessadoEmUtc.HasValue) return false;
        var permiteConfirmacao = eventoPendente.Tipo is "PAYMENT_RECEIVED" or "PAYMENT_CONFIRMED";
        var permiteEstorno = eventoPendente.Tipo is "PAYMENT_REFUNDED" or "PAYMENT_REFUND_IN_PROGRESS";
        if (!permiteConfirmacao && !permiteEstorno) return false;

        var cobrancaPendente = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CobrancaAsaasId == eventoPendente.CobrancaAsaasId, ct);
        if (cobrancaPendente is null) return false;
        cobrancaPendente.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        // O primeiro pagamento de um parcelamento nao quita a adesao inteira.
        // A baixa de grupos exige conciliador proprio por parcela.
        if (cobrancaPendente.QuantidadeParcelas != 1 || cobrancaPendente.Estado != "Criada") return false;

        var scope = AsaasSandboxFinanceiroScope.Exigir(config);
        await scope.VerificarBancoAsync(db, ct);
        // Consulta novamente a API autenticada: webhook sozinho nao demonstra pagamento.
        var observacao = await asaas.BuscarCobrancaFinanceiraAsync(cobrancaPendente.ReferenciaExterna, ct);
        var remoto = observacao?.Pagamento;
        if (remoto is null || remoto.Id != cobrancaPendente.CobrancaAsaasId ||
            remoto.Valor != cobrancaPendente.Valor || string.IsNullOrWhiteSpace(remoto.ClienteId) ||
            remoto.Meio != cobrancaPendente.Meio)
            return false;

        // REFUND_REQUESTED nao e estorno concluido: manter a baixa e o saldo
        // original ate a API indicar REFUNDED, mesmo com evento de progresso.
        if (!AsaasEventoFinanceiroPolicy.PodeBaixar(eventoPendente.Tipo, remoto.Status))
            return false;

        // A mesma exclusao por contrato usada na inclusao e cancelamento manuais.
        // Para adesoes sem contrato, manter bloqueio pela cobranca externa.
        var contratoId = cobrancaPendente.MensalidadeId is Guid origemMensalidade
            ? await db.Mensalidades.AsNoTracking().Where(x => x.Id == origemMensalidade)
                .Select(x => (Guid?)x.ContratoId).SingleOrDefaultAsync(ct)
            : null;
        if (cobrancaPendente.MensalidadeId.HasValue && !contratoId.HasValue) return false;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (contratoId.HasValue)
        {
            var recursoContrato = "Financeiro:Contrato:" + contratoId.Value.ToString("D");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recursoContrato}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50017, 'Bloqueio financeiro indisponivel.', 1;", ct);
        }
        // Lock pelo ID externo, nao pelo evento: eventos distintos podem referir-se a mesma baixa.
        var recurso = "Asaas:Baixa:" + eventoPendente.CobrancaAsaasId;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50016, 'Bloqueio de baixa Asaas indisponivel.', 1;", ct);

        observacao!.ExigirVigente(config, scope);
        await scope.VerificarBancoAsync(db, ct);
        var cobranca = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == cobrancaPendente.Id, ct);
        var evento = await db.AsaasEventos.AsNoTracking().SingleAsync(x => x.EventoId == eventoId, ct);
        if (cobranca is not null) cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        evento.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (cobranca is null || !AsaasSandboxFinanceiroScope.MesmoVinculo(cobrancaPendente,cobranca) ||
            !AsaasSandboxFinanceiroScope.MesmoEvento(eventoPendente,evento) || !evento.ProcessadoEmUtc.HasValue ||
            cobranca.QuantidadeParcelas != 1 || cobranca.CobrancaAsaasId != remoto.Id ||
            cobranca.Estado != "Criada" || !AsaasEventoFinanceiroPolicy.PodeBaixar(evento.Tipo,remoto.Status))
            return false;

        Guid? beneficiarioId = null;
        Mensalidade? mensalidade = null;
        if (cobranca.MensalidadeId is Guid mensalidadeId)
        {
            mensalidade = await db.Mensalidades.AsNoTracking().Include(x => x.Contrato)
                .SingleOrDefaultAsync(x => x.Id == mensalidadeId, ct);
            if (mensalidade is null || mensalidade.ContratoId != contratoId) return false;
            beneficiarioId = mensalidade.Contrato.BeneficiarioId;
        }
        var vinculoCliente = await db.AsaasClientes.AsNoTracking().AnyAsync(x =>
            x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox &&
            x.ClienteAsaasId == remoto.ClienteId &&
            (beneficiarioId.HasValue
                ? x.BeneficiarioId == beneficiarioId && x.IntencaoVendaId == null
                : x.IntencaoVendaId == cobranca.IntencaoVendaId && x.BeneficiarioId == null), ct);
        if (!vinculoCliente) return false;

        var baixa = await db.AsaasBaixas.SingleOrDefaultAsync(x =>
            x.AsaasCobrancaVinculoId == cobranca.Id, ct);

        if (baixa is not null)
        {
            await db.Entry(baixa).ReloadAsync(ct);
            if (db.Entry(baixa).State == EntityState.Detached) return false;
            baixa.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        }
        observacao.ExigirVigente(config, scope);
        if (!config.GetValue<bool>("Asaas:SandboxFinancialPostingEnabled"))
            throw new InvalidOperationException("Baixa Sandbox desabilitada durante conciliacao.");
        try
        {
            if (permiteConfirmacao)
            {
                if (baixa is not null) return false;
                if (mensalidade is not null)
                {
                    var historico = await db.Pagamentos.AsNoTracking()
                        .Where(x => x.MensalidadeId == mensalidade.Id).ToListAsync(ct);
                    if (mensalidade.DataCancelamento is not null || mensalidade.Contrato.DataCancelamento is not null ||
                        db.AsaasBaixas.Local.Any(x => x.MensalidadeId == mensalidade.Id) ||
                        await db.AsaasBaixas.AnyAsync(x => x.MensalidadeId == mensalidade.Id, ct))
                        return false;
                    try { RegraFinanceira.ValidarNovoPagamento(mensalidade, historico, cobranca.Valor, DateTime.UtcNow.Date); }
                    catch (InvalidOperationException) { return false; }
                }
                else if (cobranca.IntencaoVendaId is Guid intencaoId)
                {
                    var intencao = await db.IntencoesVenda.SingleOrDefaultAsync(x => x.Id == intencaoId, ct);
                    if (intencao is not null) await db.Entry(intencao).ReloadAsync(ct);
                    if (intencao is null || db.Entry(intencao).State == EntityState.Detached ||
                        intencao.Status != StatusIntencaoVenda.AguardandoPagamento ||
                        intencao.ValorTotal != cobranca.Valor)
                        return false;
                    // A confirmacao e a baixa compartilham a mesma transacao SQL.
                    // Nao cria beneficiario nem libera carteirinha sem validacao cadastral.
                    intencao.ConfirmarPagamentoAsaas();
                }
                else return false;

                db.AsaasBaixas.Add(new AsaasBaixaFinanceira(cobranca, eventoId));
            }
            else
            {
                // Estorno somente de uma baixa anteriormente confirmada e conciliada.
                if (baixa is null || baixa.EstornadoEmUtc is not null) return false;
                if (cobranca.IntencaoVendaId is Guid intencaoId)
                {
                    var intencao = await db.IntencoesVenda.SingleOrDefaultAsync(x => x.Id == intencaoId, ct);
                    if (intencao is not null) await db.Entry(intencao).ReloadAsync(ct);
                    if (intencao is null || db.Entry(intencao).State == EntityState.Detached ||
                        intencao.Status != StatusIntencaoVenda.PagamentoEfetuado)
                        return false;
                    intencao.ReverterPagamentoAsaas();
                }
                baixa.Estornar(eventoId);
            }
            observacao.ExigirVigente(config, scope);
            if (!config.GetValue<bool>("Asaas:SandboxFinancialPostingEnabled"))
                throw new InvalidOperationException("Baixa Sandbox desabilitada durante conciliacao.");
            await db.SaveChangesAsync(ct);
            observacao.ExigirVigente(config, scope);
            if (!config.GetValue<bool>("Asaas:SandboxFinancialPostingEnabled"))
                throw new InvalidOperationException("Baixa Sandbox desabilitada durante conciliacao.");
            await tx.CommitAsync(ct);
            return true;
        }
        catch
        {
            // Contexto do worker pode ser reutilizado; rollback nao deixa alteracoes rastreadas.
            db.ChangeTracker.Clear();
            throw;
        }
    }
}
