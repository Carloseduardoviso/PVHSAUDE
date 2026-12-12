using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>Persistencia com lock SQL por origem. O estado incerto e salvo ANTES do POST.</summary>
public sealed class AsaasCobrancaReservaStore(Context db)
{
    public async Task<AsaasCobrancaVinculo> ReservarAsync(
        Guid solicitacaoId, Guid? mensalidadeId, Guid? intencaoVendaId, decimal valor,
        DateTime vencimento, string meio, CancellationToken ct)
    {
        var proposta = new AsaasCobrancaVinculo(solicitacaoId, mensalidadeId, intencaoVendaId,
            valor, vencimento, meio);
        var origem = mensalidadeId.HasValue ? "mensalidade:" + mensalidadeId.Value.ToString("N")
            : "adesao:" + intencaoVendaId!.Value.ToString("N");
        await using var tx = await BloquearAsync(origem, ct);
        var existente = await db.AsaasCobrancas.SingleOrDefaultAsync(x =>
            x.SolicitacaoId == solicitacaoId || (mensalidadeId.HasValue && x.MensalidadeId == mensalidadeId)
            || (intencaoVendaId.HasValue && x.IntencaoVendaId == intencaoVendaId), ct);
        if (existente is not null)
        {
            existente.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
            if (existente.SolicitacaoId != proposta.SolicitacaoId ||
                existente.MensalidadeId != proposta.MensalidadeId ||
                existente.IntencaoVendaId != proposta.IntencaoVendaId ||
                existente.Valor != proposta.Valor || existente.Vencimento != proposta.Vencimento ||
                existente.Meio != proposta.Meio)
                throw new InvalidOperationException("Origem ou solicitacao ja reservada para outra cobranca.");
            await tx.CommitAsync(ct);
            return existente;
        }
        if (mensalidadeId.HasValue)
        {
            var parcela = await db.Mensalidades.AsNoTracking().Include(x => x.Contrato)
                .SingleOrDefaultAsync(x => x.Id == mensalidadeId.Value, ct);
            if (parcela is null || parcela.DataCancelamento is not null ||
                parcela.Contrato.DataCancelamento is not null || parcela.DataVencimento.Date != vencimento.Date)
                throw new InvalidOperationException("Mensalidade inexistente, cancelada ou com vencimento divergente.");
            var totalPago = await db.Pagamentos.AsNoTracking()
                .Where(x => x.MensalidadeId == mensalidadeId.Value && x.EstornadoEmUtc == null)
                .SumAsync(x => (decimal?)x.Valor, ct) ?? 0m;
            var totalAsaas = await db.AsaasBaixas.AsNoTracking()
                .Where(x => x.MensalidadeId == mensalidadeId.Value && x.EstornadoEmUtc == null)
                .SumAsync(x => (decimal?)x.Valor, ct) ?? 0m;
            if (parcela.Valor - totalPago - totalAsaas != valor)
                throw new InvalidOperationException("Cobranca Asaas deve corresponder ao saldo da mensalidade.");
        }
        else
        {
            var adesao = await db.IntencoesVenda.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == intencaoVendaId!.Value, ct);
            if (adesao is null || adesao.Status != PVHSAUDE.Domain.Enuns.StatusIntencaoVenda.AguardandoPagamento ||
                adesao.ValorTotal != valor)
                throw new InvalidOperationException("Solicitacao de carteirinha inexistente, paga ou com valor divergente.");
        }
        db.AsaasCobrancas.Add(proposta);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return proposta;
    }

    /// <summary>
    /// Reserva duravel de parcelamento na adesao antes de qualquer envio externo.
    /// Usa a mesma exclusao mutua SQL da cobranca avulsa. Nao chama o Asaas.
    /// </summary>
    public async Task<AsaasCobrancaVinculo> ReservarParcelamentoAdesaoAsync(
        Guid intencaoId, int quantidade, DateTime vencimento, string versaoPolitica,
        IConfiguration config, CancellationToken ct)
    {
        if (!AsaasParcelamentoEmissaoPolicy.EscritaLiberada(config))
            throw new InvalidOperationException("Reserva de parcelamento Sandbox indisponivel.");
        if (intencaoId == Guid.Empty) throw new ArgumentException("Intencao invalida.", nameof(intencaoId));
        if (vencimento.Date < DateTime.UtcNow.Date || vencimento.Date > DateTime.UtcNow.Date.AddDays(30))
            throw new ArgumentOutOfRangeException(nameof(vencimento));
        await using var tx = await BloquearAsync("adesao:" + intencaoId.ToString("N"), ct);
        var intencao = await db.IntencoesVenda.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == intencaoId, ct);
        if (intencao is null ||
            intencao.Status != PVHSAUDE.Domain.Enuns.StatusIntencaoVenda.AguardandoPagamento)
            throw new InvalidOperationException("Adesao nao esta aguardando pagamento.");

        var opcao = AsaasParcelamentoPolicy.Simular(intencao.ValorTotal, config)
            .SingleOrDefault(x => x.Quantidade == quantidade)
            ?? throw new InvalidOperationException("Quantidade de parcelas indisponivel para o plano.");

        var existente = await db.AsaasCobrancas.SingleOrDefaultAsync(x =>
            x.SolicitacaoId == intencaoId || x.IntencaoVendaId == intencaoId, ct);
        if (existente is not null)
        {
            existente.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
            if (existente.SolicitacaoId != intencaoId || existente.IntencaoVendaId != intencaoId ||
                existente.MensalidadeId is not null || existente.Meio != "CREDIT_CARD" ||
                existente.Vencimento != vencimento.Date ||
                existente.QuantidadeParcelas != quantidade ||
                existente.ValorOriginal != intencao.ValorTotal ||
                existente.Valor != opcao.ValorTotal ||
                existente.VersaoPoliticaParcelamento != versaoPolitica)
                throw new InvalidOperationException(
                    "Origem ja reservada com quantidade, preco ou politica divergentes.");
            await tx.CommitAsync(ct);
            return existente;
        }
        var proposta = new AsaasCobrancaVinculo(intencaoId, null, intencaoId,
            intencao.ValorTotal, vencimento, "CREDIT_CARD");
        proposta.ConfigurarParcelamento(quantidade, intencao.ValorTotal,
            opcao.ValorTotal, versaoPolitica);
        db.AsaasCobrancas.Add(proposta);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return proposta;
    }

    /// <summary>
    /// Garante exclusao mutua entre workers em SQL Server, mesmo em processos separados.
    /// Retorna snapshot Pendente apenas na primeira transicao. O registro persistente
    /// passa a ReconciliacaoPendente antes da chamada ao Asaas.
    /// </summary>
    public async Task<(AsaasCobrancaVinculo Registro, bool PrimeiroEnvio)> PrepararAsync(
        Guid solicitacaoId, CancellationToken ct)
    {
        if (solicitacaoId == Guid.Empty) throw new ArgumentException("Solicitacao invalida.", nameof(solicitacaoId));
        await using var tx = await BloquearAsync("solicitacao:" + solicitacaoId.ToString("N"), ct);
        var existente = await db.AsaasCobrancas.SingleOrDefaultAsync(x => x.SolicitacaoId == solicitacaoId, ct)
            ?? throw new InvalidOperationException("Reserva Asaas nao encontrada.");
        existente.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (existente.QuantidadeParcelas > 1)
            throw new InvalidOperationException("Reserva parcelada exige orquestrador e conciliacao de parcelas; emissao avulsa bloqueada.");
        var primeiro = existente.Estado == "Pendente";
        if (primeiro)
        {
            // Snapshot desconectado para preservar os parametros validados do primeiro POST.
            var snapshot = new AsaasCobrancaVinculo(existente.SolicitacaoId, existente.MensalidadeId,
                existente.IntencaoVendaId, existente.Valor, existente.Vencimento, existente.Meio);
            existente.MarcarResultadoIncerto();
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (snapshot, true);
        }
        if (existente.Estado is not ("ReconciliacaoPendente" or "Criada"))
            throw new InvalidOperationException("Estado Asaas desconhecido.");
        await tx.CommitAsync(ct);
        return (existente, false);
    }

    public async Task VincularAsync(Guid solicitacaoId, string cobrancaExternaId, CancellationToken ct)
    {
        await using var tx = await BloquearAsync("solicitacao:" + solicitacaoId.ToString("N"), ct);
        var registro = await db.AsaasCobrancas.SingleOrDefaultAsync(x => x.SolicitacaoId == solicitacaoId, ct)
            ?? throw new InvalidOperationException("Reserva Asaas nao encontrada.");
        registro.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (registro.Estado == "Pendente")
            throw new InvalidOperationException("Envio nao foi preparado antes da confirmacao.");
        registro.VincularCobranca(cobrancaExternaId);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BloquearAsync(
        string chave, CancellationToken ct)
    {
        var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var recurso = "Asaas:Cobranca:" + chave;
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DECLARE @resultado int; EXEC @resultado = sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50011, 'Bloqueio Asaas indisponivel.', 1;", ct);
            return tx;
        }
        catch { await tx.DisposeAsync(); throw; }
    }
}

/// <summary>
/// Sem endpoint publico nem job automatico. A primeira execucao consulta o Asaas
/// antes de enviar UM POST. Reentradas apenas reconciliam, nunca repetem POST.
/// </summary>
public sealed class AsaasCobrancaOrquestrador(
    AsaasCobrancaReservaStore reservas, AsaasSandboxOperacoesClient asaas, IConfiguration config)
{
    public async Task<AsaasCobrancaResumo?> ProcessarAsync(Guid solicitacaoId,
        string clienteAsaasId, CancellationToken ct)
    {
        // Nao modificar estado persistido sem credenciais e opt-in de escrita validos.
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            !string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) ||
            !config.GetValue<bool>("Asaas:SandboxWritesEnabled") ||
            !AsaasApiRequestPolicy.TemChaveSandbox(config))
            throw new InvalidOperationException("Execucao de cobrancas indisponivel fora do Asaas Sandbox habilitado.");
        if (string.IsNullOrWhiteSpace(clienteAsaasId) || clienteAsaasId.Length > 100 ||
            !clienteAsaasId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Cliente Asaas invalido.", nameof(clienteAsaasId));
        var (registro, primeiro) = await reservas.PrepararAsync(solicitacaoId, ct);
        if (registro.CobrancaAsaasId is not null)
            return new AsaasCobrancaResumo(registro.CobrancaAsaasId, registro.ReferenciaExterna,
                "VINCULADA", null);
        var encontrada = await asaas.BuscarCobrancaAsync(registro.ReferenciaExterna, ct);
        if (encontrada is not null)
        {
            // Consulta por externalReference so autoriza vinculo se o valor e cliente corresponderem.
            if (encontrada.Valor != registro.Valor ||
                !string.Equals(encontrada.ClienteId, clienteAsaasId, StringComparison.Ordinal) ||
                (encontrada.Meio is not null && encontrada.Meio != registro.Meio))
                throw new InvalidOperationException("Divergencia de valor, pagador ou meio Asaas. Conciliacao manual obrigatoria.");
            await reservas.VincularAsync(solicitacaoId, encontrada.Id, ct);
            return encontrada;
        }
        if (!primeiro)
            return null; // Resultado ausente ainda nao comprova falha do primeiro POST.
        // Snapshot Pendente; no banco ja existe marca duravel de resultado incerto.
        // Falha de rede ou erro de persistencia deixa apenas reconciliacao habilitada.
        var criada = await asaas.CriarCobrancaAsync(registro, clienteAsaasId, ct);
        if (criada.Meio is not null && criada.Meio != registro.Meio)
            throw new InvalidOperationException("Meio Asaas diverge da reserva; conciliacao manual obrigatoria.");
        await reservas.VincularAsync(solicitacaoId, criada.Id, ct);
        return criada;
    }
}
