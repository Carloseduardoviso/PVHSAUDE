using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class AsaasWebhookDecisaoAuditoriaConfig
    : IEntityTypeConfiguration<AsaasWebhookDecisaoAuditoria>
{
    public void Configure(EntityTypeBuilder<AsaasWebhookDecisaoAuditoria> b)
    {
        b.ToTable("AsaasWebhookDecisaoAuditoria");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.EventoId).HasMaxLength(150).IsRequired();
        b.Property(x => x.AmbienteAsaas).HasMaxLength(16).IsRequired();
        b.Property(x => x.Decisao).HasMaxLength(32).IsRequired();
        b.Property(x => x.ResponsavelId).HasMaxLength(120).IsRequired();
        b.Property(x => x.Justificativa).HasMaxLength(500).IsRequired();
        b.HasOne<AsaasEventoRecepcao>().WithMany()
            .HasForeignKey(x => x.EventoId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.EventoId).IsUnique();
        b.HasIndex(x => x.RegistradoEmUtc);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_AsaasDecisao_Ambiente", "[AmbienteAsaas] = 'Sandbox'");
            t.HasCheckConstraint("CK_AsaasDecisao_Escolha",
                "[Decisao] IN ('EncaminharRevisao','Rejeitar')");
            t.HasCheckConstraint("CK_AsaasDecisao_Tentativa", "[Tentativa] BETWEEN 1 AND 3");
        });
    }
}
