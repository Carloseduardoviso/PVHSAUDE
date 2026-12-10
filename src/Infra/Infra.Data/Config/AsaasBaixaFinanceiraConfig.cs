using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class AsaasBaixaFinanceiraConfig : IEntityTypeConfiguration<AsaasBaixaFinanceira>
{
    public void Configure(EntityTypeBuilder<AsaasBaixaFinanceira> b)
    {
        b.ToTable("AsaasBaixaFinanceira");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.CobrancaAsaasId).HasMaxLength(100).IsRequired();
        b.Property(x => x.EventoConfirmacaoId).HasMaxLength(150).IsRequired();
        b.Property(x => x.EventoEstornoId).HasMaxLength(150);
        b.Property(x => x.Meio).HasMaxLength(30).IsRequired();
        b.Property(x => x.AmbienteAsaas).HasMaxLength(16).IsRequired().HasDefaultValue("Sandbox");
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.HasIndex(x => x.AsaasCobrancaVinculoId).IsUnique();
        b.HasIndex(x => x.CobrancaAsaasId).IsUnique();
        b.HasIndex(x => x.EventoConfirmacaoId).IsUnique();
        b.HasIndex(x => x.EventoEstornoId).IsUnique().HasFilter("[EventoEstornoId] IS NOT NULL");
        b.HasIndex(x => x.MensalidadeId).IsUnique().HasFilter("[MensalidadeId] IS NOT NULL");
        b.HasIndex(x => x.IntencaoVendaId).IsUnique().HasFilter("[IntencaoVendaId] IS NOT NULL");
        b.HasOne<AsaasCobrancaVinculo>().WithMany()
            .HasForeignKey(x => x.AsaasCobrancaVinculoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Mensalidade>().WithMany().HasForeignKey(x => x.MensalidadeId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<IntencaoVenda>().WithMany().HasForeignKey(x => x.IntencaoVendaId)
            .OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_AsaasBaixa_Valor", "[Valor] > 0");
            t.HasCheckConstraint("CK_AsaasBaixa_Ambiente", "[AmbienteAsaas] IN ('Sandbox','Production')");
            t.HasCheckConstraint("CK_AsaasBaixa_Origem",
                "([MensalidadeId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([MensalidadeId] IS NULL AND [IntencaoVendaId] IS NOT NULL)");
            t.HasCheckConstraint("CK_AsaasBaixa_Estorno",
                "([EstornadoEmUtc] IS NULL AND [EventoEstornoId] IS NULL) OR ([EstornadoEmUtc] IS NOT NULL AND [EventoEstornoId] IS NOT NULL)");
        });
    }
}
