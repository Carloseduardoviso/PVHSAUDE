using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class VinculoUsuarioCredenciado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CredenciadoId",
                table: "Usuario",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Usuario_CredenciadoId",
                table: "Usuario",
                column: "CredenciadoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Usuario_Credenciado_CredenciadoId",
                table: "Usuario",
                column: "CredenciadoId",
                principalTable: "Credenciado",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Usuario_Credenciado_CredenciadoId",
                table: "Usuario");

            migrationBuilder.DropIndex(
                name: "IX_Usuario_CredenciadoId",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "CredenciadoId",
                table: "Usuario");
        }
    }
}
