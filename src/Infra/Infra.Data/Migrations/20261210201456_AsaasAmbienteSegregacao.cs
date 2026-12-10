using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AsaasAmbienteSegregacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AmbienteAsaas",
                table: "AsaasEventoWebhook",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Sandbox");

            migrationBuilder.AddColumn<string>(
                name: "AmbienteAsaas",
                table: "AsaasCobrancaVinculo",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Sandbox");

            migrationBuilder.AddColumn<string>(
                name: "AmbienteAsaas",
                table: "AsaasClienteVinculo",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Sandbox");

            migrationBuilder.AddColumn<string>(
                name: "AmbienteAsaas",
                table: "AsaasBaixaFinanceira",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Sandbox");

            // Identidade do banco e da conta Asaas: nao inicializar automaticamente.
            // Provisionamento permitido somente apos inventario e aceite do banco alvo.
            migrationBuilder.CreateTable(
                name: "AsaasAmbienteBanco",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    AmbienteAsaas = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    DatabaseIdentity = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContaAsaasIdentidade = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsaasAmbienteBanco", x => x.Id);
                    table.CheckConstraint("CK_AsaasAmbienteBanco_Id", "[Id] = 1");
                    table.CheckConstraint("CK_AsaasAmbienteBanco_Ambiente", "[AmbienteAsaas] IN ('Sandbox','Production')");
                    table.CheckConstraint("CK_AsaasAmbienteBanco_Identidade", "[DatabaseIdentity] <> '00000000-0000-0000-0000-000000000000' AND [ContaAsaasIdentidade] <> '00000000-0000-0000-0000-000000000000'");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_AsaasEvento_Ambiente",
                table: "AsaasEventoWebhook",
                sql: "[AmbienteAsaas] IN ('Sandbox','Production')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AsaasCobranca_Ambiente",
                table: "AsaasCobrancaVinculo",
                sql: "[AmbienteAsaas] IN ('Sandbox','Production')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AsaasCliente_Ambiente",
                table: "AsaasClienteVinculo",
                sql: "[AmbienteAsaas] IN ('Sandbox','Production')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AsaasBaixa_Ambiente",
                table: "AsaasBaixaFinanceira",
                sql: "[AmbienteAsaas] IN ('Sandbox','Production')");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AsaasAmbienteBanco");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AsaasEvento_Ambiente",
                table: "AsaasEventoWebhook");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AsaasCobranca_Ambiente",
                table: "AsaasCobrancaVinculo");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AsaasCliente_Ambiente",
                table: "AsaasClienteVinculo");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AsaasBaixa_Ambiente",
                table: "AsaasBaixaFinanceira");

            migrationBuilder.DropColumn(
                name: "AmbienteAsaas",
                table: "AsaasEventoWebhook");

            migrationBuilder.DropColumn(
                name: "AmbienteAsaas",
                table: "AsaasCobrancaVinculo");

            migrationBuilder.DropColumn(
                name: "AmbienteAsaas",
                table: "AsaasClienteVinculo");

            migrationBuilder.DropColumn(
                name: "AmbienteAsaas",
                table: "AsaasBaixaFinanceira");
        }
    }
}
