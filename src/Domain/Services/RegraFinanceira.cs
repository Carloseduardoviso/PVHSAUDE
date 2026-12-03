using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Domain.Services;

public sealed record ResumoFinanceiro(decimal Valor, decimal Recebido, decimal Saldo, StatusPagamento Situacao);

public static class RegraFinanceira
{
    public static ResumoFinanceiro Avaliar(Mensalidade mensalidade, IEnumerable<Pagamento> pagamentos, DateTime hoje)
    {
        ArgumentNullException.ThrowIfNull(mensalidade);
        ArgumentNullException.ThrowIfNull(pagamentos);
        var itens = pagamentos.ToArray();
        if (itens.Any(p => p.MensalidadeId != mensalidade.Id) ||
            itens.Select(p => p.Id).Distinct().Count() != itens.Length)
            throw new InvalidOperationException("Historico de pagamentos invalido.");
        var recebido = itens.Where(p => p.EstornadoEmUtc is null).Sum(p => p.Valor);
        if (recebido > mensalidade.Valor || (mensalidade.DataCancelamento is not null && recebido > 0))
            throw new InvalidOperationException("Saldo financeiro inconsistente.");
        var saldo = mensalidade.DataCancelamento is not null ? 0 : mensalidade.Valor - recebido;
        var situacao = mensalidade.DataCancelamento is not null ? StatusPagamento.Cancelado
            : saldo == 0 ? StatusPagamento.Pago
            : mensalidade.SituacaoSemBaixa(hoje);
        return new(mensalidade.Valor, recebido, saldo, situacao);
    }

    public static void ValidarNovoPagamento(Mensalidade mensalidade, IEnumerable<Pagamento> pagamentos, decimal valor, DateTime hoje)
    {
        var resumo = Avaliar(mensalidade, pagamentos, hoje);
        if (resumo.Situacao == StatusPagamento.Cancelado || valor <= 0 ||
            decimal.Round(valor, 2) != valor || valor > resumo.Saldo)
            throw new InvalidOperationException("Pagamento invalido para o saldo da cobranca.");
    }

    public static void ValidarCancelamento(Mensalidade mensalidade, IEnumerable<Pagamento> pagamentos, DateTime hoje)
    {
        if (Avaliar(mensalidade, pagamentos, hoje).Recebido != 0)
            throw new InvalidOperationException("Estorne os pagamentos antes de cancelar a cobranca.");
    }
}
