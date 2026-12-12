using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaIntencaoAssinaturaAsaasSandbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsaasAssinaturaControle",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContratoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false, defaultValue: "Sandbox"),
                    ReferenciaExterna = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    AssinaturaAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ClienteAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Ciclo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PrimeiroVencimento = table.Column<DateTime>(type: "date", nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TentativaRemotaEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VinculadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CanceladoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    JustificativaCancelamento = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ResponsavelCancelamentoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasAssinaturaControle", x => x.Id);
                    table.CheckConstraint("CK_AsaasAssinatura_Ambiente", "[AmbienteAsaas] = 'Sandbox'");
                    table.CheckConstraint("CK_AsaasAssinatura_Ciclo", "[Ciclo] IN ('MONTHLY','QUARTERLY','SEMIANNUALLY','YEARLY')");
                    table.CheckConstraint("CK_AsaasAssinatura_Estado", "[Estado] IN ('Preparada','ReconciliacaoPendente','Vinculada','CanceladaLocalmente')");
                    table.CheckConstraint("CK_AsaasAssinatura_Valor", "[Valor] > 0");
                    table.ForeignKey(
                        name: "FK_AsaasAssinaturaControle_Contrato_ContratoId",
                        column: x => x.ContratoId,
                        principalTable: "Contrato",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasAssinaturaControle_AssinaturaAsaasId",
                table: "AsaasAssinaturaControle",
                column: "AssinaturaAsaasId",
                unique: true,
                filter: "[AssinaturaAsaasId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasAssinaturaControle_ContratoId",
                table: "AsaasAssinaturaControle",
                column: "ContratoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasAssinaturaControle_ReferenciaExterna",
                table: "AsaasAssinaturaControle",
                column: "ReferenciaExterna",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsaasAssinaturaControle");
        }
    }
}
