using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelasPainelSqlTests
{
    private static int checks;
    private static void Check(bool ok, string desc)
    {
        if (!ok) throw new Exception("FAIL: " + desc);
        Console.WriteLine("PASS: " + desc); checks++;
    }
    public static async Task Run()
    {
        var banco = "PVHSAUDE_ParcPainel_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + banco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string,string?> {
                ["Asaas:Environment"]="Sandbox",["Asaas:Enabled"]="true",
                ["Asaas:Sandbox:AdminInstallmentReadEnabled"]="false"
            }).Build();
        await using var db = new Context(options,null!);
        try
        {
            await db.Database.MigrateAsync();
            var svc = new AsaasParcelasPainelConsultaService(db,cfg);
            Check(!svc.Habilitado,"Consulta detalhada desabilitada por padrao.");
            try { await svc.ConsultarAsync(Guid.NewGuid(),default); throw new Exception("FAIL flag"); }
            catch (InvalidOperationException) { Check(true,"Flag impede acesso ao SQL financeiro."); }
            cfg["Asaas:Sandbox:AdminInstallmentReadEnabled"]="true";
            Check(svc.Habilitado,"Flag independente habilita somente leitura.");
            Check(await svc.ConsultarAsync(Guid.NewGuid(),default) is null,
                "Grupo inexistente nao expõe dados.");
            var plano = new Plano("Plano de teste",null,100m,Periodicidade.Mensal,null);
            var intencao = new IntencaoVenda("Teste Painel","painel@example.invalid",
                "69999999999","52998224725",plano.Id,plano.Nome,plano.Valor,
                0,"Endereco teste","");
            db.AddRange(plano,intencao);
            await db.SaveChangesAsync();
            var vinculo = new AsaasCobrancaVinculo(intencao.Id,null,intencao.Id,100m,
                DateTime.UtcNow.AddDays(7),"CREDIT_CARD");
            vinculo.ConfigurarParcelamento(3,100m,100m,"painel-v1");
            vinculo.MarcarResultadoIncerto();
            vinculo.VincularCobranca("pay_painel_1");
            vinculo.VincularParcelamentoAsaas("ins_painel");
            db.AsaasCobrancas.Add(vinculo);
            await db.SaveChangesAsync();
            var antes = await svc.ConsultarAsync(vinculo.Id,default);
            Check(antes is { LedgerCompleto:false,ParcelasRegistradas:0,TodasRecebidas:false },
                "Grupo sem ledger nao e considerado quitado.");
            var ledger = new AsaasParcelasControleService(db);
            await ledger.RegistrarGrupoConferidoAsync(vinculo.Id,new [] {
                new AsaasParcelaVerificada("pay_painel_1",1,33.33m),
                new AsaasParcelaVerificada("pay_painel_2",2,33.33m),
                new AsaasParcelaVerificada("pay_painel_3",3,33.34m)
            },default);
            var pendente = await svc.ConsultarAsync(vinculo.Id,default);
            Check(pendente is {LedgerCompleto:true,ParcelasRegistradas:3,
                ParcelasRecebidas:0,ValorTotal:100m,ValorRecebido:0m,TodasRecebidas:false},
                "Grupo completo sem recebimentos mostra totais certos.");
            var parcela1 = await db.AsaasParcelas.SingleAsync(x=>x.Numero==1);
            parcela1.Confirmar("evt_painel_1");
            await db.SaveChangesAsync();
            var parcial = await svc.ConsultarAsync(vinculo.Id,default);
            Check(parcial is {ParcelasRecebidas:1,ValorRecebido:33.33m,
                TodasRecebidas:false,LedgerCompleto:true},
                "Primeira parcela recebida nao mostra quitacao total.");
            parcela1.Estornar("evt_estorno_painel");
            await db.SaveChangesAsync();
            var estorno = await svc.ConsultarAsync(vinculo.Id,default);
            Check(estorno is {ParcelasEstornadas:1,ValorRecebido:0m,
                TodasRecebidas:false}, "Estorno remove saldo recebido da visao.");
            var parcela2 = await db.AsaasParcelas.SingleAsync(x=>x.Numero==2);
            parcela2.RegistrarChargeback("evt_disputa_painel");
            await db.SaveChangesAsync();
            var disputa = await svc.ConsultarAsync(vinculo.Id,default);
            Check(disputa is {ParcelasEmChargeback:1,TodasRecebidas:false},
                "Chargeback permanece visivel e impede quitacao no painel.");
            Check(await db.AsaasBaixas.CountAsync()==0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                    StatusIntencaoVenda.AguardandoPagamento,
                "Painel nao altera adesao, baixa ou carteirinha.");
            cfg["Asaas:Environment"]="Production";
            Check(!svc.Habilitado,"Production desliga leitura Sandbox.");
            Console.WriteLine($"Painel detalhado SQL: {checks} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
