using PVHSAUDE.Application.AppService;
using PVHSAUDE.Domain.Enuns;

internal static class SituacaoCarteirinhaTests
{
    public static void Run()
    {
        var hoje = new DateTime(2026, 12, 3);
        var inicio = hoje.AddDays(-30);
        var fim = hoje.AddDays(30);
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Ativo, inicio, fim, hoje, true) == SituacaoCarteirinha.Ativa, "Elegibilidade confirmada");
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Ativo, inicio, fim, hoje, false) == SituacaoCarteirinha.AtendimentoBloqueado, "Elegibilidade negativa bloqueia");
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Ativo, inicio, fim, hoje, null) == SituacaoCarteirinha.ElegibilidadeIndisponivel, "Elegibilidade ausente bloqueia");
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Inadimplente, inicio, fim, hoje, true) == SituacaoCarteirinha.Inadimplente, "Elegibilidade nao supera status inadimplente");
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Ativo, inicio, hoje.AddDays(-1), hoje, true) == SituacaoCarteirinha.Vencida, "Elegibilidade nao supera validade");
        Check(RegraSituacaoCarteirinha.Avaliar(StatusBeneficiario.Ativo, inicio, fim, hoje) == SituacaoCarteirinha.Ativa, "Situacao ativa dentro da vigencia");
        Check(RegraSituacaoCarteirinha.Avaliar(StatusBeneficiario.Ativo, inicio, hoje, hoje) == SituacaoCarteirinha.Ativa, "Ultimo dia permite atendimento");
        Check(RegraSituacaoCarteirinha.Avaliar(StatusBeneficiario.Ativo, inicio, hoje.AddDays(-1), hoje) == SituacaoCarteirinha.Vencida, "Vencimento bloqueia elegibilidade");
        Check(RegraSituacaoCarteirinha.Avaliar(StatusBeneficiario.Ativo, hoje.AddDays(1), fim, hoje) == SituacaoCarteirinha.VigenciaFutura, "Inicio futuro bloqueia elegibilidade");
        Check(RegraSituacaoCarteirinha.Avaliar(StatusBeneficiario.Ativo, fim, inicio, hoje) == SituacaoCarteirinha.Indisponivel, "Datas inconsistentes bloqueiam elegibilidade");
        foreach (var status in new[] { StatusBeneficiario.Pendente, StatusBeneficiario.Inadimplente, StatusBeneficiario.Cancelado, StatusBeneficiario.EmRenovacao, StatusBeneficiario.Inativo })
        {
            Check(RegraSituacaoCarteirinha.Avaliar(status, inicio, fim, hoje) != SituacaoCarteirinha.Ativa, "Status bloqueia atendimento: " + status);
            Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Ativo, inicio, fim, hoje, true) == SituacaoCarteirinha.Ativa, "Elegibilidade confirmada");
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Ativo, inicio, fim, hoje, false) == SituacaoCarteirinha.AtendimentoBloqueado, "Elegibilidade negativa bloqueia");
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Ativo, inicio, fim, hoje, null) == SituacaoCarteirinha.ElegibilidadeIndisponivel, "Elegibilidade ausente bloqueia");
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Inadimplente, inicio, fim, hoje, true) == SituacaoCarteirinha.Inadimplente, "Elegibilidade nao supera status inadimplente");
        Check(RegraSituacaoCarteirinha.AvaliarAtendimento(StatusBeneficiario.Ativo, inicio, hoje.AddDays(-1), hoje, true) == SituacaoCarteirinha.Vencida, "Elegibilidade nao supera validade");
        Check(RegraSituacaoCarteirinha.Avaliar(StatusBeneficiario.Ativo, inicio, fim, hoje) == SituacaoCarteirinha.Ativa, "Regularizacao restaura atendimento: " + status);
        }
        Check(RegraSituacaoCarteirinha.Avaliar((StatusBeneficiario)999, inicio, fim, hoje) == SituacaoCarteirinha.Indisponivel, "Status desconhecido nao libera atendimento");
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
}
