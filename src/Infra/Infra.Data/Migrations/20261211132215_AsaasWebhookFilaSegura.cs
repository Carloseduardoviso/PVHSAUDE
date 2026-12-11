using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AsaasWebhookFilaSegura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsaasEventoFila",
                columns: table => new
                {
                    EventoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Tentativas = table.Column<int>(type: "int", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseAteUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EnfileiradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasEventoFila", x => x.EventoId);
                    table.CheckConstraint("CK_AsaasEventoFila_Ambiente", "[AmbienteAsaas] = 'Sandbox'");
                    table.CheckConstraint("CK_AsaasEventoFila_Estado", "[Estado] IN ('Pendente','Reservado')");
                    table.CheckConstraint("CK_AsaasEventoFila_Lease", "([Estado] = 'Pendente' AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR ([Estado] = 'Reservado' AND [LeaseId] IS NOT NULL AND [LeaseAteUtc] IS NOT NULL)");
                    table.CheckConstraint("CK_AsaasEventoFila_Tentativas", "[Tentativas] >= 0");
                    table.ForeignKey(
                        name: "FK_AsaasEventoFila_AsaasEventoRecepcao_EventoId",
                        column: x => x.EventoId,
                        principalTable: "AsaasEventoRecepcao",
                        principalColumn: "EventoId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasEventoFila_AmbienteAsaas_Estado_EnfileiradoEmUtc",
                table: "AsaasEventoFila",
                columns: new[] { "AmbienteAsaas", "Estado", "EnfileiradoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasEventoFila_LeaseAteUtc",
                table: "AsaasEventoFila",
                column: "LeaseAteUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsaasEventoFila");
        }
    }
}
