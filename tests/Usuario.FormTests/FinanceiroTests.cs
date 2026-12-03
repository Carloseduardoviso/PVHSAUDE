using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Services;
using PVHSAUDE.Application.ViewModels;
using System.Security.Claims;

public static class FinanceiroTests
{
    public static void Run()
    {
        var dia = new DateTime(2026, 1, 31);
        var agora = new DateTimeOffset(dia, TimeSpan.Zero);
        var usuario = Guid.NewGuid();
        int total = 0;
        void Check(bool ok, string nome) { if (!ok) throw new Exception(nome); total++; Console.WriteLine("PASS " + nome); }
        bool Rejeita(Action acao) { try { acao(); return false; } catch (InvalidOperationException) { return true; } catch (ArgumentException) { return true; } }
        Contrato Criar(Periodicidade p = Periodicidade.Mensal, decimal valor = 100) => new("TESTE", Guid.NewGuid(), Guid.NewGuid(), valor, p, dia, dia);
        foreach (var (p, meses) in new[] {(Periodicidade.Mensal,1),(Periodicidade.Trimestral,3),(Periodicidade.Semestral,6),(Periodicidade.Anual,12)})
            Check(new Mensalidade(Criar(p),2).DataVencimento == dia.AddMonths(meses), "Periodicidade " + p);
        var m = new Mensalidade(Criar(),1);
        Pagamento P(decimal v) => new(m,v,dia,"PIX",usuario,agora);
        var a = P(60); var b = P(40);
        Check(RegraFinanceira.Avaliar(m,[],dia).Situacao == StatusPagamento.Pendente,"Vencimento hoje");
        Check(RegraFinanceira.Avaliar(m,[a],dia).Saldo == 40,"Parcial");
        Check(RegraFinanceira.Avaliar(m,[a],dia.AddDays(1)).Situacao == StatusPagamento.Vencido,"Vencido parcial");
        Check(RegraFinanceira.Avaliar(m,[a,b],dia).Situacao == StatusPagamento.Pago,"Quitado");
        Check(Rejeita(()=>RegraFinanceira.ValidarNovoPagamento(m,[a],41,dia)),"Excesso");
        Check(Rejeita(()=>RegraFinanceira.Avaliar(m,[a,a],dia)),"Duplicidade");
        Check(Rejeita(()=>RegraFinanceira.ValidarCancelamento(m,[a],dia)),"Cancelar com pagamento");
        Check(Rejeita(()=>P(0)),"Valor zero");
        Check(Rejeita(()=>P(1.001m)),"Precisao");
        a.Estornar(usuario,agora.AddMinutes(1),"Teste");
        Check(RegraFinanceira.Avaliar(m,[a,b],dia).Saldo == 60,"Estorno");
        Check(Rejeita(()=>a.Estornar(usuario,agora.AddMinutes(2),"Teste")),"Estorno duplicado");
        Check(RegraFinanceira.Avaliar(m,[a,b],dia.AddDays(1)).Situacao == StatusPagamento.Vencido,
            "Estorno reabre inadimplencia");
        Check(RegraFinanceira.Avaliar(m,[a,b],dia.AddDays(1)).Saldo == 60,
            "Saldo vencido apos estorno");
        Check(RegraFinanceira.Avaliar(m,[a,b],dia).Situacao == StatusPagamento.Pendente,
            "Vencimento de hoje nao esta em atraso");
        Check(RegraFinanceira.Avaliar(m,[b],dia.AddDays(1)).Situacao == StatusPagamento.Vencido,
            "Parcela parcialmente paga permanece vencida");
        Check(RegraFinanceira.Avaliar(new Mensalidade(Criar(valor:0),1),[],dia).Situacao == StatusPagamento.Pago,"Gratuidade");
        var parcelasIndicadores = new[] { new Mensalidade(Criar(),1), new Mensalidade(Criar(),1), new Mensalidade(Criar(),1) };
        var baixaIndicadores = new Pagamento(parcelasIndicadores[0],40,dia,"PIX",usuario,agora);
        var quitacaoIndicadores = new Pagamento(parcelasIndicadores[1],100,dia,"PIX",usuario,agora);
        parcelasIndicadores[2].Cancelar(usuario,agora,"Teste");
        var resumosIndicadores = parcelasIndicadores.Select(x => RegraFinanceira.Avaliar(x,new[]{baixaIndicadores,quitacaoIndicadores}.Where(p => p.MensalidadeId == x.Id),dia.AddDays(1))).ToArray();
        var ativosIndicadores = resumosIndicadores.Where(x => x.Situacao != StatusPagamento.Cancelado).ToArray();
        Check(ativosIndicadores.Sum(x=>x.Valor)==200,"Indicadores: cobrancas");
        Check(ativosIndicadores.Sum(x=>x.Recebido)==140,"Indicadores: recebido");
        Check(ativosIndicadores.Sum(x=>x.Saldo)==60,"Indicadores: saldo");
        Check(ativosIndicadores.Where(x=>x.Situacao==StatusPagamento.Vencido).Sum(x=>x.Saldo)==60,"Indicadores: vencido");
        Check(resumosIndicadores.Count(x=>x.Situacao==StatusPagamento.Cancelado)==1,"Indicadores: canceladas");
        Check(ativosIndicadores.Sum(x=>x.Valor)==ativosIndicadores.Sum(x=>x.Recebido+x.Saldo),"Indicadores: conciliacao");
        quitacaoIndicadores.Estornar(usuario,agora.AddMinutes(1),"Teste");
        var aposEstorno = parcelasIndicadores.Select(x => RegraFinanceira.Avaliar(x,new[]{baixaIndicadores,quitacaoIndicadores}.Where(p=>p.MensalidadeId==x.Id),dia.AddDays(1))).ToArray();
        Check(aposEstorno.Sum(x=>x.Recebido)==40,"Indicadores: recebido apos estorno");
        Check(aposEstorno.Sum(x=>x.Saldo)==160,"Indicadores: saldo apos estorno");
        Check(aposEstorno.Where(x=>x.Situacao==StatusPagamento.Vencido).Sum(x=>x.Saldo)==160,"Indicadores: vencido apos estorno");
        Check(aposEstorno.Count(x=>x.Situacao==StatusPagamento.Vencido)==2,"Indicadores: parcelas vencidas apos estorno");
        IndicadoresDiretos.Run().GetAwaiter().GetResult();
        foreach(var role in Enum.GetNames<Role>())
        foreach(var menu in new[]{false,true})
        foreach(var op in Enum.GetValues<OperacaoFinanceira>())
        {
            var id = new ClaimsIdentity([new Claim(ClaimTypes.Role,role)],"test");
            if(menu) id.AddClaim(new Claim(AcessoMenu.Claim,AcessoFinanceiro.Menu));
            var esperado = menu && (role == "Administrador" || (role == "Gestor" && op is not (OperacaoFinanceira.EstornarPagamento or OperacaoFinanceira.CancelarCobranca or OperacaoFinanceira.Configurar)) || (role == "Comum" && op == OperacaoFinanceira.Consultar));
            Check(AcessoFinanceiro.PodeExecutar(new ClaimsPrincipal(id),op)==esperado,$"Permissao {role}/{menu}/{op}");
        }
        Console.WriteLine($"TOTAL FINANCEIRO: {total}");
    }
}
