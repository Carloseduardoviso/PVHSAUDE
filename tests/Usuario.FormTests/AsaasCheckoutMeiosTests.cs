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
        const string urlCartao = "https://sandbox.asaas.com/i/pagamento-teste";
        Check(AsaasCartaoFaturaPolicy.UrlSandboxSegura(urlCartao) == urlCartao,
            "Fatura hospedada Sandbox e aceita para cartao");
        foreach (var urlInsegura in new[]
        {
            "http://sandbox.asaas.com/i/pagamento-teste",
            "https://evil.example/i/pagamento-teste",
            "https://sandbox.asaas.com.evil.example/i/pagamento-teste",
            "https://sandbox.asaas.com@evil.example/i/pagamento-teste",
            "https://sandbox.asaas.com/redirect?to=https://evil.example",
            "https://sandbox.asaas.com/i/pagamento-teste?next=https://evil.example",
            "https://sandbox.asaas.com/i/pagamento-teste#redirecionar",
            "https://sandbox.asaas.com/i/../redirect",
            "https://sandbox.asaas.com/i/pagamento%2Fteste",
            "https://sandbox.asaas.com/i/curto".Replace("curto", "a"),
            "https://sandbox.asaas.com/"
        })
            Check(AsaasCartaoFaturaPolicy.UrlSandboxSegura(urlInsegura) is null,
                "Fatura de cartao insegura rejeitada");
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
                {
                    Check(resultado.LinhaDigitavel == fake.LinhaDigitavel &&
                        resultado.PixCopiaCola is null && resultado.PixQrCodeBase64 is null,
                        "Boleto exibe linha digitavel valida e nunca instrucoes PIX");
                    var linhaOriginal = fake.LinhaDigitavel;
                    Check(AsaasBoletoLinhaValidator.Valida(linhaOriginal),
                        "Boleto valido do exemplo oficial Asaas aceito");
                    fake.LinhaDigitavel = linhaOriginal[..9] + (linhaOriginal[9] == '9' ? "8" : "9") + linhaOriginal[10..];
                    Check((await checkout.ConsultarAsync(token, default))?.LinhaDigitavel is null,
                        "DV do primeiro campo adulterado nao e apresentado");
                    fake.LinhaDigitavel = linhaOriginal[..32] + (linhaOriginal[32] == '1' ? "2" : "1") + linhaOriginal[33..];
                    Check((await checkout.ConsultarAsync(token, default))?.LinhaDigitavel is null,
                        "DV geral do boleto adulterado nao e apresentado");
                    fake.LinhaDigitavel = "0019000009027592880002193297817018789000000500";
                    Check((await checkout.ConsultarAsync(token, default))?.LinhaDigitavel is null,
                        "Linha digitavel truncada nao e apresentada");
                    fake.LinhaDigitavel = linhaOriginal + "0";
                    Check((await checkout.ConsultarAsync(token, default))?.LinhaDigitavel is null,
                        "Boleto fora do formato bancario de 47 digitos bloqueado");
                    fake.LinhaDigitavel = linhaOriginal[..12] + "X" + linhaOriginal[13..];
                    Check((await checkout.ConsultarAsync(token, default))?.LinhaDigitavel is null,
                        "Caracteres nao numericos indevidos no boleto bloqueados");
                    fake.LinhaDigitavel = linhaOriginal;
                    Check((await checkout.ConsultarAsync(token, default))?.LinhaDigitavel == linhaOriginal,
                        "Linha digitavel original pode ser recuperada por GET");
                }
                else
                {
                    Check(resultado.LinhaDigitavel is null && resultado.PixCopiaCola is null &&
                        resultado.PixQrCodeBase64 is null,
                        "Cartao usa fatura hospedada sem dados ou instrucoes PIX");
                    using var corpo = System.Text.Json.JsonDocument.Parse(fake.UltimaCobrancaPostJson!);
                    var campos = corpo.RootElement;
                    Check(campos.GetProperty("billingType").GetString() == "CREDIT_CARD" &&
                        campos.TryGetProperty("customer", out _) &&
                        campos.TryGetProperty("externalReference", out _) &&
                        !campos.TryGetProperty("creditCard", out _) &&
                        !campos.TryGetProperty("creditCardHolderInfo", out _) &&
                        !campos.TryGetProperty("creditCardToken", out _) &&
                        !campos.TryGetProperty("installmentCount", out _),
                        "POST de cartao nao transmite numero, CVV, portador nem token");
                    fake.Url = "https://sandbox.asaas.com/i/pagamento-teste?next=https://evil.example";
                    var faturaInsegura = await checkout.ConsultarAsync(token, default);
                    Check(faturaInsegura?.UrlPagamento is null &&
                        faturaInsegura?.PixCopiaCola is null &&
                        faturaInsegura?.LinhaDigitavel is null,
                        "Checkout de cartao oculta URL com redirecionamento nao autorizado");
                    fake.Url = "https://sandbox.asaas.com/i/pagamento-teste";
                    Check((await checkout.ConsultarAsync(token, default))?.UrlPagamento == fake.Url,
                        "Fatura hospedada valida pode ser recuperada por GET");
                }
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
