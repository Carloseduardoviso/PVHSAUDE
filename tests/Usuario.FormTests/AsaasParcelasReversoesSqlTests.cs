using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelasReversoesSqlTests
{
    private static int checks;
    private static void Check(bool ok, string descricao)
    {
        if (!ok) throw new Exception("FAIL: " + descricao);
        checks++;
        Console.WriteLine("PASS: " + descricao);
    }

    private static async Task Reject(Func<Task> act, string descricao)
    {
        try { await act(); }
        catch (InvalidOperationException) { Check(true, descricao); return; }
        throw new Exception("FAIL: " + descricao);
    }

    public static async Task Run()
    {
        var banco = "PVH_AsaasReversoes_" + Guid.NewGuid().ToString("N")[..8];
        var opts = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + banco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Asaas:Environment"] = "Sandbox",
                ["Asaas:Enabled"] = "true",
                ["Asaas:SandboxWebhooksEnabled"] = "true",
                ["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"] = "true",
                ["Asaas:Parcelamento:CardRiskPreviewSandboxEnabled"] = "true",
                ["Asaas:ApiKey"] = "$aact_hmlg_CHAVE_FICTICIA_SEM_ACESSO"
            }).Build();
        await using var db = new Context(opts, null!);
        try
        {
            await db.Database.MigrateAsync();
            var plano = new Plano("Plano reversoes", null, 100m,
                Periodicidade.Mensal, null);
            var adesao = new IntencaoVenda("Teste reversoes", "reversoes@example.invalid",
                "69999999999", "52998224725", plano.Id, plano.Nome,
                plano.Valor, 0, "Endereco de teste", "");
            var cliente = new AsaasClienteVinculo(null, adesao.Id);
            cliente.VincularCliente("cus_reversoes");
            db.AddRange(plano, adesao, cliente);
            await db.SaveChangesAsync();

            var vinculo = new AsaasCobrancaVinculo(adesao.Id, null, adesao.Id, 100m,
                DateTime.UtcNow.Date.AddDays(5), "CREDIT_CARD");
            vinculo.ConfigurarParcelamento(3, 100m, 100m, "v1");
            vinculo.MarcarResultadoIncerto();
            vinculo.VincularCobranca("pay_reversoes_1");
            vinculo.VincularParcelamentoAsaas("ins_reversoes");
            db.AsaasCobrancas.Add(vinculo);
            await db.SaveChangesAsync();
            var ledger = new AsaasParcelasControleService(db);
            await ledger.RegistrarGrupoConferidoAsync(vinculo.Id,
                [
                    new("pay_reversoes_1", 1, 33.33m),
                    new("pay_reversoes_2", 2, 33.33m),
                    new("pay_reversoes_3", 3, 33.34m)
                ], default);

            var mock = new MockPagamento(vinculo.ReferenciaExterna);
            using var http = new HttpClient(mock);
            var svc = new AsaasParcelasConciliador(
                db, new AsaasSandboxOperacoesClient(http, cfg), cfg);
            var risco = new AsaasParcelasRiscoCarteirinhaService(db, cfg,
                new AsaasParcelasElegibilidadeService(db, cfg));
            async Task Evento(string id, string tipo, int num)
            {
                mock.Numero = num;
                mock.PagamentoId = "pay_reversoes_" + num;
                mock.Valor = num == 3 ? 33.34m : 33.33m;
                db.AsaasEventos.Add(new AsaasEventoWebhook(id, tipo, mock.PagamentoId));
                await db.SaveChangesAsync();
            }
            async Task<AsaasParcelaControle> Parcela(int num) =>
                await db.AsaasParcelas.AsNoTracking().SingleAsync(x =>
                    x.AsaasCobrancaVinculoId == vinculo.Id && x.Numero == num);
            async Task<bool> Processado(string id) =>
                (await db.AsaasEventos.AsNoTracking()
                    .SingleAsync(x => x.EventoId == id)).ProcessadoEmUtc.HasValue;

            // O refund pode chegar antes do webhook de confirmacao.
            await Evento("evt_refund_antes", "PAYMENT_REFUNDED", 1);
            mock.Status = "RECEIVED";
            Check(!await svc.ConciliarAsync("evt_refund_antes", default) &&
                  (await Parcela(1)).Estado == "Pendente" &&
                  !await Processado("evt_refund_antes"),
                "Webhook isolado sem status REFUNDED nao altera o saldo.");
            mock.Status = "REFUNDED";
            Check(await svc.ConciliarAsync("evt_refund_antes", default),
                "Estorno remoto autenticado sem confirmacao anterior e conciliado.");
            var p1 = await Parcela(1);
            Check(p1.Estado == "Estornada" &&
                  p1.EventoConfirmacaoId is null &&
                  p1.EventoEstornoId == "evt_refund_antes" &&
                  p1.EstornadoEmUtc.HasValue &&
                  await Processado("evt_refund_antes"),
                "Estorno antecipado conserva a prova e nao cria recebimento ficticio.");
            Check(!await svc.ConciliarAsync("evt_refund_antes", default),
                "Reentrega com mesmo ID de estorno e idempotente.");
            await Evento("evt_refund_novo_id", "PAYMENT_REFUNDED", 1);
            Check(await svc.ConciliarAsync("evt_refund_novo_id", default) &&
                  (await Parcela(1)).EventoEstornoId == "evt_refund_antes",
                "Novo ID de refund e consumido sem sobrescrever prova original.");
            await Evento("evt_recebido_antigo", "PAYMENT_RECEIVED", 1);
            Check(!await svc.ConciliarAsync("evt_recebido_antigo", default) &&
                  !await Processado("evt_recebido_antigo") &&
                  (await Parcela(1)).Estado == "Estornada",
                "Recebimento atrasado nao ressuscita parcela estornada.");

            // Fluxo oficial de chargeback perdido: pedido, depois estorno.
            await Evento("evt_confirmar_2", "PAYMENT_CONFIRMED", 2);
            mock.Status = "CONFIRMED";
            Check(await svc.ConciliarAsync("evt_confirmar_2", default),
                "Confirmacao autenticada da segunda parcela.");
            await Evento("evt_chargeback_2", "PAYMENT_CHARGEBACK_REQUESTED", 2);
            mock.Status = "CHARGEBACK_REQUESTED";
            Check(await svc.ConciliarAsync("evt_chargeback_2", default),
                "Disputa autenticada preserva recebimento anterior.");
            await Evento("evt_refund_chargeback_2", "PAYMENT_REFUNDED", 2);
            mock.Status = "RECEIVED";
            Check(!await svc.ConciliarAsync("evt_refund_chargeback_2", default) &&
                  (await Parcela(2)).Estado == "Chargeback",
                "Estorno anunciado, mas nao comprovado remotamente, e recusado.");
            mock.Status = "REFUNDED";
            Check(await svc.ConciliarAsync("evt_refund_chargeback_2", default),
                "Chargeback concluido por estorno remoto avanca para Estornada.");
            var p2 = await Parcela(2);
            Check(p2.Estado == "Estornada" &&
                  p2.EventoConfirmacaoId == "evt_confirmar_2" &&
                  p2.EventoChargebackId == "evt_chargeback_2" &&
                  p2.EventoEstornoId == "evt_refund_chargeback_2" &&
                  p2.ConfirmadoEmUtc.HasValue &&
                  p2.ChargebackEmUtc.HasValue && p2.EstornadoEmUtc.HasValue,
                "Provas de confirmacao, disputa e estorno permanecem auditaveis.");
            var elegibilidade = await new AsaasParcelasElegibilidadeService(db, cfg)
                .AvaliarAsync(vinculo.Id, default);
            Check(elegibilidade.EventosIntegro &&
                  elegibilidade.ParcelasEstornadas == 2 &&
                  elegibilidade.ValorRecebido == 0m &&
                  !elegibilidade.TodasRecebidas &&
                  !elegibilidade.LiberacaoAutomaticaAutorizada,
                "Estornos finais mantem ledger integro, sem quitacao ou carteirinha.");
            var riscoHistorico = await risco.AvaliarAsync(vinculo.Id, default);
            Check(riscoHistorico.Classificacao == "BloqueioPreventivoSugeridoChargeback" &&
                  riscoHistorico.ParcelasComHistoricoChargeback == 1 &&
                  riscoHistorico.ParcelasEmChargeback == 0 &&
                  !riscoHistorico.ReativacaoAutomaticaAutorizada &&
                  !riscoHistorico.SuspensaoAutomaticaAutorizada,
                "Historico de chargeback prevalece mesmo depois do estorno.");

            // Em disputa vencida, recebimento posterior pode significar reversao;
            // nao reativar automaticamente sem prova transacional da reversao.
            await Evento("evt_chargeback_3", "PAYMENT_CHARGEBACK_REQUESTED", 3);
            mock.Status = "CHARGEBACK_REQUESTED";
            Check(await svc.ConciliarAsync("evt_chargeback_3", default),
                "Terceira parcela entra em disputa a partir de Pendente.");
            await Evento("evt_reversao_pendente", "PAYMENT_AWAITING_CHARGEBACK_REVERSAL", 3);
            mock.Status = "AWAITING_CHARGEBACK_REVERSAL";
            int gets = mock.Gets;
            Check(!await svc.ConciliarAsync("evt_reversao_pendente", default) &&
                  !await Processado("evt_reversao_pendente") && mock.Gets == gets,
                "Aviso de reversao permanece pendente de verificacao, sem reativar saldo.");
            await Evento("evt_retorno_credito", "PAYMENT_RECEIVED", 3);
            mock.Status = "RECEIVED";
            await Reject(() => svc.ConciliarAsync("evt_retorno_credito", default),
                "Recebimento pos-chargeback nao limpa disputa sem prova de reversao.");
            Check((await Parcela(3)).Estado == "Chargeback" &&
                  !await Processado("evt_retorno_credito"),
                "Falha de reativacao reverte transacao e preserva eventos pendentes.");
            await Evento("evt_estorno_parcial", "PAYMENT_PARTIALLY_REFUNDED", 3);
            gets = mock.Gets;
            Check(!await svc.ConciliarAsync("evt_estorno_parcial", default) &&
                  mock.Gets == gets && !await Processado("evt_estorno_parcial"),
                "Estorno parcial nao e tratado como estorno total.");
            await Evento("evt_estorno_em_andamento", "PAYMENT_REFUND_IN_PROGRESS", 3);
            Check(!await svc.ConciliarAsync("evt_estorno_em_andamento", default) &&
                  !await Processado("evt_estorno_em_andamento"),
                "Estorno em andamento nao e contabilizado como estorno concluido.");

            Check(mock.Posts == 0 &&
                  await db.AsaasBaixas.CountAsync() == 0 &&
                  (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                      StatusIntencaoVenda.AguardandoPagamento,
                "Nenhum POST Asaas, baixa, quitacao ou modificacao de carteirinha.");
            cfg["Asaas:Environment"] = "Production";
            gets = mock.Gets;
            await Reject(() => svc.ConciliarAsync("evt_recebido_antigo", default),
                "Ambiente Production bloqueia conciliacao de estornos Sandbox.");
            Check(mock.Gets == gets, "Bloqueio Production ocorre antes do GET.");
            Console.WriteLine($"Reversoes Asaas SQL e HTTP mock: {checks} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class MockPagamento(string referencia) : HttpMessageHandler
    {
        public string PagamentoId { get; set; } = "pay_reversoes_1";
        public int Numero { get; set; } = 1;
        public decimal Valor { get; set; } = 33.33m;
        public string Status { get; set; } = "PENDING";
        public int Gets { get; private set; }
        public int Posts { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method != HttpMethod.Get)
            {
                Posts++;
                throw new InvalidOperationException("HTTP de escrita proibido no mock.");
            }
            Gets++;
            if (!request.RequestUri!.AbsolutePath.EndsWith("/payments/" + PagamentoId,
                    StringComparison.Ordinal))
                throw new InvalidOperationException("Pagamento diferente do registrado.");
            var json = new
            {
                id = PagamentoId, installment = "ins_reversoes",
                installmentNumber = Numero, value = Valor,
                customer = "cus_reversoes", externalReference = referencia,
                billingType = "CREDIT_CARD", status = Status
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(json),
                    Encoding.UTF8, "application/json")
            });
        }
    }
}
