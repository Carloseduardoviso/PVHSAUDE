using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

public sealed class AsaasClienteVinculoConfig : IEntityTypeConfiguration<AsaasClienteVinculo>
{
    public void Configure(EntityTypeBuilder<AsaasClienteVinculo> b)
    {
        b.ToTable("AsaasClienteVinculo");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ClienteAsaasId).HasMaxLength(100);
        b.Property(x => x.AmbienteAsaas).HasMaxLength(16).IsRequired().HasDefaultValue("Sandbox");
        b.ToTable(t => t.HasCheckConstraint("CK_AsaasCliente_Ambiente", "[AmbienteAsaas] IN ('Sandbox','Production')"));
        b.HasIndex(x => x.BeneficiarioId).IsUnique().HasFilter("[BeneficiarioId] IS NOT NULL");
        b.HasIndex(x => x.IntencaoVendaId).IsUnique().HasFilter("[IntencaoVendaId] IS NOT NULL");
        b.HasIndex(x => x.ClienteAsaasId).IsUnique().HasFilter("[ClienteAsaasId] IS NOT NULL");
        b.HasOne<Beneficiario>().WithMany().HasForeignKey(x => x.BeneficiarioId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<IntencaoVenda>().WithMany().HasForeignKey(x => x.IntencaoVendaId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_AsaasCliente_Responsavel",
            "([BeneficiarioId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([BeneficiarioId] IS NULL AND [IntencaoVendaId] IS NOT NULL)"));
    }
}

public sealed class AsaasCobrancaVinculoConfig : IEntityTypeConfiguration<AsaasCobrancaVinculo>
{
    public void Configure(EntityTypeBuilder<AsaasCobrancaVinculo> b)
    {
        b.ToTable("AsaasCobrancaVinculo");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.ValorOriginal).HasPrecision(18, 2);
        b.Property(x => x.QuantidadeParcelas).HasDefaultValue(1);
        b.Property(x => x.VersaoPoliticaParcelamento).HasMaxLength(80);
        b.Property(x => x.ParcelamentoAsaasId).HasMaxLength(100);
        b.HasIndex(x => x.ParcelamentoAsaasId).IsUnique().HasFilter("[ParcelamentoAsaasId] IS NOT NULL");
        b.Property(x => x.Vencimento).HasColumnType("date");
        b.Property(x => x.ReferenciaExterna).HasMaxLength(80).IsRequired();
        b.Property(x => x.CobrancaAsaasId).HasMaxLength(100);
        b.Property(x => x.Meio).HasMaxLength(30).IsRequired();
        b.Property(x => x.Estado).HasMaxLength(40).IsRequired();
        b.Property(x => x.AmbienteAsaas).HasMaxLength(16).IsRequired().HasDefaultValue("Sandbox");
        b.HasIndex(x => x.SolicitacaoId).IsUnique();
        b.HasIndex(x => x.ReferenciaExterna).IsUnique();
        b.HasIndex(x => x.CobrancaAsaasId).IsUnique().HasFilter("[CobrancaAsaasId] IS NOT NULL");
        b.HasIndex(x => x.MensalidadeId).IsUnique().HasFilter("[MensalidadeId] IS NOT NULL");
        b.HasIndex(x => x.IntencaoVendaId).IsUnique().HasFilter("[IntencaoVendaId] IS NOT NULL");
        b.HasOne<Mensalidade>().WithMany().HasForeignKey(x => x.MensalidadeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<IntencaoVenda>().WithMany().HasForeignKey(x => x.IntencaoVendaId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("CK_AsaasCobranca_Origem",
                "([MensalidadeId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([MensalidadeId] IS NULL AND [IntencaoVendaId] IS NOT NULL)");
            t.HasCheckConstraint("CK_AsaasCobranca_Valor", "[Valor] > 0");
            t.HasCheckConstraint("CK_AsaasCobranca_Ambiente", "[AmbienteAsaas] IN ('Sandbox','Production')");
        });
    }
}

public sealed class AsaasEventoWebhookConfig : IEntityTypeConfiguration<AsaasEventoWebhook>
{
    public void Configure(EntityTypeBuilder<AsaasEventoWebhook> b)
    {
        b.ToTable("AsaasEventoWebhook");
        b.HasKey(x => x.EventoId);
        b.Property(x => x.EventoId).HasMaxLength(150).ValueGeneratedNever();
        b.Property(x => x.Tipo).HasMaxLength(100).IsRequired();
        b.Property(x => x.AmbienteAsaas).HasMaxLength(16).IsRequired().HasDefaultValue("Sandbox");
        b.ToTable(t => t.HasCheckConstraint("CK_AsaasEvento_Ambiente", "[AmbienteAsaas] IN ('Sandbox','Production')"));
        b.Property(x => x.CobrancaAsaasId).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.CobrancaAsaasId);
        b.HasIndex(x => x.ProcessadoEmUtc);
    }
}
