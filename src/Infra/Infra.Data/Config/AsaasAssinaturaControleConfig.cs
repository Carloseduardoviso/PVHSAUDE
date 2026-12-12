using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class AsaasAssinaturaControleConfig : IEntityTypeConfiguration<AsaasAssinaturaControle>
{
    public void Configure(EntityTypeBuilder<AsaasAssinaturaControle> b)
    {
        b.ToTable("AsaasAssinaturaControle");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasIndex(x => x.ContratoId).IsUnique();
        b.HasIndex(x => x.ReferenciaExterna).IsUnique();
        b.HasIndex(x => x.AssinaturaAsaasId).IsUnique()
            .HasFilter("[AssinaturaAsaasId] IS NOT NULL");
        b.Property(x => x.ReferenciaExterna).HasMaxLength(80).IsRequired();
        b.Property(x => x.AssinaturaAsaasId).HasMaxLength(100);
        b.Property(x => x.ClienteAsaasId).HasMaxLength(100).IsRequired();
        b.Property(x => x.Ciclo).HasMaxLength(20).IsRequired();
        b.Property(x => x.Estado).HasMaxLength(32).IsRequired();
        b.Property(x => x.AmbienteAsaas).HasMaxLength(16).IsRequired()
            .HasDefaultValue("Sandbox");
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.PrimeiroVencimento).HasColumnType("date");
        b.Property(x => x.JustificativaCancelamento).HasMaxLength(500);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId)
            .OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("CK_AsaasAssinatura_Valor", "[Valor] > 0");
            t.HasCheckConstraint("CK_AsaasAssinatura_Ambiente",
                "[AmbienteAsaas] = 'Sandbox'");
            t.HasCheckConstraint("CK_AsaasAssinatura_Ciclo",
                "[Ciclo] IN ('MONTHLY','QUARTERLY','SEMIANNUALLY','YEARLY')");
            t.HasCheckConstraint("CK_AsaasAssinatura_Estado",
                "[Estado] IN ('Preparada','ReconciliacaoPendente','Vinculada','CanceladaLocalmente')");
        });
    }
}
