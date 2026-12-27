using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261227172624_BeatmapCache : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Beatmaps",
            columns: table => new
            {
                Path = table.Column<string>(type: "TEXT", nullable: false),
                FolderModifiedTicks = table.Column<long>(type: "INTEGER", nullable: false),
                InfoModifiedTicks = table.Column<long>(type: "INTEGER", nullable: false),
                Info = table.Column<byte[]>(type: "BLOB", nullable: false),
                Files = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Beatmaps", x => x.Path);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Beatmaps");
    }
}
