using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261225201514_BeatmapChromaCache : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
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

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BeatmapChroma");
    }
}
