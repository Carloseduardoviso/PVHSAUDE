using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Entities;

internal static class AsaasPersistenciaTests
{
    public static void Run()
    {
        static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception("FAIL: " + description);
            Console.WriteLine("PASS: " + description);
        }
        static void Reject<T>(Action operation, string description) where T : Exception
        {
            try { operation(); throw new Exception("FAIL: " + description); }
            catch (T) { Console.WriteLine("PASS: " + description); }
        }

        Reject<ArgumentException>(() => new AsaasClienteVinculo(null, null), "Asaas exige responsavel financeiro");
        Reject<ArgumentException>(() => new AsaasClienteVinculo(Guid.NewGuid(), Guid.NewGuid()), "Asaas nao mistura beneficiario e intencao");
        var idProduction = Guid.NewGuid();
        var clienteProduction = AsaasClienteVinculo.CriarParaAmbiente("Production", null, idProduction);
        var cobrancaProduction = AsaasCobrancaVinculo.CriarParaAmbiente("Production", idProduction,
            null, idProduction, 20m, new DateTime(2027, 1, 15), "PIX");
        Check(clienteProduction.AmbienteAsaas == "Production" && clienteProduction.ClienteAsaasId is null,
            "Novo cliente Production inicia sem vinculo externo");
        Check(cobrancaProduction.AmbienteAsaas == "Production" && cobrancaProduction.CobrancaAsaasId is null &&
            cobrancaProduction.Estado == "Pendente" && cobrancaProduction.ReferenciaExterna == "pvh-" + idProduction.ToString("N"),
            "Nova reserva Production inicia pendente com referencia deterministica");
        Reject<InvalidOperationException>(() => clienteProduction.ExigirAmbiente("Sandbox"),
            "Cliente Production bloqueado em Sandbox");
        Reject<InvalidOperationException>(() => cobrancaProduction.ExigirAmbiente("Sandbox"),
            "Cobranca Production bloqueada em Sandbox");
        Reject<ArgumentException>(() => AsaasClienteVinculo.CriarParaAmbiente("production", null, idProduction),
            "Ambiente invalido rejeitado na fabrica de cliente");
        Reject<ArgumentException>(() => AsaasCobrancaVinculo.CriarParaAmbiente("", idProduction, null, idProduction,
            20m, new DateTime(2027, 1, 15), "PIX"), "Ambiente invalido rejeitado na fabrica de cobranca");
        Reject<ArgumentException>(() => AsaasCobrancaVinculo.CriarParaAmbiente("Production", Guid.Empty, null, idProduction,
            20m, new DateTime(2027, 1, 15), "PIX"), "Origem invalida rejeitada em Production");
        var cliente = new AsaasClienteVinculo(Guid.NewGuid(), null);
        cliente.ExigirAmbiente("Sandbox");
        Reject<InvalidOperationException>(() => cliente.ExigirAmbiente("Production"),
            "Vinculo de cliente bloqueia ambiente divergente");
        cliente.VincularCliente("cus_sandbox");
        Check(cliente.ClienteAsaasId == "cus_sandbox", "Asaas identifica cliente externo");
        Reject<InvalidOperationException>(() => cliente.VincularCliente("cus_outro"), "Asaas impede troca silenciosa do cliente");

        var solicitacao = Guid.NewGuid();
        var cobranca = new AsaasCobrancaVinculo(solicitacao, Guid.NewGuid(), null, 29.90m,
            new DateTime(2027, 1, 15), "PIX");
        Check(cobranca.ReferenciaExterna == "pvh-" + solicitacao.ToString("N"), "Asaas referencia externa deterministica");
        cobranca.ExigirAmbiente("Sandbox");
        Reject<InvalidOperationException>(() => cobranca.ExigirAmbiente("Production"),
            "Vinculo de cobranca bloqueia ambiente divergente");
        cobranca.MarcarResultadoIncerto();
        Check(cobranca.Estado == "ReconciliacaoPendente", "Timeout exige reconciliacao antes de repetir criacao");
        cobranca.VincularCobranca("pay_sandbox");
        Check(cobranca.CobrancaAsaasId == "pay_sandbox" && cobranca.Estado == "Criada", "Asaas vincula resultado reconciliado");
        Reject<InvalidOperationException>(() => cobranca.VincularCobranca("pay_diferente"), "Asaas impede substituicao de cobranca");
        Reject<ArgumentException>(() => new AsaasCobrancaVinculo(Guid.NewGuid(), null, null, 10m,
            new DateTime(2027, 1, 15), "PIX"), "Asaas exige origem da cobranca");
        Reject<ArgumentException>(() => new AsaasCobrancaVinculo(Guid.NewGuid(), Guid.NewGuid(), null, 10m,
            new DateTime(2027, 1, 15), "CASH"), "Asaas restringe meios de pagamento");

        var evento = new AsaasEventoWebhook("evt_sandbox", "PAYMENT_RECEIVED", "pay_sandbox");
        evento.ExigirAmbiente("Sandbox");
        Reject<InvalidOperationException>(() => evento.ExigirAmbiente("Production"),
            "Evento de webhook bloqueia ambiente divergente");
        var baixa = new AsaasBaixaFinanceira(cobranca, "evt_sandbox");
        baixa.ExigirAmbiente("Sandbox");
        Reject<InvalidOperationException>(() => baixa.ExigirAmbiente("Production"),
            "Baixa financeira bloqueia ambiente divergente");
        evento.ConfirmarProcessamento();
        Reject<InvalidOperationException>(() => evento.ConfirmarProcessamento(), "Asaas impede processar evento novamente");

        var options = new DbContextOptionsBuilder<Context>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=PVHSAUDE_Asaas_Modelo_SemConexao;Integrated Security=True;").Options;
        using var context = new Context(options, null!);
        var cobrancaEntity = context.Model.FindEntityType(typeof(AsaasCobrancaVinculo))!;
        var clienteEntity = context.Model.FindEntityType(typeof(AsaasClienteVinculo))!;
        var eventoEntity = context.Model.FindEntityType(typeof(AsaasEventoWebhook))!;
        static bool Unique(Microsoft.EntityFrameworkCore.Metadata.IEntityType entity, string property) =>
            entity.GetIndexes().Any(i => i.IsUnique && i.Properties.Count == 1 && i.Properties[0].Name == property);
        Check(Unique(cobrancaEntity, nameof(AsaasCobrancaVinculo.SolicitacaoId)), "Indice unico por solicitacao");
        Check(Unique(cobrancaEntity, nameof(AsaasCobrancaVinculo.MensalidadeId)), "Indice unico por mensalidade");
        Check(Unique(cobrancaEntity, nameof(AsaasCobrancaVinculo.CobrancaAsaasId)), "Indice unico por cobranca externa");
        Check(Unique(clienteEntity, nameof(AsaasClienteVinculo.BeneficiarioId)), "Indice unico de cliente do beneficiario");
        Check(eventoEntity.FindPrimaryKey()!.Properties.Single().Name == nameof(AsaasEventoWebhook.EventoId),
            "Webhook deduplicado pelo ID do evento");
    }
}
