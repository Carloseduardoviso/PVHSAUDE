using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Application.AppService;

public enum SituacaoCarteirinha
{
    Indisponivel = 0,
    Ativa,
    Pendente,
    Inadimplente,
    Cancelada,
    EmRenovacao,
    Inativa,
    VigenciaFutura,
    Vencida
}

public static class RegraSituacaoCarteirinha
{
    public static SituacaoCarteirinha Avaliar(StatusBeneficiario status, DateTime inicio, DateTime validade, DateTime hoje)
    {
        if (status != StatusBeneficiario.Ativo)
            return status switch
            {
                StatusBeneficiario.Pendente => SituacaoCarteirinha.Pendente,
                StatusBeneficiario.Inadimplente => SituacaoCarteirinha.Inadimplente,
                StatusBeneficiario.Cancelado => SituacaoCarteirinha.Cancelada,
                StatusBeneficiario.EmRenovacao => SituacaoCarteirinha.EmRenovacao,
                StatusBeneficiario.Inativo => SituacaoCarteirinha.Inativa,
                _ => SituacaoCarteirinha.Indisponivel
            };
        if (validade.Date < inicio.Date) return SituacaoCarteirinha.Indisponivel;
        if (inicio.Date > hoje.Date) return SituacaoCarteirinha.VigenciaFutura;
        if (validade.Date < hoje.Date) return SituacaoCarteirinha.Vencida;
        return SituacaoCarteirinha.Ativa;
    }
}
