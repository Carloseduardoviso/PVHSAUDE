using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasCheckoutPublicoTests
{
    private static void Check(bool result, string label)
    {
        if (!result) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
    private static async Task Reject<T>(Func<Task> action, string label) where T : Exception
    {
        try { await action(); throw new Exception("FAIL: " + label); }
        catch (T) { Console.WriteLine("PASS: " + label); }
    }
    public static async Task Run()
    {
        var name = "PVHSAUDE_AsaasPublico_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + name +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            await AsaasSandboxFinanceiroStrictTests.Mark(db);
            Check(db.Database.GetDbConnection().Database == name, "Checkout publico usa somente banco temporario");
            // Exemplo EMV/BR Code publicado na referencia oficial do Asaas.
            const string exemploAsaas = "00020101021226730014br.gov.bcb.pix2551pix-h.asaas.com/pixqrcode/cobv/pay_76575613967995145204000053039865802BR5905ASAAS6009Joinville61088922827162070503***63045E7A";
            Check(AsaasPixPayloadValidator.Valido(exemploAsaas),
                "BR Code dinamico de referencia oficial Asaas passa CRC/EMV");
            Check(!AsaasPixPayloadValidator.Valido(exemploAsaas[..^4] + "FFFF"),
                "CRC adulterado do exemplo oficial e rejeitado");
            var plano = new Plano("Plano publico", null, 99.90m, Periodicidade.Mensal, null);
            db.Planos.Add(plano);
            await db.SaveChangesAsync();

            IConfiguration Config(bool on, bool writes = true, bool checkout = true,
                bool enabled = true, string ambiente = "Sandbox", string chave = "$aact_hmlg_chave-simulada") =>
                new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Asaas:Enabled"] = enabled.ToString(), ["Asaas:Environment"] = ambiente,
                    ["Asaas:SandboxWritesEnabled"] = writes.ToString(),
                    ["Asaas:SandboxCheckoutEnabled"] = checkout.ToString(),
                    ["Asaas:SandboxPublicCheckoutEnabled"] = on.ToString(),
                    ["Asaas:ApiKey"] = chave,
                    ["Asaas:DatabaseIdentity"] = AsaasSandboxFinanceiroStrictTests.DbIdentity.ToString(),
                    ["Asaas:Sandbox:AccountIdentity"] = AsaasSandboxFinanceiroStrictTests.AccountIdentity.ToString(),
                    ["Asaas:Sandbox:RemoteAccountId"] = AsaasSandboxFinanceiroStrictTests.RemoteAccount
                }).Build();
            var handler = new FakeAsaas();
            using var http = new HttpClient(handler);
            await using var context = new Context(options, null!);
            AsaasCheckoutPublicoService Service(IConfiguration config)
            {
                var client = new AsaasSandboxOperacoesClient(http, config);
                var store = new AsaasCobrancaReservaStore(context);
                var checkout = new AsaasAdesaoCheckoutService(context, client, store,
                    new AsaasCobrancaOrquestrador(store, client, config), config);
                return new AsaasCheckoutPublicoService(context, checkout, client, config);
            }
            var service = Service(Config(true));
            var disabled = Service(Config(false));
            Check(service.Disponivel && !disabled.Disponivel,
                "Disponibilidade reflete opt-in publico efetivo do Sandbox");
            Check(!Service(Config(true, writes: false)).Disponivel &&
                !Service(Config(true, checkout: false)).Disponivel,
                "API nao anuncia checkout sem permissoes de escrita e adesao Sandbox");
            Check(!Service(Config(true, enabled: false)).Disponivel &&
                !Service(Config(true, ambiente: "Production")).Disponivel &&
                !Service(Config(true, chave: "")).Disponivel &&
                !Service(Config(true, chave: "$aact_prod_chave-simulada")).Disponivel &&
                !Service(Config(true, chave: "sem-prefixo")).Disponivel,
                "API nao anuncia checkout sem credencial homologacao ou com chave de producao");
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var outroToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var pedido = new IntencaoVendaEntradaVm
            {
                Nome = "Pessoa de Teste", Email = "teste@example.invalid", Telefone = "69999999999",
                Cpf = "529.982.247-25", DataNascimento = new DateTime(1995, 3, 12),
                PlanoId = plano.Id, QuantidadeDependentes = 0,
                Endereco = "Rua A, 100, Porto Velho, RO", Dependentes = "[]"
            };

            Check(AsaasCheckoutPublicoService.TokenValido(token) &&
                !AsaasCheckoutPublicoService.TokenValido("1234"),
                "Token publico exige 256 bits");
            await Reject<InvalidOperationException>(() => disabled.CriarAsync(token, pedido, default),
                "Endpoint publico so funciona com opt-in no Sandbox");
            Check(await db.IntencoesVenda.CountAsync() == 0 && handler.Calls.Count == 0,
                "Opt-in desabilitado nao cria pedido nem HTTP");

            var invalido = new IntencaoVendaEntradaVm
            {
                Nome = pedido.Nome, Email = pedido.Email, Telefone = pedido.Telefone,
                Cpf = pedido.Cpf, DataNascimento = DateTime.UtcNow.Date.AddYears(-16),
                PlanoId = pedido.PlanoId, Endereco = pedido.Endereco, Dependentes = "[]"
            };
            await Reject<ArgumentException>(() => service.CriarAsync(token, invalido, default),
                "Menor de idade nao pode contratar");
            invalido.DataNascimento = pedido.DataNascimento;
            invalido.QuantidadeDependentes = 1;
            await Reject<ArgumentException>(() => service.CriarAsync(token, invalido, default),
                "Dependentes inconsistentes nao geram cobranca");

            var created = await service.CriarAsync(token, pedido, default);
            Check(created.Token == token && created.ExpiraEmUtc > DateTime.UtcNow,
                "Pedido emite comprovante de recuperacao temporario");
            Check(await db.IntencoesVenda.CountAsync() == 1 &&
                await db.AcessosPublicosIntencao.CountAsync() == 1,
                "Pedido e acesso sao gravados juntos");
            var access = await db.AcessosPublicosIntencao.AsNoTracking().SingleAsync();
            Check(access.TokenHash != token && access.TokenHash.Length == 64 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).DataNascimento == pedido.DataNascimento,
                "Banco guarda hash, nao token bruto, e preserva nascimento");

            var replay = await service.CriarAsync(token, pedido, default);
            Check(replay.ExpiraEmUtc == created.ExpiraEmUtc &&
                await db.IntencoesVenda.CountAsync() == 1,
                "Reenvio com mesmo token nao duplica pedido");
            await Reject<InvalidOperationException>(() =>
            {
                var alterado = new IntencaoVendaEntradaVm
                {
                    Nome = "Outra pessoa", Email = pedido.Email, Telefone = pedido.Telefone,
                    Cpf = pedido.Cpf, DataNascimento = pedido.DataNascimento, PlanoId = pedido.PlanoId,
                    Endereco = pedido.Endereco, Dependentes = "[]"
                };
                return service.CriarAsync(token, alterado, default);
            }, "Token ja vinculado nao substitui dados da solicitacao");

            Check(await service.ConsultarAsync(outroToken, default) is null &&
                await service.EmitirAsync(outroToken, "PIX", default) is null,
                "Token alheio nao consulta nem cria cobranca");
            var consulta = await service.ConsultarAsync(token, default);
            Check(consulta?.Status == "AguardandoPagamento" && consulta?.Valor == 99.90m &&
                consulta?.UrlPagamento is null, "Consulta publica nao retorna CPF nem status ficticio");

            var emitted = await service.EmitirAsync(token, "PIX", default);
            Check(emitted?.UrlPagamento == "https://sandbox.asaas.com/i/pagamento-teste",
                "Checkout entrega apenas link seguro Sandbox");
            Check(emitted?.Meio == "PIX" && emitted.PixCopiaCola == "00020126300014br.gov.bcb.pix0108TESTE1235204000053039865802BR5908TESTEPIX6011PORTO VELHO62070503ABC63041869" &&
                !string.IsNullOrWhiteSpace(emitted.PixQrCodeBase64), "PIX retorna instrucao do Sandbox oficial");
            Check(handler.Calls.Count(x => x.Method == "POST") == 2 &&
                handler.Calls.Any(x => x.Method == "GET" && x.Path.EndsWith("/pixQrCode")),
                "Consulta precede criacao e instrucao PIX usa somente GET");
            var repeated = await service.EmitirAsync(token, "PIX", default);
            Check(repeated?.UrlPagamento == emitted?.UrlPagamento &&
                handler.Calls.Count(x => x.Method == "POST") == 2,
                "Consulta recupera URL sem repetir POST");
            handler.InvalidInstruction = true;
            var instrucaoInvalida = await service.ConsultarAsync(token, default);
            Check(instrucaoInvalida?.PixQrCodeBase64 is null &&
                instrucaoInvalida?.PixCopiaCola is null,
                "Payload PIX malformado nao e apresentado ao beneficiario");
            handler.InvalidInstruction = false;
            handler.PixCrcInvalido = true;
            var crcInvalido = await service.ConsultarAsync(token, default);
            Check(crcInvalido?.PixQrCodeBase64 is null && crcInvalido?.PixCopiaCola is null,
                "PIX com CRC adulterado nao e apresentado");
            handler.PixCrcInvalido = false;
            handler.ExpiracaoPix = DateTimeOffset.UtcNow.AddDays(-1).ToString("O");
            var pixVencido = await service.ConsultarAsync(token, default);
            Check(pixVencido?.PixCopiaCola is null && pixVencido?.PixQrCodeBase64 is null,
                "PIX expirado nao e apresentado");
            handler.ExpiracaoPix = DateTimeOffset.UtcNow.AddDays(1).ToString("O");
            Check((await service.ConsultarAsync(token, default))?.PixCopiaCola is not null,
                "PIX vigente com CRC valido e disponibilizado");
            var zonaAsaas = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
            handler.ExpiracaoPix = TimeZoneInfo.ConvertTime(
                DateTimeOffset.UtcNow.AddDays(-1), zonaAsaas).ToString("yyyy-MM-dd HH:mm:ss");
            Check((await service.ConsultarAsync(token, default))?.PixCopiaCola is null,
                "Formato de expiracao oficial sem fuso: PIX vencido ocultado");
            handler.ExpiracaoPix = TimeZoneInfo.ConvertTime(
                DateTimeOffset.UtcNow.AddDays(1), zonaAsaas).ToString("yyyy-MM-dd HH:mm:ss");
            Check((await service.ConsultarAsync(token, default))?.PixCopiaCola is not null,
                "Formato de expiracao oficial sem fuso: PIX vigente aceito");
            handler.ExpiracaoPix = null;
            handler.Base64NaoPng = true;
            var pixSemPng = await service.ConsultarAsync(token, default);
            Check(pixSemPng?.PixQrCodeBase64 is null &&
                pixSemPng?.PixCopiaCola == "00020126300014br.gov.bcb.pix0108TESTE1235204000053039865802BR5908TESTEPIX6011PORTO VELHO62070503ABC63041869",
                "Imagem PNG invalida oculta QR, mas preserva PIX Copia e Cola oficial");
            handler.Base64NaoPng = false;
            handler.SemImagemPix = true;
            var pixSemImagem = await service.ConsultarAsync(token, default);
            Check(pixSemImagem?.PixQrCodeBase64 is null &&
                pixSemImagem?.PixCopiaCola == "00020126300014br.gov.bcb.pix0108TESTE1235204000053039865802BR5908TESTEPIX6011PORTO VELHO62070503ABC63041869",
                "PIX sem imagem remota ainda disponibiliza o codigo de pagamento");
            handler.SemImagemPix = false;
            handler.PaymentStatus = "RECEIVED";
            var recebido = await service.ConsultarAsync(token, default);
            Check(recebido?.PixCopiaCola is null && recebido?.UrlPagamento is null,
                "Cobranca recebida nao exibe instrucoes PIX nem link reutilizavel");
            var emitidoAposRecebimento = await service.EmitirAsync(token, "PIX", default);
            Check(emitidoAposRecebimento?.UrlPagamento is null &&
                emitidoAposRecebimento?.PixCopiaCola is null,
                "Emissao repetida nao oferece link de cobranca ja recebida");
            handler.PaymentStatus = "PENDING";
            Check(await db.AsaasBaixas.CountAsync() == 0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                    StatusIntencaoVenda.AguardandoPagamento,
                "Abertura do pagamento nao aprova carteirinha");
            handler.Url = "https://evil.example/conta";
            Check((await service.ConsultarAsync(token, default))?.UrlPagamento is null,
                "URL de dominio nao autorizado nao e exibida");
            handler.Url = "https://sandbox.asaas.com/i/pagamento-teste";
            handler.BillingTypeOverride = "BOLETO";
            var emitidoDivergente = await service.EmitirAsync(token, "PIX", default);
            Check(emitidoDivergente?.UrlPagamento is null &&
                emitidoDivergente?.PixQrCodeBase64 is null,
                "Emissao repetida nao oferece fatura com modalidade Asaas divergente");
            handler.BillingTypeOverride = null;
            handler.Payer = "cus_divergente";
            Check((await service.ConsultarAsync(token, default))?.UrlPagamento is null &&
                (await service.ConsultarAsync(token, default))?.PixCopiaCola is null,
                "Consulta com pagador divergente oculta o link e instrucoes");
            handler.Payer = "cus_teste";
            handler.BillingTypeOverride = "BOLETO";
            var meioDivergente = await service.ConsultarAsync(token, default);
            Check(meioDivergente?.UrlPagamento is null && meioDivergente?.PixQrCodeBase64 is null,
                "Meio remoto divergente oculta link e instrucao PIX");
            handler.BillingTypeOverride = null;
            var consultaBoleto = await new AsaasSandboxOperacoesClient(http, Config(true))
                .ConsultarInstrucaoPagamentoAsync("pay_teste", "BOLETO", default);
            Check(consultaBoleto.LinhaDigitavel == handler.LinhaDigitavel &&
                consultaBoleto.PixCopiaCola is null, "Boleto retorna linha digitavel valida somente por GET");
            Check(handler.Calls.Count(x => x.Method == "POST") == 2,
                "Consulta de boleto nao cria cobranca adicional");

            await db.AcessosPublicosIntencao.ExecuteUpdateAsync(set =>
                set.SetProperty(x => x.ExpiraEmUtc, DateTime.UtcNow.AddMinutes(-1)));
            Check(await service.ConsultarAsync(token, default) is null &&
                await service.EmitirAsync(token, "PIX", default) is null,
                "Token expirado nao recupera ou emite cobranca");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    internal sealed record Call(string Method, string Path);
    internal sealed class FakeAsaas : HttpMessageHandler
    {
        public List<Call> Calls { get; } = [];
        public string Url { get; set; } = "https://sandbox.asaas.com/i/pagamento-teste";
        public string Payer { get; set; } = "cus_teste";
        public string? BillingTypeOverride { get; set; }
        public string PaymentStatus { get; set; } = "PENDING";
        public bool InvalidInstruction { get; set; }
        public bool Base64NaoPng { get; set; }
        public bool SemImagemPix { get; set; }
        public bool PixCrcInvalido { get; set; }
        public string? ExpiracaoPix { get; set; }
        public string LinhaDigitavel { get; set; } = "00190000090275928800021932978170187890000005000";
        public string? UltimaCobrancaPostJson { get; private set; }
        private string? paymentMethod;
        private bool clientExists;
        private bool paymentExists;
        private string paymentRef = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request)) return AsaasSandboxFinanceiroStrictTests.AccountResponse();
            Calls.Add(new Call(request.Method.Method, request.RequestUri!.AbsolutePath));
            string json;
            if (request.RequestUri.AbsolutePath.EndsWith("/customers"))
            {
                if (request.Method == HttpMethod.Get)
                    json = clientExists ? AsaasSandboxEmissaoStrictTests.EmptyList : AsaasSandboxEmissaoStrictTests.EmptyList;
                else
                {
                    using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                    json = JsonSerializer.Serialize(new {
                        id="cus_teste", externalReference=body.RootElement.GetProperty("externalReference").GetString(), notificationDisabled=true, deleted=false
                    });
                    clientExists = true;
                }
            }
            else if (request.RequestUri.AbsolutePath.EndsWith("/payments/pay_teste/pixQrCode"))
            {
                json = InvalidInstruction ? "{\"payload\":\"INVALID\",\"encodedImage\":\"nao-base64\"}"
                    : SemImagemPix ? "{\"payload\":\"00020126300014br.gov.bcb.pix0108TESTE1235204000053039865802BR5908TESTEPIX6011PORTO VELHO62070503ABC63041869\"}"
                    : "{\"payload\":\"00020126300014br.gov.bcb.pix0108TESTE1235204000053039865802BR5908TESTEPIX6011PORTO VELHO62070503ABC63041869\",\"encodedImage\":\"" +
                        Convert.ToBase64String(Base64NaoPng ? new byte[24] : Convert.FromBase64String(
                            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIHWP4z8DwHwAFgAI/ScL/nwAAAABJRU5ErkJggg==")) + "\"}";
                if (PixCrcInvalido) json = json.Replace("63041869", "63041868", StringComparison.Ordinal);
                if (ExpiracaoPix is not null)
                    json = json.Insert(json.Length - 1, ",\"expirationDate\":" +
                        JsonSerializer.Serialize(ExpiracaoPix));
            }
            else if (request.RequestUri.AbsolutePath.EndsWith("/payments/pay_teste/identificationField"))
            {
                json = JsonSerializer.Serialize(new { identificationField = LinhaDigitavel });
            }
            else if (request.RequestUri.AbsolutePath.EndsWith("/payments"))
            {
                if (request.Method == HttpMethod.Post)
                {
                    using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                    UltimaCobrancaPostJson = body.RootElement.GetRawText();
                    paymentRef = body.RootElement.GetProperty("externalReference").GetString()!;
                    paymentMethod = body.RootElement.GetProperty("billingType").GetString();
                    paymentExists = true;
                    json = Payment();
                }
                else json = paymentExists
                    ? AsaasSandboxFinanceiroStrictTests.List(Payment())
                    : AsaasSandboxEmissaoStrictTests.EmptyList;
            }
            else throw new InvalidOperationException("HTTP inesperado");
            return new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
        private string Payment() => JsonSerializer.Serialize(new {
            id="pay_teste", externalReference=paymentRef, status=PaymentStatus,
            value=99.90m, customer=Payer, billingType=BillingTypeOverride ?? paymentMethod, invoiceUrl=Url, deleted=false
        });
    }
}
