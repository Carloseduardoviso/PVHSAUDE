using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;
namespace Infra.Data.Config;

public class UsuarioConfig : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        builder.HasKey(x => x.Id);
        builder.HasOne<Credenciado>().WithMany().HasForeignKey(x => x.CredenciadoId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.MenusPermitidos).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Ativo).HasDefaultValue(true);
        builder.Property(x => x.NomeCompleto).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(254).IsRequired();
        builder.Property(x => x.EmailNormalizado).HasMaxLength(254).IsRequired();
        builder.HasIndex(x => x.EmailNormalizado).IsUnique();
        builder.Property(x => x.SenhaHash).HasMaxLength(512).IsRequired();
        builder.Property(x => x.CpfSolicitado).HasMaxLength(11);
        builder.HasOne<Beneficiario>().WithMany().HasForeignKey(x => x.BeneficiarioId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.BeneficiarioId, x.CpfSolicitado }).IsUnique().HasFilter("[BeneficiarioId] IS NOT NULL AND [CpfSolicitado] IS NOT NULL");
    }
}
