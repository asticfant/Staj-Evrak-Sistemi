using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StajEvrakSistemi.Migrations
{
    /// <inheritdoc />
    public partial class BelgeDegisikligi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DegisiklikNedeni",
                table: "Documents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DegisiklikSayisi",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "OnaydanSonraDegisti",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "SonDegisiklikTarihi",
                table: "Documents",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DegisiklikNedeni",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "DegisiklikSayisi",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "OnaydanSonraDegisti",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "SonDegisiklikTarihi",
                table: "Documents");
        }
    }
}
