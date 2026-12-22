using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261222184101_OneClickDownloads : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "General_EnableOneClickDownloads",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "General_EnableOneClickDownloads",
            table: "Settings");
    }
}
