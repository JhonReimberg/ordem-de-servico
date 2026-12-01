using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrdemServico.Api.Migrations
{
    /// <inheritdoc />
    public partial class Entrega : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "entregue_por_id",
                table: "ordens",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pagamento",
                table: "ordens",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_ordens_entregue_por_id",
                table: "ordens",
                column: "entregue_por_id");

            migrationBuilder.AddForeignKey(
                name: "fk_ordens_usuarios_entregue_por_id",
                table: "ordens",
                column: "entregue_por_id",
                principalTable: "usuarios",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_ordens_usuarios_entregue_por_id",
                table: "ordens");

            migrationBuilder.DropIndex(
                name: "ix_ordens_entregue_por_id",
                table: "ordens");

            migrationBuilder.DropColumn(
                name: "entregue_por_id",
                table: "ordens");

            migrationBuilder.DropColumn(
                name: "forma_pagamento",
                table: "ordens");
        }
    }
}
