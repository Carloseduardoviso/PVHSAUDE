using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Services;

namespace PVHSAUDE.Api.Services;

/// <summary>Efeito de negocio Production, somente sob transacao e capacidade Worker.
/// Usa o livro financeiro existente sem duplicar Pagamento manual ou criar carteirinha.
/// Historico ledger e baixa precisam coincidir inclusive apos estorno/replay.</summary>
internal sealed class AsaasProductionEfeitoFinanceiro(Context db,AsaasProductionRuntimeScope scope,IConfiguration config)
{
    internal sealed record Origem(AsaasClienteVinculo Cliente,Guid? Titular,Guid? Contrato,AsaasBaixaFinanceira? Baixa);

    private void ExigirTransacao()
    {
        if(scope.Capacidade!="Worker"||db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Efeito Production exige transacao Worker.");
        _=scope.Revalidar(config);
    }

    internal async Task BloquearOrigemAsync(AsaasProductionFilaConsultaSnapshot snapshot,CancellationToken ct)
    {
        ExigirTransacao();
        // Mesma ordem de bloqueio do financeiro atual: contrato e depois cobranca.
        // Contrato veio do snapshot SQL; nova leitura apos lock comprovara identidade.
        if(snapshot.Local.MensalidadeId.HasValue!=snapshot.Local.ContratoId.HasValue||
            snapshot.Local.ContratoId==Guid.Empty)
            throw new InvalidOperationException("Contrato financeiro Production divergente.");
        if(snapshot.Local.ContratoId is Guid contrato)
            await Lock("Financeiro:Contrato:"+contrato.ToString("D"),ct);
        await Lock("Asaas:Baixa:"+snapshot.PagamentoId,ct);
    }

    private Task<int> Lock(string recurso,CancellationToken ct)=>db.Database.ExecuteSqlInterpolatedAsync(
        $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50017, 'Bloqueio financeiro indisponivel.', 1;",ct);

    internal async Task<Origem> ValidarOrigemAsync(AsaasCobrancaVinculo cobranca,CancellationToken ct)
    {
        ExigirTransacao();
        cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if(cobranca.Estado!="Criada"||cobranca.CobrancaAsaasId is null||cobranca.QuantidadeParcelas!=1||cobranca.ParcelamentoAsaasId is not null)
            throw new InvalidOperationException("Efeito restrito a cobranca avulsa Production.");
        var mensal=cobranca.MensalidadeId; var adesao=cobranca.IntencaoVendaId;
        if (mensal.HasValue==adesao.HasValue || mensal==Guid.Empty || adesao==Guid.Empty)
            throw new InvalidOperationException("Origem Production invalida.");
        var baixas=await db.AsaasBaixas.AsNoTracking().Where(x=>x.AsaasCobrancaVinculoId==cobranca.Id ||
            x.CobrancaAsaasId==cobranca.CobrancaAsaasId || (mensal.HasValue&&x.MensalidadeId==mensal) ||
            (adesao.HasValue&&x.IntencaoVendaId==adesao)).ToListAsync(ct);
        if(baixas.Count>1) throw new InvalidOperationException("Baixa Production ambigua.");
        var baixa=baixas.SingleOrDefault();
        if(baixa is not null)
        {
            baixa.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
            if(baixa.AsaasCobrancaVinculoId!=cobranca.Id||baixa.CobrancaAsaasId!=cobranca.CobrancaAsaasId||
                baixa.IntencaoVendaId!=adesao||baixa.MensalidadeId!=mensal||baixa.Valor!=cobranca.Valor||baixa.Meio!=cobranca.Meio)
                throw new InvalidOperationException("Baixa Production diverge da origem.");
        }
        var ativa=baixa is not null&&baixa.EstornadoEmUtc is null;
        AsaasClienteVinculo cliente; Guid? titular=null,contrato=null;
        if(mensal is Guid mensalidadeId)
        {
            var m=await db.Mensalidades.AsNoTracking().Include(x=>x.Contrato).SingleOrDefaultAsync(x=>x.Id==mensalidadeId,ct);
            if(m is null||m.DataCancelamento is not null||m.Contrato.DataCancelamento is not null||
                m.DataVencimento.Date!=cobranca.Vencimento||m.Contrato.BeneficiarioId==Guid.Empty)
                throw new InvalidOperationException("Mensalidade Production divergente.");
            titular=m.Contrato.BeneficiarioId; contrato=m.ContratoId;
            cliente=await db.AsaasClientes.AsNoTracking().SingleOrDefaultAsync(x=>x.BeneficiarioId==titular,ct)
                ??throw new InvalidOperationException("Titular sem cliente Production.");
            var pagamentos=await db.Pagamentos.AsNoTracking().Where(x=>x.MensalidadeId==mensalidadeId).ToListAsync(ct);
            var hoje=DateTime.UtcNow.AddHours(-4).Date;
            var semAsaas=RegraFinanceira.Avaliar(m,pagamentos,hoje);
            var atual=RegraFinanceira.Avaliar(m,pagamentos,hoje,baixas);
            // Confere saldo anterior e atual, inclusive manual parcial e estornado.
            if(semAsaas.Saldo!=cobranca.Valor || atual.Saldo!=(ativa?0:cobranca.Valor))
                throw new InvalidOperationException("Saldo Production diverge do historico.");
            if(baixa is null) RegraFinanceira.ValidarNovoPagamento(m,pagamentos,cobranca.Valor,hoje,baixas);
        }
        else
        {
            var i=await db.IntencoesVenda.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==adesao,ct);
            if(i is null||i.ValorTotal!=cobranca.Valor||
                i.Status!=(ativa?StatusIntencaoVenda.PagamentoEfetuado:StatusIntencaoVenda.AguardandoPagamento))
                throw new InvalidOperationException("Situacao da adesao Production diverge do livro.");
            cliente=await db.AsaasClientes.AsNoTracking().SingleOrDefaultAsync(x=>x.IntencaoVendaId==adesao,ct)
                ??throw new InvalidOperationException("Adesao sem cliente Production.");
        }
        AsaasCobrancaAvulsaPayloadPolicy.ExigirOrigemProduction(cobranca,cliente,titular);

        var origem=mensal??adesao!.Value;
        var tipo=mensal.HasValue?"Mensalidade":"Adesao";
        var ledger=await db.AsaasProductionLedgers.AsNoTracking().Where(x=>x.CobrancaId==cobranca.CobrancaAsaasId ||
            x.ReservaId==cobranca.Id || (x.OrigemTipo==tipo&&x.OrigemId==origem)).ToListAsync(ct);
        var confirm=ledger.Where(x=>x.Operacao=="BAIXA").ToArray();
        var refund=ledger.Where(x=>x.Operacao=="ESTORNO").ToArray();
        if(ledger.Any(x=>x.AmbienteAsaas!="Production"||x.DatabaseIdentity!=scope.Db||x.ContaAsaasIdentidade!=scope.Conta||
            x.CobrancaId!=cobranca.CobrancaAsaasId||x.ReservaId!=cobranca.Id||x.SolicitacaoId!=cobranca.SolicitacaoId||
            x.OrigemTipo!=tipo||x.OrigemId!=origem||x.TitularId!=titular||x.ClienteVinculoId!=cliente.Id||
            x.ClienteAsaasId!=cliente.ClienteAsaasId||x.Valor!=cobranca.Valor||x.Meio!=cobranca.Meio)||
            ledger.Count!=confirm.Length+refund.Length||confirm.Length!=(baixa is null?0:1)||
            refund.Length!=(baixa?.EstornadoEmUtc is not null?1:0)||
            (baixa is not null&&confirm[0].EventoId!=baixa.EventoConfirmacaoId)||
            (baixa?.EstornadoEmUtc is not null&&refund[0].EventoId!=baixa.EventoEstornoId))
            throw new InvalidOperationException("Historico ledger/baixa Production divergente.");
        return new(cliente,titular,contrato,baixa);
    }

    internal async Task AplicarAsync(AsaasProductionFilaConsultaSnapshot snapshot,string operacao,bool replay,CancellationToken ct)
    {
        ExigirTransacao();
        var local=snapshot.Local;
        var cobranca=await db.AsaasCobrancas.AsNoTracking().SingleAsync(x=>x.Id==local.ReservaId,ct);
        var origem=await ValidarOrigemAsync(cobranca,ct);
        if(origem.Contrato!=local.ContratoId||origem.Titular!=local.Titular||origem.Cliente.Id!=local.ClienteVinculoId||
            origem.Cliente.ClienteAsaasId!=local.ClienteAsaasId)
            throw new InvalidOperationException("Origem de efeito Production alterada.");
        var baixa=origem.Baixa;
        if(replay)
        {
            // Nunca reabrir baixa estornada com evento de confirmacao tardio.
            if(baixa is null||(operacao=="BAIXA"&&baixa.EstornadoEmUtc is not null)||
                (operacao=="ESTORNO"&&baixa.EstornadoEmUtc is null))
                throw new InvalidOperationException("Replay Production diverge do efeito persistido.");
            return;
        }
        if(operacao=="BAIXA")
        {
            if(baixa is not null) throw new InvalidOperationException("Baixa Production ja existe.");
            if(local.IntencaoVendaId is Guid adesao)
            {
                var i=await db.IntencoesVenda.SingleAsync(x=>x.Id==adesao,ct);
                if(i.ValorTotal!=cobranca.Valor||!i.ConfirmarPagamentoAsaas())
                    throw new InvalidOperationException("Adesao Production nao permite confirmacao.");
            }
            db.AsaasBaixas.Add(AsaasBaixaFinanceira.CriarProduction(cobranca,snapshot.EventoId));
        }
        else if(operacao=="ESTORNO")
        {
            if(baixa is null||baixa.EstornadoEmUtc is not null) throw new InvalidOperationException("Estorno Production exige baixa vigente.");
            var tracked=await db.AsaasBaixas.SingleAsync(x=>x.Id==baixa.Id,ct);
            tracked.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
            if(local.IntencaoVendaId is Guid adesao)
            {
                var i=await db.IntencoesVenda.SingleAsync(x=>x.Id==adesao,ct);
                if(i.ValorTotal!=cobranca.Valor||!i.ReverterPagamentoAsaas())
                    throw new InvalidOperationException("Adesao Production nao permite estorno.");
            }
            tracked.Estornar(snapshot.EventoId);
        }
        else throw new InvalidOperationException("Operacao financeira Production invalida.");
        _=scope.Revalidar(config); await db.SaveChangesAsync(ct); _=scope.Revalidar(config);
    }
}