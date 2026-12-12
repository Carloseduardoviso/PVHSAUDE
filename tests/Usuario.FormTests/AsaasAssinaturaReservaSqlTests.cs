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

internal static class AsaasAssinaturaReservaSqlTests
{
    private static int checks;
    private static void Check(bool ok, string desc)
    {
        if (!ok) throw new Exception("FAIL: "+desc);
        Console.WriteLine("PASS: "+desc);checks++;
    }
    private static async Task Reject(Func<Task> action, string desc)
    {
        try {await action();}
        catch(InvalidOperationException){Check(true,desc);return;}
        throw new Exception("FAIL: "+desc);
    }
    public static async Task Run()
    {
        var nome="PVH_AsaasAssinatura_"+Guid.NewGuid().ToString("N")[..8];
        var opts=new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database="+nome+
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg=new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string,string?>{
                ["Asaas:Enabled"]="true",["Asaas:Environment"]="Sandbox",
                ["Asaas:Sandbox:RecurringReviewEnabled"]="true",
                ["Asaas:Sandbox:RecurringReservationEnabled"]="false"
            }).Build();
        await using var db=new Context(opts,null!);
        try
        {
            await db.Database.MigrateAsync();
            var previa=new AsaasAssinaturaRecorrenciaPreviaService(db,cfg);
            var reserva=new AsaasAssinaturaReservaService(db,previa,cfg);
            Check(!reserva.Habilitado,"Reserva desativada por default, mesmo com previa ativa.");
            await Reject(()=>reserva.PrepararAsync(Guid.NewGuid(),default),
                "Flag independente impede gravacao.");
            cfg["Asaas:Sandbox:RecurringReservationEnabled"]="true";
            Check(reserva.Habilitado,"Opt-in habilita apenas reserva SQL sem POST Asaas.");
            await Reject(()=>reserva.PrepararAsync(Guid.NewGuid(),default),
                "Contrato inexistente nao pode ser reservado.");

            var hoje=DateTime.UtcNow.Date;
            var plano=new Plano("Plano assinatura SQL",null,100m,Periodicidade.Mensal,null);
            var titular=new Beneficiario("Titular assinatura SQL","52998224725",
                new DateTime(1980,1,1),plano.Id,hoje,hoje.AddYears(2));
            var contrato=new Contrato("ASS-RES-1",titular.Id,plano.Id,
                100m,Periodicidade.Mensal,hoje,hoje.AddDays(20));
            var cliente=new AsaasClienteVinculo(titular.Id,null);
            cliente.VincularCliente("cus_assinatura_sql");
            db.AddRange(plano,titular,contrato,cliente,
                new Mensalidade(contrato,1),new Mensalidade(contrato,2));
            await db.SaveChangesAsync();

            var registro=await reserva.PrepararAsync(contrato.Id,default);
            Check(registro.Estado=="Preparada" &&
                registro.AssinaturaAsaasId is null &&
                registro.ReferenciaExterna=="pvh-sub-"+contrato.Id.ToString("N"),
                "Reserva duravel e deterministica sem assinatura remota.");
            var segunda=await reserva.PrepararAsync(contrato.Id,default);
            Check(registro.Id==segunda.Id && await db.AsaasAssinaturas.CountAsync()==1,
                "Reentrada retorna mesmo registro, sem duplicacao.");
            var bloqueada=await previa.ConsultarAsync(contrato.Id,default);
            Check(bloqueada?.Bloqueios.Contains("AssinaturaLocalPreexistente")==true,
                "Previa acusa reserva existente em vez de oferecer nova assinatura.");

            var controller=new AsaasAssinaturasAdminController(previa,reserva){
                ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext()}
            };
            ClaimsPrincipal User(string role,bool menu,bool valid) =>
                new(new ClaimsIdentity(new[]{
                    new Claim(ClaimTypes.Role,role),
                    new Claim(ClaimTypes.NameIdentifier,
                        valid?Guid.NewGuid().ToString():"invalido")
                }.Concat(menu?[new Claim(AcessoMenu.Claim,"Financeiro")]:
                    Array.Empty<Claim>()),"Teste"));
            controller.HttpContext.User=User("Comum",true,true);
            Check(await controller.Preparar(contrato.Id,default) is ForbidResult,
                "Usuario comum nao prepara assinatura.");
            controller.HttpContext.User=User("Administrador",false,true);
            Check(await controller.CancelarRascunho(contrato.Id,
                new("Justificativa valida de cancelamento"),default) is ForbidResult,
                "Cancelamento exige permissao financeira.");
            controller.HttpContext.User=User("Administrador",true,false);
            Check(await controller.Preparar(contrato.Id,default) is UnauthorizedResult,
                "Identidade invalida bloqueia gravacao.");
            controller.HttpContext.User=User("Administrador",true,true);
            Check(await controller.CancelarRascunho(contrato.Id,new("curto"),default)
                is BadRequestResult,"Justificativa insuficiente rejeitada.");
            Check(await controller.Preparar(contrato.Id,default) is OkObjectResult,
                "Administrador autorizado consulta reserva ja existente.");
            var cancelado=await controller.CancelarRascunho(contrato.Id,
                new("Cancelamento de teste com justificativa"),default);
            Check(cancelado is NoContentResult &&
                registro.Estado=="CanceladaLocalmente" &&
                registro.CanceladoEmUtc.HasValue &&
                registro.ResponsavelCancelamentoId.HasValue,
                "Cancelamento do rascunho fica auditado no banco.");
            await Reject(()=>reserva.CancelarPreparadaAsync(contrato.Id,
                Guid.NewGuid(),"Outro cancelamento suficiente",default),
                "Nao e permitido cancelar duas vezes ou reabrir.");
            var retornado=await reserva.PrepararAsync(contrato.Id,default);
            Check(retornado.Estado=="CanceladaLocalmente" &&
                await db.AsaasAssinaturas.CountAsync()==1,
                "Rascunho cancelado nunca permite criar outra referencia por retry.");

            var segundoContrato=new Contrato("ASS-RES-2",titular.Id,plano.Id,
                100m,Periodicidade.Mensal,hoje,hoje.AddDays(25));
            db.Contratos.Add(segundoContrato);
            db.Mensalidades.Add(new Mensalidade(segundoContrato,1));
            await db.SaveChangesAsync();
            var tentativa=await reserva.PrepararAsync(segundoContrato.Id,default);
            tentativa.MarcarTentativaRemota();
            await db.SaveChangesAsync();
            await Reject(()=>reserva.CancelarPreparadaAsync(segundoContrato.Id,
                Guid.NewGuid(),"Cancelamento depois de tentativa",default),
                "Registro possivelmente remoto nao pode ser cancelado localmente.");
            tentativa.VincularRemoto("sub_teste_1");
            await db.SaveChangesAsync();
            Check(tentativa.Estado=="Vinculada" &&
                tentativa.AssinaturaAsaasId=="sub_teste_1" &&
                tentativa.VinculadoEmUtc.HasValue,
                "Estado vinculado preserva identificador Asaas unico.");
            await Reject(()=>Task.Run(()=>tentativa.VincularRemoto("sub_diferente")),
                "Substituicao de assinatura remota e proibida.");
            await Reject(()=>Task.Run(()=>tentativa.RegistrarCancelamentoLocal(
                Guid.NewGuid(),"Cancelamento de assinatura vinculada")),
                "Cancelamento remoto requer conciliacao supervisionada.");
            cfg["Asaas:Environment"]="Production";
            Check(!reserva.Habilitado &&
                await controller.Preparar(contrato.Id,default)
                is StatusCodeResult{StatusCode:503},
                "Production nao oferece reserva de Sandbox.");
            Check(await db.AsaasCobrancas.CountAsync()==0 &&
                await db.AsaasBaixas.CountAsync()==0 &&
                await db.Pagamentos.CountAsync()==0,
                "Nenhuma cobranca, baixa financeira ou pagamento foi criado.");
            Console.WriteLine($"Reserva assinatura C# SQL: {checks} verificacoes.");
        }
        finally {await db.Database.EnsureDeletedAsync();}
    }
}
