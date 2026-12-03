using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class RecuperacaoSenhaBeneficiarioConfig : IEntityTypeConfiguration<RecuperacaoSenhaBeneficiario>
{
    public void Configure(EntityTypeBuilder<RecuperacaoSenhaBeneficiario> builder)
    {
        builder.ToTable("RecuperacaoSenhaBeneficiario");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Destinatario).HasMaxLength(254).IsRequired();
        builder.Property(x => x.CodigoHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.UsuarioId, x.CriadoEmUtc });
        builder.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Beneficiario>().WithMany().HasForeignKey(x => x.BeneficiarioId).OnDelete(DeleteBehavior.Restrict);
    }
}
