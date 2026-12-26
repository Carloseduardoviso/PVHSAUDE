using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AsaasProductionPersistenciaSegregada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsaasProductionEvento",
                columns: table => new
                {
                    EventoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false, collation: "Latin1_General_100_BIN2"),
                    DatabaseIdentity = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContaAsaasIdentidade = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    CobrancaId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    PayloadHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    RecebidoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasProductionEvento", x => x.EventoId);
                    table.UniqueConstraint("AK_AsaasProductionEvento_EventoId_AmbienteAsaas_DatabaseIdentity_ContaAsaasIdentidade", x => new { x.EventoId, x.AmbienteAsaas, x.DatabaseIdentity, x.ContaAsaasIdentidade });
                    table.CheckConstraint("CK_AsaasProductionEvento_Identidade", "[AmbienteAsaas]='Production' AND [DatabaseIdentity]<>'00000000-0000-0000-0000-000000000000' AND [ContaAsaasIdentidade]<>'00000000-0000-0000-0000-000000000000' AND [DatabaseIdentity]<>[ContaAsaasIdentidade]");
                    table.CheckConstraint("CK_AsaasProductionEvento_Ids", "[EventoId] COLLATE Latin1_General_100_BIN2 LIKE 'evt[_]%' AND LEN([EventoId])>4 AND DATALENGTH([EventoId])=2*LEN([EventoId]) AND [EventoId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%' AND [CobrancaId] COLLATE Latin1_General_100_BIN2 LIKE 'pay[_]%' AND LEN([CobrancaId])>4 AND DATALENGTH([CobrancaId])=2*LEN([CobrancaId]) AND [CobrancaId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%'");
                    table.CheckConstraint("CK_AsaasProductionEvento_TipoHash", "[Tipo] IN ('PAYMENT_RECEIVED','PAYMENT_CONFIRMED','PAYMENT_REFUNDED','PAYMENT_REFUND_IN_PROGRESS') AND LEN([PayloadHash])=64 AND [PayloadHash] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%'");
                });

            migrationBuilder.CreateTable(
                name: "AsaasProductionFila",
                columns: table => new
                {
                    EventoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false, collation: "Latin1_General_100_BIN2"),
                    DatabaseIdentity = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContaAsaasIdentidade = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    CobrancaId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    PayloadHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Estado = table.Column<string>(type: "nvarchar(25)", maxLength: 25, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Tentativas = table.Column<int>(type: "int", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseAteUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExigeLedger = table.Column<bool>(type: "bit", nullable: false),
                    LeaseConclusaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseDecisaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EnfileiradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasProductionFila", x => x.EventoId);
                    table.UniqueConstraint("AK_AsaasProductionFila_EventoId_AmbienteAsaas_DatabaseIdentity_ContaAsaasIdentidade", x => new { x.EventoId, x.AmbienteAsaas, x.DatabaseIdentity, x.ContaAsaasIdentidade });
                    table.CheckConstraint("CK_AsaasProductionFila_EstadoLease", "[ExigeLedger]=1 AND [Tentativas] BETWEEN 0 AND 3 AND\n(([Estado]='Pendente' AND [Tentativas]<3 AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR\n ([Estado]='Reservado' AND [Tentativas]>0 AND [LeaseId] IS NOT NULL AND [LeaseId]<>'00000000-0000-0000-0000-000000000000' AND [LeaseAteUtc] IS NOT NULL) OR\n ([Estado]='Concluido' AND [Tentativas]>0 AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR\n ([Estado]='FalhaDefinitiva' AND [Tentativas]=3 AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL)) AND\n(([Estado]='Concluido' AND [LeaseConclusaoId] IS NOT NULL AND [LeaseDecisaoId] IS NOT NULL AND\n  [LeaseConclusaoId]<>'00000000-0000-0000-0000-000000000000' AND [LeaseDecisaoId]<>'00000000-0000-0000-0000-000000000000') OR\n ([Estado]<>'Concluido' AND [LeaseConclusaoId] IS NULL AND [LeaseDecisaoId] IS NULL))");
                    table.CheckConstraint("CK_AsaasProductionFila_Identidade", "[AmbienteAsaas]='Production' AND [DatabaseIdentity]<>'00000000-0000-0000-0000-000000000000' AND [ContaAsaasIdentidade]<>'00000000-0000-0000-0000-000000000000' AND [DatabaseIdentity]<>[ContaAsaasIdentidade]");
                    table.CheckConstraint("CK_AsaasProductionFila_Ids", "[EventoId] COLLATE Latin1_General_100_BIN2 LIKE 'evt[_]%' AND LEN([EventoId])>4 AND DATALENGTH([EventoId])=2*LEN([EventoId]) AND [EventoId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%' AND [CobrancaId] COLLATE Latin1_General_100_BIN2 LIKE 'pay[_]%' AND LEN([CobrancaId])>4 AND DATALENGTH([CobrancaId])=2*LEN([CobrancaId]) AND [CobrancaId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%'");
                    table.CheckConstraint("CK_AsaasProductionFila_TipoHash", "[Tipo] IN ('PAYMENT_RECEIVED','PAYMENT_CONFIRMED','PAYMENT_REFUNDED','PAYMENT_REFUND_IN_PROGRESS') AND LEN([PayloadHash])=64 AND [PayloadHash] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%'");
                    table.ForeignKey(
                        name: "FK_AsaasProductionFila_AsaasProductionEvento_EventoId_AmbienteAsaas_DatabaseIdentity_ContaAsaasIdentidade",
                        columns: x => new { x.EventoId, x.AmbienteAsaas, x.DatabaseIdentity, x.ContaAsaasIdentidade },
                        principalTable: "AsaasProductionEvento",
                        principalColumns: new[] { "EventoId", "AmbienteAsaas", "DatabaseIdentity", "ContaAsaasIdentidade" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AsaasProductionDecisao",
                columns: table => new
                {
                    EventoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false, collation: "Latin1_General_100_BIN2"),
                    DatabaseIdentity = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContaAsaasIdentidade = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    CobrancaId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    PayloadHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StatusRemoto = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    SnapshotHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ContextHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Tentativa = table.Column<int>(type: "int", nullable: false),
                    RegistradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasProductionDecisao", x => x.EventoId);
                    table.UniqueConstraint("AK_AsaasProductionDecisao_EventoId_AmbienteAsaas_DatabaseIdentity_ContaAsaasIdentidade", x => new { x.EventoId, x.AmbienteAsaas, x.DatabaseIdentity, x.ContaAsaasIdentidade });
                    table.CheckConstraint("CK_AsaasProductionDecisao_Hashes", "LEN([PayloadHash])=64 AND [PayloadHash] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%' AND LEN([SnapshotHash])=64 AND [SnapshotHash] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%' AND LEN([ContextHash])=64 AND [ContextHash] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%'");
                    table.CheckConstraint("CK_AsaasProductionDecisao_Identidade", "[AmbienteAsaas]='Production' AND [DatabaseIdentity]<>'00000000-0000-0000-0000-000000000000' AND [ContaAsaasIdentidade]<>'00000000-0000-0000-0000-000000000000' AND [DatabaseIdentity]<>[ContaAsaasIdentidade]");
                    table.CheckConstraint("CK_AsaasProductionDecisao_Ids", "[EventoId] COLLATE Latin1_General_100_BIN2 LIKE 'evt[_]%' AND LEN([EventoId])>4 AND DATALENGTH([EventoId])=2*LEN([EventoId]) AND [EventoId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%' AND [CobrancaId] COLLATE Latin1_General_100_BIN2 LIKE 'pay[_]%' AND LEN([CobrancaId])>4 AND DATALENGTH([CobrancaId])=2*LEN([CobrancaId]) AND [CobrancaId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%'");
                    table.CheckConstraint("CK_AsaasProductionDecisao_Lease", "[LeaseId]<>'00000000-0000-0000-0000-000000000000' AND [Tentativa] BETWEEN 1 AND 3");
                    table.CheckConstraint("CK_AsaasProductionDecisao_Status", "([Tipo]='PAYMENT_RECEIVED' AND [StatusRemoto]='RECEIVED') OR\n([Tipo]='PAYMENT_CONFIRMED' AND [StatusRemoto] IN ('CONFIRMED','RECEIVED')) OR\n([Tipo]='PAYMENT_REFUNDED' AND [StatusRemoto]='REFUNDED') OR\n([Tipo]='PAYMENT_REFUND_IN_PROGRESS' AND [StatusRemoto] IN ('REFUND_REQUESTED','REFUNDED'))");
                    table.ForeignKey(
                        name: "FK_AsaasProductionDecisao_AsaasProductionFila_EventoId_AmbienteAsaas_DatabaseIdentity_ContaAsaasIdentidade",
                        columns: x => new { x.EventoId, x.AmbienteAsaas, x.DatabaseIdentity, x.ContaAsaasIdentidade },
                        principalTable: "AsaasProductionFila",
                        principalColumns: new[] { "EventoId", "AmbienteAsaas", "DatabaseIdentity", "ContaAsaasIdentidade" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AsaasProductionLedger",
                columns: table => new
                {
                    EventoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false, collation: "Latin1_General_100_BIN2"),
                    DatabaseIdentity = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContaAsaasIdentidade = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeaseAplicacaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CobrancaId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    ReservaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SolicitacaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClienteVinculoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClienteAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OrigemTipo = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false, collation: "Latin1_General_100_BIN2"),
                    OrigemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitularId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Operacao = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Meio = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, collation: "Latin1_General_100_BIN2"),
                    PayloadHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    SnapshotHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    RegistradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasProductionLedger", x => x.EventoId);
                    table.UniqueConstraint("AK_AsaasProductionLedger_EventoId_AmbienteAsaas_DatabaseIdentity_ContaAsaasIdentidade", x => new { x.EventoId, x.AmbienteAsaas, x.DatabaseIdentity, x.ContaAsaasIdentidade });
                    table.CheckConstraint("CK_AsaasProductionLedger_Hashes", "LEN([PayloadHash])=64 AND [PayloadHash] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%' AND LEN([SnapshotHash])=64 AND [SnapshotHash] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-F]%'");
                    table.CheckConstraint("CK_AsaasProductionLedger_Identidade", "[AmbienteAsaas]='Production' AND [DatabaseIdentity]<>'00000000-0000-0000-0000-000000000000' AND [ContaAsaasIdentidade]<>'00000000-0000-0000-0000-000000000000' AND [DatabaseIdentity]<>[ContaAsaasIdentidade]");
                    table.CheckConstraint("CK_AsaasProductionLedger_Ids", "[EventoId] COLLATE Latin1_General_100_BIN2 LIKE 'evt[_]%' AND LEN([EventoId])>4 AND DATALENGTH([EventoId])=2*LEN([EventoId]) AND [EventoId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%' AND [CobrancaId] COLLATE Latin1_General_100_BIN2 LIKE 'pay[_]%' AND LEN([CobrancaId])>4 AND DATALENGTH([CobrancaId])=2*LEN([CobrancaId]) AND [CobrancaId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%' AND [ClienteAsaasId] COLLATE Latin1_General_100_BIN2 LIKE 'cus[_]%' AND LEN([ClienteAsaasId])>4 AND DATALENGTH([ClienteAsaasId])=2*LEN([ClienteAsaasId]) AND [ClienteAsaasId] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^-A-Za-z0-9_]%'");
                    table.CheckConstraint("CK_AsaasProductionLedger_Lease", "[LeaseId]<>'00000000-0000-0000-0000-000000000000' AND [LeaseAplicacaoId]<>'00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("CK_AsaasProductionLedger_Origem", "[ReservaId]<>'00000000-0000-0000-0000-000000000000' AND\n[SolicitacaoId]<>'00000000-0000-0000-0000-000000000000' AND\n[ClienteVinculoId]<>'00000000-0000-0000-0000-000000000000' AND\n[OrigemId]<>'00000000-0000-0000-0000-000000000000' AND\n(([OrigemTipo]='Adesao' AND [TitularId] IS NULL) OR\n ([OrigemTipo]='Mensalidade' AND [TitularId] IS NOT NULL AND [TitularId]<>'00000000-0000-0000-0000-000000000000'))");
                    table.CheckConstraint("CK_AsaasProductionLedger_Valor", "[Valor]>0 AND [Operacao] IN ('BAIXA','ESTORNO') AND [Meio] IN ('PIX','BOLETO','CREDIT_CARD')");
                    table.ForeignKey(
                        name: "FK_AsaasProductionLedger_AsaasProductionDecisao_EventoId_AmbienteAsaas_DatabaseIdentity_ContaAsaasIdentidade",
                        columns: x => new { x.EventoId, x.AmbienteAsaas, x.DatabaseIdentity, x.ContaAsaasIdentidade },
                        principalTable: "AsaasProductionDecisao",
                        principalColumns: new[] { "EventoId", "AmbienteAsaas", "DatabaseIdentity", "ContaAsaasIdentidade" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasProductionEvento_ContaAsaasIdentidade_RecebidoEmUtc",
                table: "AsaasProductionEvento",
                columns: new[] { "ContaAsaasIdentidade", "RecebidoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasProductionFila_Estado_EnfileiradoEmUtc_EventoId",
                table: "AsaasProductionFila",
                columns: new[] { "Estado", "EnfileiradoEmUtc", "EventoId" });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasProductionFila_Estado_LeaseAteUtc",
                table: "AsaasProductionFila",
                columns: new[] { "Estado", "LeaseAteUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasProductionLedger_ContaAsaasIdentidade_CobrancaId_Operacao",
                table: "AsaasProductionLedger",
                columns: new[] { "ContaAsaasIdentidade", "CobrancaId", "Operacao" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasProductionLedger_ReservaId_Operacao",
                table: "AsaasProductionLedger",
                columns: new[] { "ReservaId", "Operacao" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rollback de schema nao pode apagar evidencias financeiras existentes.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.AsaasProductionLedger)
                    OR EXISTS (SELECT 1 FROM dbo.AsaasProductionDecisao)
                    OR EXISTS (SELECT 1 FROM dbo.AsaasProductionFila)
                    OR EXISTS (SELECT 1 FROM dbo.AsaasProductionEvento)
                    THROW 51131, 'Rollback Production exige tabelas vazias e revisao de dados.', 1;
                """);
            migrationBuilder.DropTable(
                name: "AsaasProductionLedger");

            migrationBuilder.DropTable(
                name: "AsaasProductionDecisao");

            migrationBuilder.DropTable(
                name: "AsaasProductionFila");

            migrationBuilder.DropTable(
                name: "AsaasProductionEvento");
        }
    }
}
