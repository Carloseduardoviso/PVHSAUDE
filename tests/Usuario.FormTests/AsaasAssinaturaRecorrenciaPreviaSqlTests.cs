using System.Security.Claims;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasAssinaturaRecorrenciaPreviaSqlTests
{
    private static int checks;
    private static void Check(bool value, string description)
    {
        if (!value) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
        checks++;
    }

    public static async Task Run()
    {
        var dbName = "PVH_AssinaturaPrevia_" + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + dbName +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> {
                ["Asaas:Enabled"]="true",
                ["Asaas:Environment"]="Sandbox",
                ["Asaas:Sandbox:RecurringReviewEnabled"]="false"
            }).Build();
        await using var db = new Context(options,null!);
        try
        {
            await db.Database.MigrateAsync();
            var svc = new AsaasAssinaturaRecorrenciaPreviaService(db,cfg);
            var ctrl = new AsaasAssinaturasAdminController(svc,
                new AsaasAssinaturaReservaService(db,svc,cfg)) {
                ControllerContext = new ControllerContext {
                    HttpContext = new DefaultHttpContext()
                }
            };
            ClaimsPrincipal User(string role, bool menu, bool valid) =>
                new(new ClaimsIdentity(new [] {
                    new Claim(ClaimTypes.Role,role),
                    new Claim(ClaimTypes.NameIdentifier,
                        valid ? Guid.NewGuid().ToString() : "invalido")
                }.Concat(menu ?
                    [new Claim(AcessoMenu.Claim,"Financeiro")] :
                    Array.Empty<Claim>()), "Teste"));
            ctrl.HttpContext.User=User("Comum",true,true);
            Check(await ctrl.Previa(Guid.NewGuid(),default) is ForbidResult,
                "Usuario comum nao acessa previa de assinatura.");
            ctrl.HttpContext.User=User("Administrador",false,true);
            Check(await ctrl.Previa(Guid.NewGuid(),default) is ForbidResult,
                "Administrador sem Financeiro nao acessa previa.");
            ctrl.HttpContext.User=User("Administrador",true,false);
            Check(await ctrl.Previa(Guid.NewGuid(),default) is UnauthorizedResult,
                "Identidade administrativa invalida bloqueada.");
            ctrl.HttpContext.User=User("Administrador",true,true);
            Check(await ctrl.Previa(Guid.NewGuid(),default)
                is StatusCodeResult {StatusCode:503},
                "Opt-in de recorrencia desabilitado por padrao.");
            cfg["Asaas:Sandbox:RecurringReviewEnabled"]="true";
            Check(await ctrl.Previa(Guid.Empty,default) is BadRequestResult,
                "GUID vazio rejeitado.");
            Check(await ctrl.Previa(Guid.NewGuid(),default) is NotFoundResult,
                "Contrato inexistente nao gera assinatura ficticia.");

            var hoje=DateTime.UtcNow.Date;
            var plano=new Plano("Plano de recorrencia",null,100m,
                Periodicidade.Mensal,null);
            var titular=new Beneficiario("Titular recorrencia","52998224725",
                new DateTime(1980,1,1),plano.Id,hoje,hoje.AddYears(2));
            var contrato=new Contrato("REC-1",titular.Id,plano.Id,100m,
                Periodicidade.Mensal,hoje,hoje.AddDays(15));
            var cliente=new AsaasClienteVinculo(titular.Id,null);
            cliente.VincularCliente("cus_recorrencia_teste");
            db.AddRange(plano,titular,contrato,cliente);
            await db.SaveChangesAsync();
            var semMensalidade=await svc.ConsultarAsync(contrato.Id,default);
            Check(semMensalidade?.Bloqueios.Contains("MensalidadesNaoGeradas")==true &&
                !semMensalidade.EmissaoAutorizada,
                "Contrato sem mensalidades nao habilita assinatura.");
            var mensal1=new Mensalidade(contrato,1);
            var mensal2=new Mensalidade(contrato,2);
            db.Mensalidades.AddRange(mensal1,mensal2);
            await db.SaveChangesAsync();

            var pronto=await svc.ConsultarAsync(contrato.Id,default);
            Check(pronto is {CicloAsaas:"MONTHLY",Valor:100m,
                MensalidadesConferidas:2,CalendarioConferido:true,
                EmissaoAutorizada:false,Estado:"AguardandoPoliticaEHomologacaoDaAssinatura"},
                "Contrato mensal com cliente Sandbox validado, mas sem liberar POST.");
            Check(pronto!.PrimeiroVencimento==contrato.PrimeiroVencimento,
                "Primeiro vencimento preservado conforme contrato.");
            Check(await db.AsaasCobrancas.CountAsync()==0 &&
                  await db.AsaasBaixas.CountAsync()==0 &&
                  await db.Pagamentos.CountAsync()==0,
                "Previa nao cria cobrancas, baixas ou pagamentos.");

            var reserva=new AsaasCobrancaVinculo(mensal1.Id,mensal1.Id,null,100m,
                mensal1.DataVencimento,"PIX");
            db.AsaasCobrancas.Add(reserva);await db.SaveChangesAsync();
            var comReserva=await svc.ConsultarAsync(contrato.Id,default);
            Check(comReserva?.Bloqueios.Contains("CobrancaAsaasPreexistente")==true &&
                comReserva.CalendarioConferido==false,
                "Cobranca mensal individual preexistente bloqueia recorrencia duplicada.");
            db.AsaasCobrancas.Remove(reserva);await db.SaveChangesAsync();

            var cancelada=new Mensalidade(contrato,3);
            cancelada.Cancelar(hoje);
            db.Mensalidades.Add(cancelada);await db.SaveChangesAsync();
            var divergente=await svc.ConsultarAsync(contrato.Id,default);
            Check(divergente?.Bloqueios.Contains("CalendarioOuValorDivergente")==true,
                "Mensalidade cancelada bloqueia nova recorrencia.");
            db.Mensalidades.Remove(cancelada);await db.SaveChangesAsync();

            contrato.Cancelar(hoje);
            await db.SaveChangesAsync();
            var contratoCancelado=await svc.ConsultarAsync(contrato.Id,default);
            Check(contratoCancelado?.Bloqueios.Contains("ContratoCancelado")==true,
                "Contrato cancelado bloqueia recorrencia.");

            var semClienteTitular=new Beneficiario("Sem cliente","11122233344",
                new DateTime(1985,1,1),plano.Id,hoje,hoje.AddYears(2));
            var semClienteContrato=new Contrato("REC-2",semClienteTitular.Id,
                plano.Id,100m,Periodicidade.Trimestral,hoje,hoje.AddDays(20));
            db.AddRange(semClienteTitular,semClienteContrato);
            db.Mensalidades.Add(new Mensalidade(semClienteContrato,1));
            await db.SaveChangesAsync();
            var semCliente=await svc.ConsultarAsync(semClienteContrato.Id,default);
            Check(semCliente?.Bloqueios.Contains("ClienteAsaasSandboxNaoVinculado")==true &&
                semCliente.CicloAsaas=="QUARTERLY",
                "Cliente ausente bloqueia recorrencia trimestral.");

            var oldTitular=new Beneficiario("Histórico","22233344455",
                new DateTime(1984,1,1),plano.Id,hoje,hoje.AddYears(2));
            var oldContrato=new Contrato("REC-3",oldTitular.Id,plano.Id,100m,
                Periodicidade.Anual,hoje.AddMonths(-2),hoje.AddMonths(-1));
            db.AddRange(oldTitular,oldContrato);
            db.Mensalidades.Add(new Mensalidade(oldContrato,1));
            await db.SaveChangesAsync();
            var historico=await svc.ConsultarAsync(oldContrato.Id,default);
            Check(historico?.Bloqueios.Contains("PrimeiroVencimentoHistorico")==true &&
                historico.CicloAsaas=="YEARLY",
                "Contrato historico nao migra automaticamente para assinatura.");

            cfg["Asaas:Environment"]="Production";
            Check(!svc.Habilitado &&
                await ctrl.Previa(contrato.Id,default)
                    is StatusCodeResult {StatusCode:503},
                "Production bloqueia previa de assinaturas Sandbox.");
            Console.WriteLine($"Previa recorrencia Asaas C# SQL: {checks} verificacoes.");
        }
        finally {await db.Database.EnsureDeletedAsync();}
    }
}
