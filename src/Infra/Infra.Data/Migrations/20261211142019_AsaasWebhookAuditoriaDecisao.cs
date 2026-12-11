using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AsaasWebhookAuditoriaDecisao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsaasWebhookDecisaoAuditoria",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Decisao = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ResponsavelId = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Justificativa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tentativa = table.Column<int>(type: "int", nullable: false),
                    RegistradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasWebhookDecisaoAuditoria", x => x.Id);
                    table.CheckConstraint("CK_AsaasDecisao_Ambiente", "[AmbienteAsaas] = 'Sandbox'");
                    table.CheckConstraint("CK_AsaasDecisao_Escolha", "[Decisao] IN ('EncaminharRevisao','Rejeitar')");
                    table.CheckConstraint("CK_AsaasDecisao_Tentativa", "[Tentativa] BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_AsaasWebhookDecisaoAuditoria_AsaasEventoRecepcao_EventoId",
                        column: x => x.EventoId,
                        principalTable: "AsaasEventoRecepcao",
                        principalColumn: "EventoId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasWebhookDecisaoAuditoria_EventoId",
                table: "AsaasWebhookDecisaoAuditoria",
                column: "EventoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AsaasWebhookDecisaoAuditoria_RegistradoEmUtc",
                table: "AsaasWebhookDecisaoAuditoria",
                column: "RegistradoEmUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsaasWebhookDecisaoAuditoria");
        }
    }
}
