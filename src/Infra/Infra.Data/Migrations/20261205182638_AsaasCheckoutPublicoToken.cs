using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AsaasCheckoutPublicoToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DataNascimento",
                table: "IntencaoVenda",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AcessoPublicoIntencao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IntencaoVendaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiraEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcessoPublicoIntencao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcessoPublicoIntencao_IntencaoVenda_IntencaoVendaId",
                        column: x => x.IntencaoVendaId,
                        principalTable: "IntencaoVenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcessoPublicoIntencao_ExpiraEmUtc",
                table: "AcessoPublicoIntencao",
                column: "ExpiraEmUtc");

            migrationBuilder.CreateIndex(
                name: "IX_AcessoPublicoIntencao_IntencaoVendaId",
                table: "AcessoPublicoIntencao",
                column: "IntencaoVendaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AcessoPublicoIntencao_TokenHash",
                table: "AcessoPublicoIntencao",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcessoPublicoIntencao");

            migrationBuilder.DropColumn(
                name: "DataNascimento",
                table: "IntencaoVenda");
        }
    }
}
