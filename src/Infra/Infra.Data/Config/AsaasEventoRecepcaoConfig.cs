using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class AsaasEventoRecepcaoConfig : IEntityTypeConfiguration<AsaasEventoRecepcao>
{
    public void Configure(EntityTypeBuilder<AsaasEventoRecepcao> b)
    {
        b.ToTable("AsaasEventoRecepcao");
        b.HasKey(x => x.EventoId);
        b.Property(x => x.EventoId).ValueGeneratedNever().HasMaxLength(150);
        b.Property(x => x.AmbienteAsaas).HasMaxLength(16).IsRequired();
        b.Property(x => x.Tipo).HasMaxLength(100).IsRequired();
        b.Property(x => x.Categoria).HasMaxLength(40).IsRequired();
        b.Property(x => x.PayloadHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.PayloadCifrado).HasColumnType("nvarchar(max)").IsRequired();
        b.Property(x => x.RecebidoEmUtc).IsRequired();
        b.HasIndex(x => new { x.AmbienteAsaas, x.RecebidoEmUtc });
        b.HasIndex(x => x.ProcessadoEmUtc);
        b.ToTable(t => t.HasCheckConstraint("CK_AsaasEventoRecepcao_Ambiente", "[AmbienteAsaas] = 'Sandbox'"));
    }
}
