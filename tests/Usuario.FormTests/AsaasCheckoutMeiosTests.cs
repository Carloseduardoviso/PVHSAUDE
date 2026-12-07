using System.Security.Cryptography;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasCheckoutMeiosTests
{
    private static void Check(bool valor, string descricao)
    {
        if (!valor) throw new Exception("FAIL: " + descricao);
        Console.WriteLine("PASS: " + descricao);
    }

    public static async Task Run()
    {
        foreach (var meio in new[] { "BOLETO", "CREDIT_CARD" })
        {
            var banco = "PVHSAUDE_Meio_" + Guid.NewGuid().ToString("N")[..9];
            var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
                "Server=(localdb)\\MSSQLLocalDB;Database=" + banco +
                ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
            await using var db = new Context(options, null!);
            try
            {
                await db.Database.MigrateAsync();
                var plano = new Plano("Plano teste " + meio, null, 99.90m,
                    Periodicidade.Mensal, null);
                db.Planos.Add(plano);
                await db.SaveChangesAsync();
                var config = new ConfigurationBuilder().AddInMemoryCollection(
                    new Dictionary<string,string?> {
                        ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                        ["Asaas:SandboxWritesEnabled"] = "true",
                        ["Asaas:SandboxCheckoutEnabled"] = "true",
                        ["Asaas:SandboxPublicCheckoutEnabled"] = "true",
                        ["Asaas:ApiKey"] = "$aact_hmlg_chave-mock-nao-real"
                    }).Build();
                var fake = new AsaasCheckoutPublicoTests.FakeAsaas();
                using var http = new HttpClient(fake);
                await using var context = new Context(options, null!);
                var client = new AsaasSandboxOperacoesClient(http, config);
                var reserva = new AsaasCobrancaReservaStore(context);
                var adesao = new AsaasAdesaoCheckoutService(context, client, reserva,
                    new AsaasCobrancaOrquestrador(reserva, client, config), config);
                var checkout = new AsaasCheckoutPublicoService(context, adesao, client, config);
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                var dados = new IntencaoVendaEntradaVm {
                    Nome = "Pessoa de Teste", Email = "teste@example.invalid",
                    Telefone = "69999999999", Cpf = "529.982.247-25",
                    DataNascimento = new DateTime(1995,3,12), PlanoId = plano.Id,
                    QuantidadeDependentes = 0,
                    Endereco = "Rua A, 100, Porto Velho, RO", Dependentes = "[]"
                };
                await checkout.CriarAsync(token, dados, default);
                var resultado = await checkout.EmitirAsync(token, meio, default)
                    ?? throw new Exception("Checkout nao retornou cobranca " + meio);
                Check(resultado.Meio == meio &&
                    resultado.UrlPagamento == "https://sandbox.asaas.com/i/pagamento-teste",
                    meio + " retorna somente link oficial do Sandbox");
                if (meio == "BOLETO")
                    Check(resultado.LinhaDigitavel?.StartsWith("12345") == true &&
                        resultado.PixCopiaCola is null && resultado.PixQrCodeBase64 is null,
                        "Boleto exibe linha digitavel e nunca instrucoes PIX");
                else
                    Check(resultado.LinhaDigitavel is null && resultado.PixCopiaCola is null &&
                        resultado.PixQrCodeBase64 is null,
                        "Cartao usa checkout hospedado sem coletar dados ou exibir QR");
                fake.BillingTypeOverride = meio == "BOLETO" ? "PIX" : "BOLETO";
                var consultaDivergente = await checkout.ConsultarAsync(token, default);
                Check(consultaDivergente?.UrlPagamento is null &&
                    consultaDivergente?.LinhaDigitavel is null &&
                    consultaDivergente?.PixCopiaCola is null,
                    meio + " esconde fatura quando modalidade do Asaas diverge da reserva");
                fake.BillingTypeOverride = null;
                var repetida = await checkout.EmitirAsync(token, meio, default);
                Check(repetida?.UrlPagamento == resultado?.UrlPagamento &&
                    fake.Calls.Count(x => x.Method == "POST") == 2 &&
                    await context.AsaasCobrancas.CountAsync() == 1,
                    meio + " reusa cobranca sem POST duplicado");
                var outroMeio = meio == "BOLETO" ? "PIX" : "BOLETO";
                try
                {
                    await checkout.EmitirAsync(token, outroMeio, default);
                    throw new Exception("FAIL: reemissao alterou meio " + meio);
                }
                catch (InvalidOperationException)
                {
                    Console.WriteLine("PASS: " + meio + " bloqueia reemissao em meio diferente");
                }
                Check(fake.Calls.Count(x => x.Method == "POST") == 2 &&
                    await context.AsaasBaixas.CountAsync() == 0,
                    meio + " nao faz baixa nem ativa pagamento pela abertura da fatura");
            }
            finally { await db.Database.EnsureDeletedAsync(); }
        }
    }
}
