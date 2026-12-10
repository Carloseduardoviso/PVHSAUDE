using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class SincronizaModeloMenus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MenuCredenciamentoId",
                table: "Credenciado",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Credenciado_MenuCredenciamentoId",
                table: "Credenciado",
                column: "MenuCredenciamentoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Credenciado_MenuCredenciamento_MenuCredenciamentoId",
                table: "Credenciado",
                column: "MenuCredenciamentoId",
                principalTable: "MenuCredenciamento",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Credenciado_MenuCredenciamento_MenuCredenciamentoId",
                table: "Credenciado");

            migrationBuilder.DropIndex(
                name: "IX_Credenciado_MenuCredenciamentoId",
                table: "Credenciado");

            migrationBuilder.DropColumn(
                name: "MenuCredenciamentoId",
                table: "Credenciado");
        }
    }
}
