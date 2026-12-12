using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaSnapshotParcelasAsaas20261212 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ParcelamentoAsaasId",
                table: "AsaasCobrancaVinculo",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuantidadeParcelas",
                table: "AsaasCobrancaVinculo",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "ValorOriginal",
                table: "AsaasCobrancaVinculo",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "VersaoPoliticaParcelamento",
                table: "AsaasCobrancaVinculo",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            // Preserva historico financeiro: registros anteriores ao parcelamento sao avulsos.
            migrationBuilder.Sql(@"
UPDATE dbo.AsaasCobrancaVinculo
SET ValorOriginal = Valor
WHERE ValorOriginal = 0 AND QuantidadeParcelas = 1;
");
            migrationBuilder.CreateIndex(
                name: "IX_AsaasCobrancaVinculo_ParcelamentoAsaasId",
                table: "AsaasCobrancaVinculo",
                column: "ParcelamentoAsaasId",
                unique: true,
                filter: "[ParcelamentoAsaasId] IS NOT NULL");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AsaasCobrancaVinculo_ParcelamentoAsaasId",
                table: "AsaasCobrancaVinculo");

            migrationBuilder.DropColumn(
                name: "ParcelamentoAsaasId",
                table: "AsaasCobrancaVinculo");

            migrationBuilder.DropColumn(
                name: "QuantidadeParcelas",
                table: "AsaasCobrancaVinculo");

            migrationBuilder.DropColumn(
                name: "ValorOriginal",
                table: "AsaasCobrancaVinculo");

            migrationBuilder.DropColumn(
                name: "VersaoPoliticaParcelamento",
                table: "AsaasCobrancaVinculo");
        }
    }
}
