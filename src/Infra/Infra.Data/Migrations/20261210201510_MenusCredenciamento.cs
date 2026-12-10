using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class MenusCredenciamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MenuCredenciamento",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    MenuPaiId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    Ordem = table.Column<int>(type: "int", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuCredenciamento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuCredenciamento_MenuCredenciamento_MenuPaiId",
                        column: x => x.MenuPaiId,
                        principalTable: "MenuCredenciamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenuCredenciamento_MenuPaiId_Nome",
                table: "MenuCredenciamento",
                columns: new[] { "MenuPaiId", "Nome" },
                unique: true,
                filter: "[MenuPaiId] IS NOT NULL");

            var agora = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
            migrationBuilder.InsertData("MenuCredenciamento", new[] { "Id", "Nome", "MenuPaiId", "Ativo", "Ordem", "CriadoEmUtc", "AtualizadoEmUtc" }, new object[,]
            {
                { Guid.Parse("10000000-0000-0000-0000-000000000001"), "Clínica terapêutica Parceiras", null, true, 1, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000002"), "Clínica Médica e Especialidade", null, true, 2, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000003"), "Laboratório e Exames", null, true, 3, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000004"), "Exames e Imagens", null, true, 4, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000005"), "Odontologia", null, true, 5, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000006"), "Clínicas Populares", null, true, 6, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000007"), "Academia", null, true, 7, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000008"), "Futebol", null, true, 8, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000009"), "Natação", null, true, 9, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000010"), "Ótica", null, true, 10, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000011"), "Roupa Esportiva", null, true, 11, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000012"), "Clínica terapêutica credenciada", null, true, 12, agora, agora },
                { Guid.Parse("10000000-0000-0000-0000-000000000013"), "Empresa beneficiada", null, true, 13, agora, agora }
            });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MenuCredenciamento");

        }
    }
}
