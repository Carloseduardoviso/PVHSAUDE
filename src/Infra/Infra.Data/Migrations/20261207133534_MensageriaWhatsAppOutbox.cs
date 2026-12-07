using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class MensageriaWhatsAppOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MensagemWhatsAppOutbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferenciaFinanceiraId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChaveIdempotencia = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Evento = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Destinatario = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false),
                    TemplateAprovado = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ConsentimentoConfirmado = table.Column<bool>(type: "bit", nullable: false),
                    Estado = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Tentativas = table.Column<int>(type: "int", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UltimaTentativaEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EnviadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MensagemWhatsAppOutbox", x => x.Id);
                    table.CheckConstraint("CK_MensagemWhatsApp_Consentimento", "[ConsentimentoConfirmado] = 1");
                    table.CheckConstraint("CK_MensagemWhatsApp_Estado", "[Estado] IN ('Pendente','Enviando','Enviado','Falha','Cancelado')");
                    table.CheckConstraint("CK_MensagemWhatsApp_Tentativas", "[Tentativas] >= 0 AND [Tentativas] <= 5");
                });

            migrationBuilder.CreateIndex(
                name: "IX_MensagemWhatsAppOutbox_ChaveIdempotencia",
                table: "MensagemWhatsAppOutbox",
                column: "ChaveIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MensagemWhatsAppOutbox_Estado_CriadoEmUtc",
                table: "MensagemWhatsAppOutbox",
                columns: new[] { "Estado", "CriadoEmUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MensagemWhatsAppOutbox");
        }
    }
}
