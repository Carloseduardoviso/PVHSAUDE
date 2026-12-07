using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class IntegracaoAsaasBaixaFinanceira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsaasBaixaFinanceira",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AsaasCobrancaVinculoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MensalidadeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IntencaoVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CobrancaAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EventoConfirmacaoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Meio = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ConfirmadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EventoEstornoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    EstornadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasBaixaFinanceira", x => x.Id);
                    table.CheckConstraint("CK_AsaasBaixa_Estorno", "([EstornadoEmUtc] IS NULL AND [EventoEstornoId] IS NULL) OR ([EstornadoEmUtc] IS NOT NULL AND [EventoEstornoId] IS NOT NULL)");
                    table.CheckConstraint("CK_AsaasBaixa_Origem", "([MensalidadeId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([MensalidadeId] IS NULL AND [IntencaoVendaId] IS NOT NULL)");
                    table.CheckConstraint("CK_AsaasBaixa_Valor", "[Valor] > 0");
                    table.ForeignKey(
                        name: "FK_AsaasBaixaFinanceira_AsaasCobrancaVinculo_AsaasCobrancaVinculoId",
                        column: x => x.AsaasCobrancaVinculoId,
                        principalTable: "AsaasCobrancaVinculo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AsaasBaixaFinanceira_IntencaoVenda_IntencaoVendaId",
                        column: x => x.IntencaoVendaId,
                        principalTable: "IntencaoVenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AsaasBaixaFinanceira_Mensalidade_MensalidadeId",
                        column: x => x.MensalidadeId,
                        principalTable: "Mensalidade",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasBaixaFinanceira_AsaasCobrancaVinculoId",
                table: "AsaasBaixaFinanceira",
                column: "AsaasCobrancaVinculoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasBaixaFinanceira_CobrancaAsaasId",
                table: "AsaasBaixaFinanceira",
                column: "CobrancaAsaasId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasBaixaFinanceira_EventoConfirmacaoId",
                table: "AsaasBaixaFinanceira",
                column: "EventoConfirmacaoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasBaixaFinanceira_EventoEstornoId",
                table: "AsaasBaixaFinanceira",
                column: "EventoEstornoId",
                unique: true,
                filter: "[EventoEstornoId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasBaixaFinanceira_IntencaoVendaId",
                table: "AsaasBaixaFinanceira",
                column: "IntencaoVendaId",
                unique: true,
                filter: "[IntencaoVendaId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasBaixaFinanceira_MensalidadeId",
                table: "AsaasBaixaFinanceira",
                column: "MensalidadeId",
                unique: true,
                filter: "[MensalidadeId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsaasBaixaFinanceira");
        }
    }
}
