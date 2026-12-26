using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261226202816_BeatmapMetadata : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BeatmapChroma");

        migrationBuilder.AddColumn<int>(
            name: "General_MinLightsPerMinute",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: 20);

        migrationBuilder.CreateTable(
            name: "BeatmapMetadata",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", nullable: false),
                IsChroma = table.Column<bool>(type: "INTEGER", nullable: false),
                LightEvents = table.Column<int>(type: "INTEGER", nullable: false),
                TotalEvents = table.Column<int>(type: "INTEGER", nullable: false),
                GroupLightEvents = table.Column<int>(type: "INTEGER", nullable: false),
                SongSeconds = table.Column<double>(type: "REAL", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BeatmapMetadata", x => x.Key);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BeatmapMetadata");

        migrationBuilder.DropColumn(
            name: "General_MinLightsPerMinute",
            table: "Settings");

        migrationBuilder.CreateTable(
            name: "BeatmapChroma",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", nullable: false),
                IsChroma = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BeatmapChroma", x => x.Key);
            });
    }
}
