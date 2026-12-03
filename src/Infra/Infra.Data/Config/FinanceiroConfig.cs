using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class ContratoConfig : IEntityTypeConfiguration<Contrato>
{
    public void Configure(EntityTypeBuilder<Contrato> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Numero).HasMaxLength(50).IsRequired();
        b.HasIndex(x => x.Numero).IsUnique();
        b.HasIndex(x => x.BeneficiarioId);
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.DataContratacao).HasColumnType("date");
        b.Property(x => x.PrimeiroVencimento).HasColumnType("date");
        b.Property(x => x.DataCancelamento).HasColumnType("date");
        b.HasOne(x => x.Beneficiario).WithMany().HasForeignKey(x => x.BeneficiarioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Plano).WithMany().HasForeignKey(x => x.PlanoId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("CK_Contrato_Valor", "[Valor] >= 0");
            t.HasCheckConstraint("CK_Contrato_Datas", "[PrimeiroVencimento] >= [DataContratacao] AND ([DataCancelamento] IS NULL OR [DataCancelamento] >= [DataContratacao])");
            t.HasCheckConstraint("CK_Contrato_Periodicidade", "[Periodicidade] IN (0,1,2,3)");
        });
    }
}

public sealed class MensalidadeConfig : IEntityTypeConfiguration<Mensalidade>
{
    public void Configure(EntityTypeBuilder<Mensalidade> b)
    {
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.ContratoId, x.NumeroParcela }).IsUnique();
        b.HasIndex(x => new { x.ContratoId, x.Competencia }).IsUnique();
        b.HasIndex(x => x.DataVencimento);
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.Competencia).HasColumnType("date");
        b.Property(x => x.DataVencimento).HasColumnType("date");
        b.Property(x => x.DataCancelamento).HasColumnType("date");
        b.HasOne(x => x.Contrato).WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.MotivoCancelamento).HasMaxLength(500);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.CanceladoPorId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("CK_Mensalidade_Valor", "[Valor] >= 0");
            t.HasCheckConstraint("CK_Mensalidade_Parcela", "[NumeroParcela] >= 1");
            t.HasCheckConstraint("CK_Mensalidade_Competencia", "DAY([Competencia]) = 1 AND YEAR([Competencia]) = YEAR([DataVencimento]) AND MONTH([Competencia]) = MONTH([DataVencimento])");
        });
    }
}

public sealed class PagamentoConfig : IEntityTypeConfiguration<Pagamento>
{
    public void Configure(EntityTypeBuilder<Pagamento> b)
    {
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.MensalidadeId);
        b.HasIndex(x => x.DataPagamento);
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.DataPagamento).HasColumnType("date");
        b.Property(x => x.FormaPagamento).HasMaxLength(50).IsRequired();
        b.Property(x => x.Observacao).HasMaxLength(500);
        b.Property(x => x.MotivoEstorno).HasMaxLength(500);
        b.HasOne(x => x.Mensalidade).WithMany().HasForeignKey(x => x.MensalidadeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.RegistradoPorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.EstornadoPorId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("CK_Pagamento_Valor", "[Valor] > 0");
            t.HasCheckConstraint("CK_Pagamento_Estorno", "([EstornadoEmUtc] IS NULL AND [EstornadoPorId] IS NULL AND [MotivoEstorno] IS NULL) OR ([EstornadoEmUtc] IS NOT NULL AND [EstornadoPorId] IS NOT NULL AND [MotivoEstorno] IS NOT NULL AND [EstornadoEmUtc] >= [RegistradoEmUtc])");
        });
    }
}
