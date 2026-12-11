using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class AsaasEventoFilaConfig : IEntityTypeConfiguration<AsaasEventoFila>
{
    public void Configure(EntityTypeBuilder<AsaasEventoFila> b)
    {
        b.ToTable("AsaasEventoFila");
        b.HasKey(x => x.EventoId);
        b.Property(x => x.EventoId).ValueGeneratedNever().HasMaxLength(150);
        b.Property(x => x.AmbienteAsaas).IsRequired().HasMaxLength(16);
        b.Property(x => x.Estado).IsRequired().HasMaxLength(20);
        b.Property(x => x.Tentativas).IsRequired();
        b.HasOne<AsaasEventoRecepcao>().WithOne()
            .HasForeignKey<AsaasEventoFila>(x => x.EventoId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.AmbienteAsaas, x.Estado, x.EnfileiradoEmUtc });
        b.HasIndex(x => x.LeaseAteUtc);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_AsaasEventoFila_Ambiente", "[AmbienteAsaas] = 'Sandbox'");
            t.HasCheckConstraint("CK_AsaasEventoFila_Estado", "[Estado] IN ('Pendente','Reservado','Concluido','FalhaDefinitiva')");
            t.HasCheckConstraint("CK_AsaasEventoFila_Tentativas", "[Tentativas] >= 0");
            t.HasCheckConstraint("CK_AsaasEventoFila_Lease",
                "([Estado] = 'Pendente' AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR " +
                "([Estado] = 'Reservado' AND [LeaseId] IS NOT NULL AND [LeaseAteUtc] IS NOT NULL) OR " +
                "([Estado] IN ('Concluido','FalhaDefinitiva') AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL)");
        });
    }
}
