using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Services;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

public sealed record MensalidadeBeneficiarioVm(Guid Id, string Contrato, int Parcela,
    DateTime Vencimento, decimal Valor, decimal Recebido, decimal Saldo, string Situacao,
    bool CobrancaAsaasVinculada, string? MeioAsaas);
public sealed record FinanceiroBeneficiarioVm(bool EhDependente, string NomeTitular,
    IReadOnlyList<MensalidadeBeneficiarioVm> Mensalidades,
    bool PagamentoOnlineHabilitado = false,string? AmbienteAsaas=null);

/// <summary>Exclusivamente leitura dos contratos do titular autenticado e seus dependentes.</summary>
public sealed class FinanceiroBeneficiarioConsultaService(Context db)
{
    public async Task<FinanceiroBeneficiarioVm?> ConsultarAsync(Guid usuarioId, CancellationToken ct)
    {
        if (usuarioId == Guid.Empty) return null;
        var usuario = await db.Set<Usuario>().AsNoTracking()
            .Where(x => x.Id == usuarioId && x.Ativo && x.Role == Role.Beneficiario && x.BeneficiarioId != null)
            .Select(x => new { x.BeneficiarioId, x.CpfSolicitado }).SingleOrDefaultAsync(ct);
        if (usuario?.BeneficiarioId is not Guid titularId || string.IsNullOrWhiteSpace(usuario.CpfSolicitado))
            return null;
        var pessoa = await db.Beneficiarios.AsNoTracking()
            .Where(x => x.Id == titularId).Select(x => new { x.Id, x.Nome, x.Cpf }).SingleOrDefaultAsync(ct);
        if (pessoa is null) return null;
        var cpf = new string(usuario.CpfSolicitado.Where(char.IsAsciiDigit).ToArray());
        var ehTitular = new string(pessoa.Cpf.Where(char.IsAsciiDigit).ToArray()) == cpf;
        if (!ehTitular)
        {
            var dependentes = await db.Dependentes.AsNoTracking()
                .Where(x => x.BeneficiarioId == titularId)
                .Select(x => x.Cpf).ToListAsync(ct);
            if (dependentes.Count(x => new string(x.Where(char.IsAsciiDigit).ToArray()) == cpf) != 1)
                return null;
        }
        var hoje = DateTime.UtcNow.AddHours(-4).Date;
        var limite = hoje.AddMonths(-12);
        var parcelas = await db.Mensalidades.AsNoTracking().Include(x => x.Contrato)
            .Where(x => x.Contrato.BeneficiarioId == titularId && x.DataVencimento >= limite)
            .OrderByDescending(x => x.DataVencimento).ThenBy(x => x.Id).Take(301).ToListAsync(ct);
        if (parcelas.Count > 300) throw new InvalidOperationException("Historico excede limite da consulta.");
        var ids = parcelas.Select(x => x.Id).ToArray();
        var manuais = await db.Pagamentos.AsNoTracking().Where(x => ids.Contains(x.MensalidadeId)).ToListAsync(ct);
        var externas = await db.AsaasBaixas.AsNoTracking()
            .Where(x => x.MensalidadeId.HasValue && ids.Contains(x.MensalidadeId.Value)).ToListAsync(ct);
        var vinculos = await db.AsaasCobrancas.AsNoTracking()
            .Where(x => x.MensalidadeId.HasValue && ids.Contains(x.MensalidadeId.Value))
            .Select(x => new { x.MensalidadeId, x.Meio }).ToListAsync(ct);
        var pagamentoPorParcela = manuais.ToLookup(x => x.MensalidadeId);
        var baixaPorParcela = externas.ToLookup(x => x.MensalidadeId);
        var vinculoPorParcela = vinculos.ToLookup(x => x.MensalidadeId);
        var resultado = parcelas.Select(x =>
        {
            var resumo = RegraFinanceira.Avaliar(x, pagamentoPorParcela[x.Id], hoje, baixaPorParcela[x.Id]);
            var meio = vinculoPorParcela[x.Id].FirstOrDefault();
            return new MensalidadeBeneficiarioVm(x.Id, x.Contrato.Numero, x.NumeroParcela,
                x.DataVencimento, resumo.Valor, resumo.Recebido, resumo.Saldo,
                resumo.Situacao.ToString(), meio is not null, meio?.Meio);
        }).ToArray();
        return new FinanceiroBeneficiarioVm(!ehTitular, pessoa.Nome, resultado);
    }
}
