using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class MenuCredenciamentoConfig : IEntityTypeConfiguration<MenuCredenciamento>
{
    public void Configure(EntityTypeBuilder<MenuCredenciamento> builder)
    {
        builder.ToTable("MenuCredenciamento");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Ativo).IsRequired();
        builder.Property(x => x.Ordem).IsRequired();
        builder.Property(x => x.CriadoEmUtc).IsRequired();
        builder.Property(x => x.AtualizadoEmUtc).IsRequired();
        builder.HasOne(x => x.MenuPai).WithMany(x => x.Submenus).HasForeignKey(x => x.MenuPaiId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.MenuPaiId, x.Nome }).IsUnique();
    }
}
