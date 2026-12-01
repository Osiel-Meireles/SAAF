using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Sakrus.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CorrecoesCaafe20261201 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Ativo",
                table: "ModelosJazigos",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "Codigo",
                table: "ModelosJazigos",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DataAquisicao",
                table: "Jazigos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TipoRevestimentoId",
                table: "Jazigos",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TiposRevestimento",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ValorManutencaoAnual = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TiposRevestimento", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Jazigos_TipoRevestimentoId",
                table: "Jazigos",
                column: "TipoRevestimentoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Jazigos_TiposRevestimento_TipoRevestimentoId",
                table: "Jazigos",
                column: "TipoRevestimentoId",
                principalTable: "TiposRevestimento",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Jazigos_TiposRevestimento_TipoRevestimentoId",
                table: "Jazigos");

            migrationBuilder.DropTable(
                name: "TiposRevestimento");

            migrationBuilder.DropIndex(
                name: "IX_Jazigos_TipoRevestimentoId",
                table: "Jazigos");

            migrationBuilder.DropColumn(
                name: "Ativo",
                table: "ModelosJazigos");

            migrationBuilder.DropColumn(
                name: "Codigo",
                table: "ModelosJazigos");

            migrationBuilder.DropColumn(
                name: "DataAquisicao",
                table: "Jazigos");

            migrationBuilder.DropColumn(
                name: "TipoRevestimentoId",
                table: "Jazigos");
        }
    }
}
