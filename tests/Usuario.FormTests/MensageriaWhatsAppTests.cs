using Microsoft.Extensions.DependencyInjection;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Infra.Ioc;

internal static class MensageriaWhatsAppTests
{
    public static async Task Run()
    {
        var servicos = new ServiceCollection().AddApplicationServices();
        using var provider = servicos.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var mensageria = scope.ServiceProvider.GetRequiredService<IMensageriaWhatsApp>();
        if (mensageria is not MensageriaWhatsAppDesabilitada)
            throw new Exception("WhatsApp nao esta desabilitado no container DI.");
        Console.WriteLine("PASS: WhatsApp resolve provedor desabilitado por padrao.");
        var tentativas = new[]
        {
            new IntencaoMensagemWhatsApp(Guid.NewGuid(), EventoNotificacaoFinanceira.CobrancaCriada, "5569999999999", true, "cobranca"),
            new IntencaoMensagemWhatsApp(Guid.NewGuid(), EventoNotificacaoFinanceira.VencimentoProximo, "5569999999999", true, "vencimento"),
            new IntencaoMensagemWhatsApp(Guid.NewGuid(), EventoNotificacaoFinanceira.PagamentoConfirmado, "5569999999999", true, "pagamento"),
            new IntencaoMensagemWhatsApp(Guid.NewGuid(), EventoNotificacaoFinanceira.PagamentoEstornado, "5569999999999", true, "estorno"),
            new IntencaoMensagemWhatsApp(Guid.NewGuid(), EventoNotificacaoFinanceira.CobrancaCriada, "5569999999999", false, "cobranca")
        };
        foreach (var mensagem in tentativas)
        {
            try
            {
                await mensageria.EnviarAsync(mensagem, CancellationToken.None);
                throw new Exception("O provedor desabilitado permitiu um envio.");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("desabilitada")) { }
            Console.WriteLine("PASS: nenhum envio permitido para " + mensagem.Evento + ", consentimento=" + mensagem.ConsentimentoConfirmado);
        }
    }
}
