using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public class VerificacaoAcessoBeneficiarioConfig : IEntityTypeConfiguration<VerificacaoAcessoBeneficiario>
{
    public void Configure(EntityTypeBuilder<VerificacaoAcessoBeneficiario> builder)
    {
        builder.ToTable("VerificacaoAcessoBeneficiario");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Destinatario).HasMaxLength(254).IsRequired();
        builder.Property(x => x.CodigoHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.UsuarioId, x.CriadoEmUtc });
        builder.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Beneficiario>().WithMany().HasForeignKey(x => x.BeneficiarioId).OnDelete(DeleteBehavior.Restrict);
    }
}
