using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261221135640_AutoBeatmapEffect : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "General_AutoBeatmapEffect",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "General_AutoBeatmapEffect",
            table: "Settings");
    }
}
