using System.Security.Claims;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasConsultaAdministrativaTests
{
    private static void Check(bool ok, string nome)
    {
        if (!ok) throw new Exception("FAIL: " + nome);
        Console.WriteLine("PASS: " + nome);
    }
    public static async Task Run()
    {
        var database = "PVHSAUDE_AsaasAdmin_" + Guid.NewGuid().ToString("N")[..10];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(db.Database.GetDbConnection().Database == database, "Banco de consulta administrativa isolado");
            var hoje = new DateTime(2026, 12, 7);
            var plano = new Plano("Consulta administrativa", null, 100m, Periodicidade.Mensal, null);
            var titular = new Beneficiario("Titular A", "00000000000", new DateTime(1990,1,1), plano.Id, hoje, hoje.AddYears(1));
            var outro = new Beneficiario("Titular B", "00000000001", new DateTime(1991,1,1), plano.Id, hoje, hoje.AddYears(1));
            var contrato = new Contrato("CONT-A", titular.Id, plano.Id, 100m, Periodicidade.Mensal, hoje, hoje.AddDays(10));
            var contratoOutro = new Contrato("CONT-B", outro.Id, plano.Id, 100m, Periodicidade.Mensal, hoje, hoje.AddDays(10));
            var parcela = new Mensalidade(contrato,1);
            var parcelaOutra = new Mensalidade(contratoOutro,1);
            var vinculada = new AsaasCobrancaVinculo(Guid.NewGuid(), parcela.Id, null, 100m, parcela.DataVencimento, "PIX");
            vinculada.VincularCobranca("pay_admin_teste");
            var externa = new AsaasCobrancaVinculo(Guid.NewGuid(), parcelaOutra.Id, null, 100m, parcelaOutra.DataVencimento, "BOLETO");
            externa.VincularCobranca("pay_outro_teste");
            var baixa = new AsaasBaixaFinanceira(vinculada, "evt_admin_confirmado");
            db.AddRange(plano,titular,outro,contrato,contratoOutro,parcela,parcelaOutra,vinculada,externa,baixa);
            await db.SaveChangesAsync();
            var consulta = new AsaasConsultaAdministrativaService(db);
            var encontrados = await consulta.ConsultarAsync(titular.Id, hoje, hoje.AddMonths(1),default);
            Check(encontrados.Count == 1 && encontrados[0].CobrancaAsaasId == "pay_admin_teste", "SQL isola por beneficiario");
            Check(encontrados[0].Confirmado && !encontrados[0].Estornado && encontrados[0].EventoConfirmacaoId == "evt_admin_confirmado", "Baixa confirmada exibida");
            Check((await consulta.ConsultarAsync(titular.Id, hoje.AddMonths(2), hoje.AddMonths(3),default)).Count == 0, "Filtro por vencimento aplicado no SQL");
            Check((await consulta.ConsultarAsync(outro.Id, hoje, hoje.AddMonths(1),default)).Single().CobrancaAsaasId == "pay_outro_teste", "Consulta de outro titular nao inclui primeira cobranca");
            baixa.Estornar("evt_admin_estorno");
            await db.SaveChangesAsync();
            var estornada = (await consulta.ConsultarAsync(titular.Id, hoje, hoje.AddMonths(1),default)).Single();
            Check(estornada.Estornado && estornada.EventoEstornoId == "evt_admin_estorno", "Estorno registrado exibido sem apagar baixa");
            try { await consulta.ConsultarAsync(Guid.Empty, hoje, hoje.AddMonths(1),default); throw new Exception("Filtro vazio aceito"); }
            catch (ArgumentException) { Console.WriteLine("PASS: filtro de titular obrigatorio"); }
            var controller = new FinanceiroController(null!,null!,null!,null!,null!);
            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[]{ new Claim(ClaimTypes.Role,"Comum"),new Claim(AcessoMenu.Claim,"Financeiro") },"teste")) } };
            Check(await controller.ConsultarCobrancasAsaas(titular.Id,hoje,hoje.AddMonths(1),consulta,default) is ForbidResult, "API bloqueia operador comum antes da consulta");
            controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.Role,"Gestor"),new Claim(AcessoMenu.Claim,"Financeiro")},"teste"));
            Check(await controller.ConsultarCobrancasAsaas(Guid.Empty,hoje,hoje.AddMonths(1),consulta,default) is BadRequestObjectResult, "API exige titular valido");
            Check(await controller.ConsultarCobrancasAsaas(titular.Id,hoje,hoje.AddMonths(1),consulta,default) is OkObjectResult, "Gestor autorizado consulta sem escrita");
            Check(await db.Pagamentos.AsNoTracking().CountAsync() == 0, "Consulta nao registra pagamento manual");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
