using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AuditoriaCancelamentoFinanceiro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CanceladoEmUtc",
                table: "Mensalidade",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CanceladoPorId",
                table: "Mensalidade",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoCancelamento",
                table: "Mensalidade",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Mensalidade_CanceladoPorId",
                table: "Mensalidade",
                column: "CanceladoPorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Mensalidade_Usuario_CanceladoPorId",
                table: "Mensalidade",
                column: "CanceladoPorId",
                principalTable: "Usuario",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Mensalidade_Usuario_CanceladoPorId",
                table: "Mensalidade");

            migrationBuilder.DropIndex(
                name: "IX_Mensalidade_CanceladoPorId",
                table: "Mensalidade");

            migrationBuilder.DropColumn(
                name: "CanceladoEmUtc",
                table: "Mensalidade");

            migrationBuilder.DropColumn(
                name: "CanceladoPorId",
                table: "Mensalidade");

            migrationBuilder.DropColumn(
                name: "MotivoCancelamento",
                table: "Mensalidade");
        }
    }
}
