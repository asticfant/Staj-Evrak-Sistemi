using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StajEvrakSistemi.Migrations
{
    /// <inheritdoc />
    public partial class MimariIyilestirmeler : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // --- Documents: eşzamanlılık damgası ve arka plan kuyruğu bayrağı ---
            migrationBuilder.AddColumn<Guid>(
                name: "Surum",
                table: "Documents",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<bool>(
                name: "IslemBekliyor",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // --- Users: hesap durumu, oturum damgası, zorunlu şifre değişimi, kurucu admin ---
            migrationBuilder.AddColumn<bool>(
                name: "AktifMi",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "GuvenlikDamgasi",
                table: "Users",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "SifreDegistirmeli",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "KurucuMu",
                table: "Users",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Surum", table: "Documents");
            migrationBuilder.DropColumn(name: "IslemBekliyor", table: "Documents");
            migrationBuilder.DropColumn(name: "AktifMi", table: "Users");
            migrationBuilder.DropColumn(name: "GuvenlikDamgasi", table: "Users");
            migrationBuilder.DropColumn(name: "SifreDegistirmeli", table: "Users");
            migrationBuilder.DropColumn(name: "KurucuMu", table: "Users");
        }
    }
}
