using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class AsaasParcelaControleConfig : IEntityTypeConfiguration<AsaasParcelaControle>
{
    public void Configure(EntityTypeBuilder<AsaasParcelaControle> b)
    {
        b.ToTable("AsaasParcelaControle");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.AmbienteAsaas).HasMaxLength(16).HasDefaultValue("Sandbox").IsRequired();
        b.Property(x => x.ParcelamentoAsaasId).HasMaxLength(100).IsRequired();
        b.Property(x => x.PagamentoAsaasId).HasMaxLength(100).IsRequired();
        b.Property(x => x.Estado).HasMaxLength(24).IsRequired();
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.VencimentoConferido).HasColumnType("date");
        b.Property(x => x.StatusRemotoConferido).HasMaxLength(40);
        b.Property(x => x.EventoConfirmacaoId).HasMaxLength(150);
        b.Property(x => x.EventoEstornoId).HasMaxLength(150);
        b.Property(x => x.EventoChargebackId).HasMaxLength(150);
        b.HasOne<AsaasCobrancaVinculo>().WithMany().HasForeignKey(x => x.AsaasCobrancaVinculoId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.PagamentoAsaasId).IsUnique();
        b.HasIndex(x => new { x.AsaasCobrancaVinculoId, x.Numero }).IsUnique();
        b.HasIndex(x => new { x.ParcelamentoAsaasId, x.Numero }).IsUnique();
        b.HasIndex(x => x.Estado);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_AsaasParcela_Ambiente", "[AmbienteAsaas] IN ('Sandbox','Production')");
            t.HasCheckConstraint("CK_AsaasParcela_Estado", "[Estado] IN ('Pendente','Recebida','Estornada','Chargeback')");
            t.HasCheckConstraint("CK_AsaasParcela_Numero", "[Numero] BETWEEN 1 AND 12");
            t.HasCheckConstraint("CK_AsaasParcela_Valor", "[Valor] > 0");
        });
    }
}
