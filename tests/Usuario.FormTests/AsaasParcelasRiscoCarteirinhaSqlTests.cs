using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelasRiscoCarteirinhaSqlTests
{
    private static int checks;
    private static void Check(bool ok, string desc)
    {
        if (!ok) throw new Exception("FAIL: " + desc);
        Console.WriteLine("PASS: " + desc); checks++;
    }
    public static async Task Run()
    {
        var banco = "PVH_AsaasRiscoCart_" + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + banco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Asaas:Enabled"]="true", ["Asaas:Environment"]="Sandbox",
            ["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"]="true",
            ["Asaas:Parcelamento:CardRiskPreviewSandboxEnabled"]="false"
        }).Build();
        await using var db = new Context(options,null!);
        try
        {
            await db.Database.MigrateAsync();
            var risco = new AsaasParcelasRiscoCarteirinhaService(db,cfg,
                new AsaasParcelasElegibilidadeService(db,cfg));
            Check(!risco.Habilitado, "Risco da carteirinha exige flag exclusiva.");
            cfg["Asaas:Parcelamento:CardRiskPreviewSandboxEnabled"]="true";
            Check(risco.Habilitado, "Previa liberada somente no Sandbox com dupla flag.");
            var plano = new Plano("Plano Risco",null,100m,Periodicidade.Mensal,null);
            var adesao = new IntencaoVenda("Risco Cart","risco@example.invalid",
                "69999999999","52998224725",plano.Id,plano.Nome,plano.Valor,
                0,"Endereco teste","");
            db.AddRange(plano,adesao);await db.SaveChangesAsync();
            var grupo = new AsaasCobrancaVinculo(adesao.Id,null,adesao.Id,100m,
                DateTime.UtcNow.Date.AddDays(-5),"CREDIT_CARD");
            grupo.ConfigurarParcelamento(3,100m,100m,"v1");
            grupo.MarcarResultadoIncerto();
            grupo.VincularCobranca("pay_risco_1");grupo.VincularParcelamentoAsaas("ins_risco");
            db.AsaasCobrancas.Add(grupo);await db.SaveChangesAsync();
            var inconsistente=await risco.AvaliarAsync(grupo.Id,default);
            Check(inconsistente.Classificacao=="RevisaoDeIntegridade" &&
                !inconsistente.SuspensaoAutomaticaAutorizada,
                "Grupo sem ledger requer revisao em vez de bloqueio de carteira.");
            await new AsaasParcelasControleService(db).RegistrarGrupoConferidoAsync(
                grupo.Id,new [] {
                    new AsaasParcelaVerificada("pay_risco_1",1,33.33m),
                    new AsaasParcelaVerificada("pay_risco_2",2,33.33m),
                    new AsaasParcelaVerificada("pay_risco_3",3,33.34m)
                },default);
            var pendente=await risco.AvaliarAsync(grupo.Id,default);
            Check(pendente.Classificacao=="ParcelasPendentesSemProvaDeAtraso" &&
                !pendente.AtrasoComprovado &&
                !pendente.SuspensaoAutomaticaAutorizada,
                "Primeiro vencimento no passado nao prova atraso das demais parcelas.");
            var parcela1=await db.AsaasParcelas.SingleAsync(x=>x.Numero==1);
            parcela1.Confirmar("evt_risco_1");await db.SaveChangesAsync();
            var parcial=await risco.AvaliarAsync(grupo.Id,default);
            Check(parcial.Classificacao=="PagamentoParcialSobRevisao" &&
                parcial.ValorRecebido==33.33m,
                "Pagamento parcial classificado sem suspensao automatica.");
            parcela1.Estornar("evt_risco_ref_1");await db.SaveChangesAsync();
            var estorno=await risco.AvaliarAsync(grupo.Id,default);
            Check(estorno.Classificacao=="BloqueioPreventivoSugeridoEstorno" &&
                !estorno.SuspensaoAutomaticaAutorizada,
                "Estorno recomenda revisao, sem bloquear carteirinha.");
            var parcela2=await db.AsaasParcelas.SingleAsync(x=>x.Numero==2);
            parcela2.RegistrarChargeback("evt_risco_cb_2");await db.SaveChangesAsync();
            var disputa=await risco.AvaliarAsync(grupo.Id,default);
            Check(disputa.Classificacao=="BloqueioPreventivoSugeridoChargeback" &&
                !disputa.ReativacaoAutomaticaAutorizada,
                "Disputa prevalece sobre estorno na classificacao e nao reativa.");
            Check(await db.AsaasBaixas.CountAsync()==0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status==
                    StatusIntencaoVenda.AguardandoPagamento,
                "Previa nao muda contrato, adesao nem baixa financeira.");
            cfg["Asaas:Environment"]="Production";
            Check(!risco.Habilitado, "Production bloqueia previa de risco.");
            Console.WriteLine($"Risco carteirinha SQL: {checks} verificacoes.");
        }
        finally {await db.Database.EnsureDeletedAsync();}
    }
}
