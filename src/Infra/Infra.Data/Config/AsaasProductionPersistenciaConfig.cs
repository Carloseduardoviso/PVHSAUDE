using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PVHSAUDE.Domain.Entities;

namespace Infra.Data.Config;

/// <summary>Schema aditivo Production, sem seed ou acionamento financeiro.</summary>
public sealed class AsaasProductionPersistenciaConfig :
    IEntityTypeConfiguration<AsaasProductionEvento>, IEntityTypeConfiguration<AsaasProductionFila>,
    IEntityTypeConfiguration<AsaasProductionDecisao>, IEntityTypeConfiguration<AsaasProductionLedger>
{
    private const string Bin = "Latin1_General_100_BIN2";
    private const string CaseInsensitive = "Latin1_General_100_CI_AS";
    private const string EmptyGuid = "'00000000-0000-0000-0000-000000000000'";
    private const string TipoSql = "[Tipo] IN ('PAYMENT_RECEIVED','PAYMENT_CONFIRMED','PAYMENT_REFUNDED','PAYMENT_REFUND_IN_PROGRESS')";
    private const string IdentidadeSql = "[AmbienteAsaas]='Production' AND [DatabaseIdentity]<>" + EmptyGuid +
        " AND [ContaAsaasIdentidade]<>" + EmptyGuid + " AND [DatabaseIdentity]<>[ContaAsaasIdentidade]";
    private static readonly string[] Key = ["EventoId", "AmbienteAsaas", "DatabaseIdentity", "ContaAsaasIdentidade"];

    private static string IdSql(string campo, string prefixo) =>
        $"[{campo}] COLLATE {Bin} LIKE '{prefixo}[_]%' AND LEN([{campo}])>4 AND DATALENGTH([{campo}])=2*LEN([{campo}]) AND " +
        $"[{campo}] COLLATE {Bin} NOT LIKE '%[^-A-Za-z0-9_]%'";
    private static string HashSql(string campo) => $"LEN([{campo}])=64 AND [{campo}] COLLATE {Bin} NOT LIKE '%[^0-9A-F]%'";

    private static void Identidade<T>(EntityTypeBuilder<T> b) where T : class
    {
        b.HasKey("EventoId");
        b.HasAlternateKey(Key);
        b.Property<string>("EventoId").HasMaxLength(150).UseCollation(CaseInsensitive).ValueGeneratedNever().IsRequired();
        b.Property<string>("AmbienteAsaas").HasMaxLength(16).UseCollation(Bin).IsRequired();
        b.Property<Guid>("DatabaseIdentity").IsRequired();
        b.Property<Guid>("ContaAsaasIdentidade").IsRequired();
        b.Property<string>("CobrancaId").HasMaxLength(100).UseCollation(Bin).IsRequired();
        Hash(b, "PayloadHash");
    }

    private static void Hash<T>(EntityTypeBuilder<T> b, string nome) where T : class =>
        b.Property<string>(nome).HasMaxLength(64).IsFixedLength().IsUnicode(false).UseCollation(Bin).IsRequired();

    private static void Evento<T>(EntityTypeBuilder<T> b) where T : class =>
        b.Property<string>("Tipo").HasMaxLength(100).UseCollation(Bin).IsRequired();

    public void Configure(EntityTypeBuilder<AsaasProductionEvento> b)
    {
        b.ToTable(nameof(AsaasProductionEvento), t =>
        {
            t.HasCheckConstraint("CK_AsaasProductionEvento_Identidade", IdentidadeSql);
            t.HasCheckConstraint("CK_AsaasProductionEvento_Ids", IdSql("EventoId", "evt") + " AND " + IdSql("CobrancaId", "pay"));
            t.HasCheckConstraint("CK_AsaasProductionEvento_TipoHash", TipoSql + " AND " + HashSql("PayloadHash"));
        });
        Identidade(b); Evento(b);
        b.HasIndex(x => new { x.ContaAsaasIdentidade, x.RecebidoEmUtc });
    }

    public void Configure(EntityTypeBuilder<AsaasProductionFila> b)
    {
        b.ToTable(nameof(AsaasProductionFila), t =>
        {
            t.HasCheckConstraint("CK_AsaasProductionFila_Identidade", IdentidadeSql);
            t.HasCheckConstraint("CK_AsaasProductionFila_Ids", IdSql("EventoId", "evt") + " AND " + IdSql("CobrancaId", "pay"));
            t.HasCheckConstraint("CK_AsaasProductionFila_TipoHash", TipoSql + " AND " + HashSql("PayloadHash"));
            t.HasCheckConstraint("CK_AsaasProductionFila_EstadoLease", """
                [ExigeLedger]=1 AND [Tentativas] BETWEEN 0 AND 3 AND
                (([Estado]='Pendente' AND [Tentativas]<3 AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR
                 ([Estado]='Reservado' AND [Tentativas]>0 AND [LeaseId] IS NOT NULL AND [LeaseId]<>'00000000-0000-0000-0000-000000000000' AND [LeaseAteUtc] IS NOT NULL) OR
                 ([Estado]='Concluido' AND [Tentativas]>0 AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR
                 ([Estado]='FalhaDefinitiva' AND [Tentativas]=3 AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL)) AND
                (([Estado]='Concluido' AND [LeaseConclusaoId] IS NOT NULL AND [LeaseDecisaoId] IS NOT NULL AND
                  [LeaseConclusaoId]<>'00000000-0000-0000-0000-000000000000' AND [LeaseDecisaoId]<>'00000000-0000-0000-0000-000000000000') OR
                 ([Estado]<>'Concluido' AND [LeaseConclusaoId] IS NULL AND [LeaseDecisaoId] IS NULL))
                """);
        });
        Identidade(b); Evento(b);
        b.Property(x => x.Estado).HasMaxLength(25).UseCollation(Bin).IsRequired();
        b.HasOne<AsaasProductionEvento>().WithOne()
            .HasForeignKey<AsaasProductionFila>(Key).HasPrincipalKey<AsaasProductionEvento>(Key)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.Estado, x.EnfileiradoEmUtc, x.EventoId });
        b.HasIndex(x => new { x.Estado, x.LeaseAteUtc });
    }

    public void Configure(EntityTypeBuilder<AsaasProductionDecisao> b)
    {
        b.ToTable(nameof(AsaasProductionDecisao), t =>
        {
            t.HasCheckConstraint("CK_AsaasProductionDecisao_Identidade", IdentidadeSql);
            t.HasCheckConstraint("CK_AsaasProductionDecisao_Ids", IdSql("EventoId", "evt") + " AND " + IdSql("CobrancaId", "pay"));
            t.HasCheckConstraint("CK_AsaasProductionDecisao_Hashes", HashSql("PayloadHash") + " AND " +
                HashSql("SnapshotHash") + " AND " + HashSql("ContextHash"));
            t.HasCheckConstraint("CK_AsaasProductionDecisao_Lease", "[LeaseId]<>" + EmptyGuid + " AND [Tentativa] BETWEEN 1 AND 3");
            t.HasCheckConstraint("CK_AsaasProductionDecisao_Status", """
                ([Tipo]='PAYMENT_RECEIVED' AND [StatusRemoto]='RECEIVED') OR
                ([Tipo]='PAYMENT_CONFIRMED' AND [StatusRemoto] IN ('CONFIRMED','RECEIVED')) OR
                ([Tipo]='PAYMENT_REFUNDED' AND [StatusRemoto]='REFUNDED') OR
                ([Tipo]='PAYMENT_REFUND_IN_PROGRESS' AND [StatusRemoto] IN ('REFUND_REQUESTED','REFUNDED'))
                """);
        });
        Identidade(b); Evento(b); Hash(b, "SnapshotHash"); Hash(b, "ContextHash");
        b.Property(x => x.StatusRemoto).HasMaxLength(64).UseCollation(Bin).IsRequired();
        b.HasOne<AsaasProductionFila>().WithOne()
            .HasForeignKey<AsaasProductionDecisao>(Key).HasPrincipalKey<AsaasProductionFila>(Key)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<AsaasProductionLedger> b)
    {
        b.ToTable(nameof(AsaasProductionLedger), t =>
        {
            t.HasCheckConstraint("CK_AsaasProductionLedger_Identidade", IdentidadeSql);
            t.HasCheckConstraint("CK_AsaasProductionLedger_Ids", IdSql("EventoId", "evt") + " AND " +
                IdSql("CobrancaId", "pay") + " AND " + IdSql("ClienteAsaasId", "cus"));
            t.HasCheckConstraint("CK_AsaasProductionLedger_Hashes", HashSql("PayloadHash") + " AND " + HashSql("SnapshotHash"));
            t.HasCheckConstraint("CK_AsaasProductionLedger_Origem", """
                [ReservaId]<>'00000000-0000-0000-0000-000000000000' AND
                [SolicitacaoId]<>'00000000-0000-0000-0000-000000000000' AND
                [ClienteVinculoId]<>'00000000-0000-0000-0000-000000000000' AND
                [OrigemId]<>'00000000-0000-0000-0000-000000000000' AND
                (([OrigemTipo]='Adesao' AND [TitularId] IS NULL) OR
                 ([OrigemTipo]='Mensalidade' AND [TitularId] IS NOT NULL AND [TitularId]<>'00000000-0000-0000-0000-000000000000'))
                """);
            t.HasCheckConstraint("CK_AsaasProductionLedger_Valor", "[Valor]>0 AND [Operacao] IN ('BAIXA','ESTORNO') AND [Meio] IN ('PIX','BOLETO','CREDIT_CARD')");
            t.HasCheckConstraint("CK_AsaasProductionLedger_Lease", "[LeaseId]<>" + EmptyGuid + " AND [LeaseAplicacaoId]<>" + EmptyGuid);
        });
        Identidade(b); Hash(b, "SnapshotHash");
        b.Property(x => x.CobrancaId).UseCollation(CaseInsensitive);
        b.Property(x => x.ClienteAsaasId).HasMaxLength(100).UseCollation(Bin).IsRequired();
        b.Property(x => x.OrigemTipo).HasMaxLength(12).UseCollation(Bin).IsRequired();
        b.Property(x => x.Operacao).HasMaxLength(10).UseCollation(Bin).IsRequired();
        b.Property(x => x.Valor).HasPrecision(18, 2);
        b.Property(x => x.Meio).HasMaxLength(20).UseCollation(Bin).IsRequired();
        b.HasOne<AsaasProductionDecisao>().WithOne()
            .HasForeignKey<AsaasProductionLedger>(Key).HasPrincipalKey<AsaasProductionDecisao>(Key)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.ContaAsaasIdentidade, x.CobrancaId, x.Operacao }).IsUnique();
        b.HasIndex(x => new { x.ReservaId, x.Operacao }).IsUnique();
    }
}