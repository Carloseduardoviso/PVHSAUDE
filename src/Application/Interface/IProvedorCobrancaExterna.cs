namespace PVHSAUDE.Application.Interface;

public enum MeioCobrancaExterna { Pix, Boleto, Cartao }
public sealed record SolicitacaoCobrancaExterna(Guid MensalidadeId, Guid SolicitacaoId,
    string ClienteExternoId, decimal Valor, DateOnly Vencimento, MeioCobrancaExterna Meio);
public sealed record CobrancaExterna(string Provedor, string Identificador, Guid MensalidadeId);
public interface IProvedorCobrancaExterna
{
    Task<CobrancaExterna> CriarAsync(SolicitacaoCobrancaExterna solicitacao, CancellationToken ct);
}
public sealed class ProvedorCobrancaDesabilitado : IProvedorCobrancaExterna
{
    public Task<CobrancaExterna> CriarAsync(SolicitacaoCobrancaExterna solicitacao, CancellationToken ct)
        => throw new InvalidOperationException("Integracao de cobrancas externas desabilitada.");
}
