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
            if (existente.QuantidadeParcelas > 1)
                throw new InvalidOperationException("Reserva parcelada nao pode ser reutilizada como cobranca avulsa.");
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
        if (registro.QuantidadeParcelas > 1)
            throw new InvalidOperationException("Parcelamento exige vinculo de grupo e conciliacao proprios.");
        if (registro.Estado == "Pendente")
            throw new InvalidOperationException("Envio nao foi preparado antes da confirmacao.");
        registro.VincularCobranca(cobrancaExternaId);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Marca resultado incerto ANTES de autorizar o unico POST parcelado.
    /// A partir desse ponto, repeticoes somente reconciliam via GET.
    /// </summary>
    public async Task<(AsaasCobrancaVinculo Registro, bool PrimeiroEnvio)>
        PrepararParcelamentoAsync(Guid solicitacaoId, CancellationToken ct)
    {
        if (solicitacaoId == Guid.Empty) throw new ArgumentException("Solicitacao invalida.");
        await using var tx = await BloquearAsync("solicitacao:" + solicitacaoId.ToString("N"), ct);
        var registro = await db.AsaasCobrancas.SingleOrDefaultAsync(
            x => x.SolicitacaoId == solicitacaoId, ct)
            ?? throw new InvalidOperationException("Reserva parcelada nao encontrada.");
        registro.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (registro.QuantidadeParcelas is < 2 or > 12 ||
            registro.Meio != "CREDIT_CARD" ||
            string.IsNullOrWhiteSpace(registro.VersaoPoliticaParcelamento) ||
            registro.ValorOriginal <= 0 || registro.Valor < registro.ValorOriginal)
            throw new InvalidOperationException("Reserva nao corresponde a parcelamento valido.");
        bool primeiro = registro.Estado == "Pendente";
        if (primeiro)
        {
            registro.MarcarResultadoIncerto();
            await db.SaveChangesAsync(ct);
        }
        else if (registro.Estado is not ("ReconciliacaoPendente" or "Criada"))
            throw new InvalidOperationException("Estado de parcelamento desconhecido.");
        await tx.CommitAsync(ct);
        return (registro, primeiro);
    }

    public async Task VincularParcelamentoAsync(
        Guid solicitacaoId, string primeiroPagamentoId, string agrupamentoId, CancellationToken ct)
    {
        await using var tx = await BloquearAsync("solicitacao:" + solicitacaoId.ToString("N"), ct);
        var registro = await db.AsaasCobrancas.SingleOrDefaultAsync(
            x => x.SolicitacaoId == solicitacaoId, ct)
            ?? throw new InvalidOperationException("Reserva nao encontrada.");
        registro.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (registro.QuantidadeParcelas <= 1 || registro.Estado == "Pendente")
            throw new InvalidOperationException("Parcelamento nao preparado para conciliacao.");
        registro.VincularCobranca(primeiroPagamentoId);
        registro.VincularParcelamentoAsaas(agrupamentoId);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    // Caminho avulso usado pelo checkout real; nao altera os contratos legados/parcelados.
    internal async Task<(AsaasCobrancaVinculo Registro, AsaasCobrancaVinculo? Envio)> PrepararEmissaoAsync(
        Guid solicitacaoId,string cliente,IConfiguration config,AsaasSandboxFinanceiroScope scope,CancellationToken ct)
    {
        if (solicitacaoId==Guid.Empty) throw new ArgumentException("Solicitacao invalida.");
        await using var tx=await BloquearAsync("solicitacao:"+solicitacaoId.ToString("N"),ct,serializavel:true);
        scope.RevalidarEmissao(config);
        await scope.VerificarBancoAsync(db,ct);
        var atual=await db.AsaasCobrancas.SingleOrDefaultAsync(x=>x.SolicitacaoId==solicitacaoId,ct)
            ?? throw new InvalidOperationException("Reserva Asaas nao encontrada.");
        // A entidade pode estar rastreada desde o checkout anterior; nao confiar no estado em memoria.
        await db.Entry(atual).ReloadAsync(ct);
        if (db.Entry(atual).State==EntityState.Detached) throw new InvalidOperationException("Reserva Asaas removida.");
        await ExigirClienteEOrigemAsync(atual,cliente,atual.Estado=="Pendente",ct);
        AsaasCobrancaVinculo? envio=null;
        if (atual.Estado=="Pendente")
        {
            envio=new AsaasCobrancaVinculo(atual.SolicitacaoId,atual.MensalidadeId,atual.IntencaoVendaId,
                atual.Valor,atual.Vencimento,atual.Meio);
            atual.MarcarResultadoIncerto();
            await db.SaveChangesAsync(ct);
        }
        else if (atual.Estado is not ("ReconciliacaoPendente" or "Criada"))
            throw new InvalidOperationException("Estado de emissao desconhecido.");
        var snapshot=await db.AsaasCobrancas.AsNoTracking().SingleAsync(x=>x.Id==atual.Id,ct);
        scope.RevalidarEmissao(config);
        await tx.CommitAsync(ct);
        return (snapshot,envio);
    }

    private async Task ExigirClienteEOrigemAsync(AsaasCobrancaVinculo atual,string cliente,bool saldo,CancellationToken ct)
    {
        atual.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (atual.QuantidadeParcelas!=1 || atual.ParcelamentoAsaasId is not null ||
            atual.ReferenciaExterna!="pvh-"+atual.SolicitacaoId.ToString("N") ||
            atual.Valor<=0 || decimal.Round(atual.Valor,2)!=atual.Valor ||
            atual.Meio is not ("PIX" or "BOLETO" or "CREDIT_CARD") ||
            (atual.Estado=="Criada") != (atual.CobrancaAsaasId is not null))
            throw new InvalidOperationException("Reserva avulsa invalida.");
        Guid? titular=null;
        if (atual.MensalidadeId is Guid mensalidade && atual.IntencaoVendaId is null)
        {
            var parcela=await db.Mensalidades.AsNoTracking().Include(x=>x.Contrato).SingleOrDefaultAsync(x=>x.Id==mensalidade,ct)
                ?? throw new InvalidOperationException("Mensalidade nao encontrada.");
            titular=parcela.Contrato.BeneficiarioId;
            if (saldo)
            {
                var manual=await db.Pagamentos.AsNoTracking().Where(x=>x.MensalidadeId==mensalidade && x.EstornadoEmUtc==null)
                    .SumAsync(x=>(decimal?)x.Valor,ct)??0m;
                var asaas=await db.AsaasBaixas.AsNoTracking().Where(x=>x.MensalidadeId==mensalidade && x.EstornadoEmUtc==null)
                    .SumAsync(x=>(decimal?)x.Valor,ct)??0m;
                if (parcela.DataCancelamento is not null || parcela.Contrato.DataCancelamento is not null ||
                    parcela.DataVencimento.Date!=atual.Vencimento || parcela.Valor-manual-asaas!=atual.Valor)
                    throw new InvalidOperationException("Saldo ou contrato diverge da reserva.");
            }
        }
        else if (atual.IntencaoVendaId is Guid intencao && atual.MensalidadeId is null)
        {
            var pedido=await db.IntencoesVenda.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==intencao,ct)
                ?? throw new InvalidOperationException("Adesao nao encontrada.");
            if (saldo && (pedido.Status!=PVHSAUDE.Domain.Enuns.StatusIntencaoVenda.AguardandoPagamento ||
                pedido.ValorTotal!=atual.Valor))
                throw new InvalidOperationException("Adesao diverge da reserva.");
        }
        else throw new InvalidOperationException("Origem avulsa invalida.");
        var vinculo=await db.AsaasClientes.AsNoTracking().SingleOrDefaultAsync(x=>
            x.AmbienteAsaas==AsaasEnvironmentPolicy.Sandbox &&
            (titular.HasValue ? x.BeneficiarioId==titular && x.IntencaoVendaId==null :
                x.IntencaoVendaId==atual.IntencaoVendaId && x.BeneficiarioId==null),ct);
        if (vinculo is null || vinculo.ClienteAsaasId!=cliente)
            throw new InvalidOperationException("Pagador nao corresponde ao vinculo persistido.");
    }

    internal async Task VerificarAntesPostAsync(AsaasCobrancaVinculo esperado,string cliente,
        IConfiguration config,AsaasSandboxFinanceiroScope scope,AsaasSandboxEmissaoConsulta<AsaasCobrancaResumo> consulta,CancellationToken ct)
    {
        await using var tx=await BloquearAsync("solicitacao:"+esperado.SolicitacaoId.ToString("N"),ct,serializavel:true);
        consulta.ExigirVigente(config,scope,esperado.ReferenciaExterna);
        await scope.VerificarBancoAsync(db,ct);
        var atual=await db.AsaasCobrancas.AsNoTracking().SingleAsync(x=>x.Id==esperado.Id,ct);
        if (!AsaasSandboxFinanceiroScope.MesmoVinculo(esperado,atual) ||
            atual.Estado!="ReconciliacaoPendente" || !consulta.AusenciaCompleta)
            throw new InvalidOperationException("Reserva alterada; nao emitir novamente.");
        await ExigirClienteEOrigemAsync(atual,cliente,saldo:true,ct);
        consulta.ExigirVigente(config,scope,esperado.ReferenciaExterna);
        await tx.CommitAsync(ct);
    }

    internal async Task VincularEmissaoAsync(AsaasCobrancaVinculo esperado,string cliente,AsaasCobrancaResumo remoto,
        IConfiguration config,AsaasSandboxFinanceiroScope scope,AsaasSandboxEmissaoConsulta<AsaasCobrancaResumo> consulta,CancellationToken ct)
    {
        await using var tx=await BloquearAsync("solicitacao:"+esperado.SolicitacaoId.ToString("N"),ct,serializavel:true);
        consulta.ExigirVigente(config,scope,esperado.ReferenciaExterna);
        await scope.VerificarBancoAsync(db,ct);
        var atual=await db.AsaasCobrancas.SingleAsync(x=>x.Id==esperado.Id,ct);
        await db.Entry(atual).ReloadAsync(ct);
        if (db.Entry(atual).State==EntityState.Detached ||
            !AsaasSandboxFinanceiroScope.MesmoVinculoComercial(esperado,atual) ||
            remoto.ReferenciaExterna!=atual.ReferenciaExterna || remoto.Valor!=atual.Valor ||
            remoto.ClienteId!=cliente || remoto.Meio!=atual.Meio ||
            remoto.Id.Length<=4 || !remoto.Id.StartsWith("pay_",StringComparison.Ordinal))
            throw new InvalidOperationException("Resposta remota diverge da reserva.");
        await ExigirClienteEOrigemAsync(atual,cliente,saldo:false,ct);
        if (atual.Estado=="Criada" && atual.CobrancaAsaasId==remoto.Id)
        {
            await tx.CommitAsync(ct);
            return;
        }
        if (!AsaasSandboxFinanceiroScope.MesmoVinculo(esperado,atual) || atual.Estado!="ReconciliacaoPendente" ||
            await db.AsaasCobrancas.AnyAsync(x=>x.Id!=atual.Id && x.CobrancaAsaasId==remoto.Id,ct))
            throw new InvalidOperationException("Vinculo alterado ou identificador externo ja utilizado.");
        try
        {
            atual.VincularCobranca(remoto.Id);
            await db.SaveChangesAsync(ct);
            consulta.ExigirVigente(config,scope,esperado.ReferenciaExterna);
            await tx.CommitAsync(ct);
        }
        catch { db.Entry(atual).State=EntityState.Detached; throw; }
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BloquearAsync(
        string chave, CancellationToken ct,bool serializavel=false)
    {
        var tx = await db.Database.BeginTransactionAsync(serializavel ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted, ct);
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
        var scope=AsaasSandboxFinanceiroScope.ExigirEmissao(config);
        var (registro,envio)=await reservas.PrepararEmissaoAsync(solicitacaoId,clienteAsaasId,config,scope,ct);
        if (registro.CobrancaAsaasId is not null)
            return new AsaasCobrancaResumo(registro.CobrancaAsaasId,registro.ReferenciaExterna,"VINCULADA",null);
        var consulta=await asaas.BuscarCobrancaParaEmissaoAsync(registro.ReferenciaExterna,ct);
        if (consulta.Encontrado is { } encontrada)
        {
            await reservas.VincularEmissaoAsync(registro,clienteAsaasId,encontrada,config,scope,consulta,ct);
            return encontrada;
        }
        if (envio is null) return null; // Ausencia nunca desbloqueia tentativa incerta.
        await reservas.VerificarAntesPostAsync(registro,clienteAsaasId,config,scope,consulta,ct);
        var criada=await asaas.CriarCobrancaParaEmissaoAsync(envio,clienteAsaasId,consulta,ct);
        await reservas.VincularEmissaoAsync(registro,clienteAsaasId,criada,config,scope,consulta,ct);
        return criada;
    }
}
