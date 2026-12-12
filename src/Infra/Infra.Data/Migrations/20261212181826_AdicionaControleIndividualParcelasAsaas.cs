using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaControleIndividualParcelasAsaas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsaasParcelaControle",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AsaasCobrancaVinculoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false, defaultValue: "Sandbox"),
                    ParcelamentoAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PagamentoAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Numero = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    EventoConfirmacaoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    EventoEstornoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    EventoChargebackId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConfirmadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EstornadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ChargebackEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasParcelaControle", x => x.Id);
                    table.CheckConstraint("CK_AsaasParcela_Ambiente", "[AmbienteAsaas] IN ('Sandbox','Production')");
                    table.CheckConstraint("CK_AsaasParcela_Estado", "[Estado] IN ('Pendente','Recebida','Estornada','Chargeback')");
                    table.CheckConstraint("CK_AsaasParcela_Numero", "[Numero] BETWEEN 1 AND 12");
                    table.CheckConstraint("CK_AsaasParcela_Valor", "[Valor] > 0");
                    table.ForeignKey(
                        name: "FK_AsaasParcelaControle_AsaasCobrancaVinculo_AsaasCobrancaVinculoId",
                        column: x => x.AsaasCobrancaVinculoId,
                        principalTable: "AsaasCobrancaVinculo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasParcelaControle_AsaasCobrancaVinculoId_Numero",
                table: "AsaasParcelaControle",
                columns: new[] { "AsaasCobrancaVinculoId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasParcelaControle_Estado",
                table: "AsaasParcelaControle",
                column: "Estado");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasParcelaControle_PagamentoAsaasId",
                table: "AsaasParcelaControle",
                column: "PagamentoAsaasId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasParcelaControle_ParcelamentoAsaasId_Numero",
                table: "AsaasParcelaControle",
                columns: new[] { "ParcelamentoAsaasId", "Numero" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsaasParcelaControle");
        }
    }
}
