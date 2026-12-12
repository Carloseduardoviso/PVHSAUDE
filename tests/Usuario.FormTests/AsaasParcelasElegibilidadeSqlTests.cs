using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelasElegibilidadeSqlTests
{
    private static int checks;
    private static void Check(bool ok, string why)
    {
        if (!ok) throw new Exception("FAIL: " + why);
        checks++; Console.WriteLine("PASS: " + why);
    }
    private static async Task Reject(Func<Task> action, string why)
    {
        try { await action(); }
        catch (InvalidOperationException) { Check(true, why); return; }
        throw new Exception("FAIL: " + why);
    }

    public static async Task Run()
    {
        var name = "PVH_AsaasElegibilidade_" + Guid.NewGuid().ToString("N")[..8];
        var opts = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + name +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["Asaas:Enabled"]="true",
            ["Asaas:Environment"]="Sandbox",
            ["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"]="false"
        }).Build();
        await using var db = new Context(opts,null!);
        try
        {
            await db.Database.MigrateAsync();
            var svc = new AsaasParcelasElegibilidadeService(db,cfg);
            Check(!svc.Habilitado, "Elegibilidade desabilitada por padrao.");
            await Reject(() => svc.AvaliarAsync(Guid.NewGuid(),default),
                "Opt-in bloqueia consulta a dados financeiros.");
            cfg["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"]="true";
            Check(svc.Habilitado,"Previa de elegibilidade exige opt-in separado.");
            await Reject(() => svc.AvaliarAsync(Guid.NewGuid(),default),
                "Vinculo inexistente nao gera autorizacao ficticia.");

            var plano = new Plano("Plano elegibilidade",null,100m,Periodicidade.Mensal,null);
            var adesao = new IntencaoVenda("Teste elegibilidade",
                "elegibilidade@example.invalid","69999999999","52998224725",
                plano.Id,plano.Nome,plano.Valor,0,"Endereco teste","");
            db.AddRange(plano,adesao);await db.SaveChangesAsync();
            var cobranca = new AsaasCobrancaVinculo(
                adesao.Id,null,adesao.Id,100m,DateTime.UtcNow.Date.AddDays(5),"CREDIT_CARD");
            cobranca.ConfigurarParcelamento(3,100m,100m,"v1");
            cobranca.MarcarResultadoIncerto();
            cobranca.VincularCobranca("pay_eleg_1");
            cobranca.VincularParcelamentoAsaas("ins_eleg");
            db.AsaasCobrancas.Add(cobranca);await db.SaveChangesAsync();
            var incompleto = await svc.AvaliarAsync(cobranca.Id,default);
            Check(incompleto.Motivo=="LedgerIncompletoOuDivergente" &&
                !incompleto.LiberacaoAutomaticaAutorizada,
                "Ledger ausente bloqueia elegibilidade.");

            await new AsaasParcelasControleService(db).RegistrarGrupoConferidoAsync(
                cobranca.Id,new [] {
                    new AsaasParcelaVerificada("pay_eleg_1",1,33.33m),
                    new AsaasParcelaVerificada("pay_eleg_2",2,33.33m),
                    new AsaasParcelaVerificada("pay_eleg_3",3,33.34m)
                },default);
            var aguardando = await svc.AvaliarAsync(cobranca.Id,default);
            Check(aguardando is {LedgerIntegro:true,EventosIntegro:true,
                TodasRecebidas:false,Motivo:"PagamentoParcialOuPendente"},
                "Ledger valido com todas parcelas pendentes nao libera carteirinha.");
            var primeira = await db.AsaasParcelas.SingleAsync(x=>x.Numero==1);
            primeira.Confirmar("evt_eleg_1");await db.SaveChangesAsync();
            var parcial = await svc.AvaliarAsync(cobranca.Id,default);
            Check(parcial.ParcelasRecebidas==1 &&
                parcial.ValorRecebido==33.33m && !parcial.TodasRecebidas &&
                !parcial.LiberacaoAutomaticaAutorizada,
                "Parcela unica nao representa quitacao integral.");
            primeira.Estornar("evt_eleg_ref_1");await db.SaveChangesAsync();
            var estorno = await svc.AvaliarAsync(cobranca.Id,default);
            Check(estorno.ParcelasEstornadas==1 && estorno.ValorRecebido==0m &&
                estorno.Motivo=="Estorno",
                "Estorno prevalece sobre recebimento previo.");
            var segunda = await db.AsaasParcelas.SingleAsync(x=>x.Numero==2);
            segunda.RegistrarChargeback("evt_eleg_cb_2");
            await db.SaveChangesAsync();
            var disputa = await svc.AvaliarAsync(cobranca.Id,default);
            Check(disputa.ParcelasEmChargeback==1 && disputa.Motivo=="Chargeback" &&
                !disputa.LiberacaoAutomaticaAutorizada,
                "Chargeback prevalece sobre estorno e bloqueia elegibilidade.");

            // Outra adesao permite avaliar quitacao integral, que continua sem
            // autorizacao de liberacao automatica por politica ainda nao aprovada.
            var segundaAdesao = new IntencaoVenda("Teste quitacao",
                "quitacao@example.invalid","69999999999","52998224725",
                plano.Id,plano.Nome,plano.Valor,0,"Endereco teste","");
            db.IntencoesVenda.Add(segundaAdesao);await db.SaveChangesAsync();
            var grupoQuitado = new AsaasCobrancaVinculo(
                segundaAdesao.Id,null,segundaAdesao.Id,100m,
                DateTime.UtcNow.Date.AddDays(5),"CREDIT_CARD");
            grupoQuitado.ConfigurarParcelamento(2,100m,100m,"v1");
            grupoQuitado.MarcarResultadoIncerto();grupoQuitado.VincularCobranca("pay_eleg_4");
            grupoQuitado.VincularParcelamentoAsaas("ins_eleg_quitado");
            db.AsaasCobrancas.Add(grupoQuitado);await db.SaveChangesAsync();
            await new AsaasParcelasControleService(db).RegistrarGrupoConferidoAsync(
                grupoQuitado.Id, new [] {
                    new AsaasParcelaVerificada("pay_eleg_4",1,50m),
                    new AsaasParcelaVerificada("pay_eleg_5",2,50m)
                },default);
            var parcelasQuitadas = await db.AsaasParcelas
                .Where(x=>x.AsaasCobrancaVinculoId==grupoQuitado.Id)
                .OrderBy(x=>x.Numero).ToListAsync();
            parcelasQuitadas[0].Confirmar("evt_eleg_4");
            parcelasQuitadas[1].Confirmar("evt_eleg_5");
            await db.SaveChangesAsync();
            var quitado = await svc.AvaliarAsync(grupoQuitado.Id,default);
            Check(quitado is {LedgerIntegro:true,EventosIntegro:true,
                TodasRecebidas:true,ValorRecebido:100m,
                LiberacaoAutomaticaAutorizada:false,
                Motivo:"QuitacaoAguardandoPoliticaAprovada"},
                "Quitacao integral e somente informativa e nao ativa carteirinha.");
            Check(await db.AsaasBaixas.CountAsync()==0 &&
                (await db.IntencoesVenda.AsNoTracking()
                    .CountAsync(x=>x.Status==StatusIntencaoVenda.AguardandoPagamento))==2,
                "Previa nao gera baixa nem modifica estado de adesoes.");
            cfg["Asaas:Environment"]="Production";
            Check(!svc.Habilitado,"Production impede elegibilidade de Sandbox.");
            Console.WriteLine($"Elegibilidade de parcelas SQL: {checks} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
