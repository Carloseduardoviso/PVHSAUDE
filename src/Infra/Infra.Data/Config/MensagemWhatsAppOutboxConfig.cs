using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class MensagemWhatsAppOutboxConfig : IEntityTypeConfiguration<MensagemWhatsAppOutbox>
{
    public void Configure(EntityTypeBuilder<MensagemWhatsAppOutbox> b)
    {
        b.ToTable("MensagemWhatsAppOutbox");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ChaveIdempotencia).HasMaxLength(64).IsRequired();
        b.Property(x => x.Evento).HasMaxLength(40).IsRequired();
        b.Property(x => x.Destinatario).HasMaxLength(15).IsRequired();
        b.Property(x => x.TemplateAprovado).HasMaxLength(100).IsRequired();
        b.Property(x => x.Estado).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.ChaveIdempotencia).IsUnique();
        b.HasIndex(x => new { x.Estado, x.CriadoEmUtc });
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_MensagemWhatsApp_Consentimento", "[ConsentimentoConfirmado] = 1");
            t.HasCheckConstraint("CK_MensagemWhatsApp_Tentativas", "[Tentativas] >= 0 AND [Tentativas] <= 5");
            t.HasCheckConstraint("CK_MensagemWhatsApp_Estado", "[Estado] IN ('Pendente','Enviando','Enviado','Falha','Cancelado')");
        });
    }
}
