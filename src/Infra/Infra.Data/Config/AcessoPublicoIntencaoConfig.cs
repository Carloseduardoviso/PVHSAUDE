using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class AcessoPublicoIntencaoConfig : IEntityTypeConfiguration<AcessoPublicoIntencao>
{
    public void Configure(EntityTypeBuilder<AcessoPublicoIntencao> b)
    {
        b.ToTable("AcessoPublicoIntencao");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.IntencaoVendaId).IsUnique();
        b.HasIndex(x => x.ExpiraEmUtc);
        b.HasOne<IntencaoVenda>().WithMany().HasForeignKey(x => x.IntencaoVendaId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
