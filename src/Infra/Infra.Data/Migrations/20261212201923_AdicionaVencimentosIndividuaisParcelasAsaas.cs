using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaVencimentosIndividuaisParcelasAsaas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ConferidoEmUtc",
                table: "AsaasParcelaControle",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusRemotoConferido",
                table: "AsaasParcelaControle",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VencimentoConferido",
                table: "AsaasParcelaControle",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConferidoEmUtc",
                table: "AsaasParcelaControle");

            migrationBuilder.DropColumn(
                name: "StatusRemotoConferido",
                table: "AsaasParcelaControle");

            migrationBuilder.DropColumn(
                name: "VencimentoConferido",
                table: "AsaasParcelaControle");
        }
    }
}
