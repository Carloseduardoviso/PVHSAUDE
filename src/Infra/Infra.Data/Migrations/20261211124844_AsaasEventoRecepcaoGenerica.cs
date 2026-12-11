using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AsaasEventoRecepcaoGenerica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AsaasEventoRecepcao",
                columns: table => new
                {
                    EventoId = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Categoria = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    PayloadHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PayloadCifrado = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RecebidoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProcessadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasEventoRecepcao", x => x.EventoId);
                    table.CheckConstraint("CK_AsaasEventoRecepcao_Ambiente", "[AmbienteAsaas] = 'Sandbox'");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasEventoRecepcao_AmbienteAsaas_RecebidoEmUtc",
                table: "AsaasEventoRecepcao",
                columns: new[] { "AmbienteAsaas", "RecebidoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AsaasEventoRecepcao_ProcessadoEmUtc",
                table: "AsaasEventoRecepcao",
                column: "ProcessadoEmUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsaasEventoRecepcao");
        }
    }
}
