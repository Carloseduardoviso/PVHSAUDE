using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class IntegracaoAsaasEstrutura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsaasClienteVinculo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BeneficiarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IntencaoVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClienteAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SincronizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasClienteVinculo", x => x.Id);
                    table.CheckConstraint("CK_AsaasCliente_Responsavel", "([BeneficiarioId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([BeneficiarioId] IS NULL AND [IntencaoVendaId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_AsaasClienteVinculo_Beneficiario_BeneficiarioId",
                        column: x => x.BeneficiarioId,
                        principalTable: "Beneficiario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AsaasClienteVinculo_IntencaoVenda_IntencaoVendaId",
                        column: x => x.IntencaoVendaId,
                        principalTable: "IntencaoVenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AsaasCobrancaVinculo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SolicitacaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MensalidadeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IntencaoVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CobrancaAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ReferenciaExterna = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Vencimento = table.Column<DateTime>(type: "date", nullable: false),
                    Meio = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasCobrancaVinculo", x => x.Id);
                    table.CheckConstraint("CK_AsaasCobranca_Origem", "([MensalidadeId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([MensalidadeId] IS NULL AND [IntencaoVendaId] IS NOT NULL)");
                    table.CheckConstraint("CK_AsaasCobranca_Valor", "[Valor] > 0");
                    table.ForeignKey(
                        name: "FK_AsaasCobrancaVinculo_IntencaoVenda_IntencaoVendaId",
                        column: x => x.IntencaoVendaId,
                        principalTable: "IntencaoVenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AsaasCobrancaVinculo_Mensalidade_MensalidadeId",
                        column: x => x.MensalidadeId,
                        principalTable: "Mensalidade",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AsaasEventoWebhook",
                columns: table => new
                {
                    EventoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CobrancaAsaasId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RecebidoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProcessadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasEventoWebhook", x => x.EventoId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasClienteVinculo_BeneficiarioId",
                table: "AsaasClienteVinculo",
                column: "BeneficiarioId",
                unique: true,
                filter: "[BeneficiarioId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasClienteVinculo_ClienteAsaasId",
                table: "AsaasClienteVinculo",
                column: "ClienteAsaasId",
                unique: true,
                filter: "[ClienteAsaasId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasClienteVinculo_IntencaoVendaId",
                table: "AsaasClienteVinculo",
                column: "IntencaoVendaId",
                unique: true,
                filter: "[IntencaoVendaId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasCobrancaVinculo_CobrancaAsaasId",
                table: "AsaasCobrancaVinculo",
                column: "CobrancaAsaasId",
                unique: true,
                filter: "[CobrancaAsaasId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasCobrancaVinculo_IntencaoVendaId",
                table: "AsaasCobrancaVinculo",
                column: "IntencaoVendaId",
                unique: true,
                filter: "[IntencaoVendaId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasCobrancaVinculo_MensalidadeId",
                table: "AsaasCobrancaVinculo",
                column: "MensalidadeId",
                unique: true,
                filter: "[MensalidadeId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasCobrancaVinculo_ReferenciaExterna",
                table: "AsaasCobrancaVinculo",
                column: "ReferenciaExterna",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasCobrancaVinculo_SolicitacaoId",
                table: "AsaasCobrancaVinculo",
                column: "SolicitacaoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasEventoWebhook_CobrancaAsaasId",
                table: "AsaasEventoWebhook",
                column: "CobrancaAsaasId");

            migrationBuilder.CreateIndex(
                name: "IX_AsaasEventoWebhook_ProcessadoEmUtc",
                table: "AsaasEventoWebhook",
                column: "ProcessadoEmUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsaasClienteVinculo");

            migrationBuilder.DropTable(
                name: "AsaasCobrancaVinculo");

            migrationBuilder.DropTable(
                name: "AsaasEventoWebhook");
        }
    }
}
