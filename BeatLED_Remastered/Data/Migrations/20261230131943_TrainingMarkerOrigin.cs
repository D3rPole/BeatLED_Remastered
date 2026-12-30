using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261230131943_TrainingMarkerOrigin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "MarkersFrom",
            table: "TrainingMaps",
            type: "TEXT",
            nullable: true);

        // So far there were only markers that the user had set.
        migrationBuilder.Sql("UPDATE TrainingMaps SET MarkersFrom = 'User' WHERE Folder IN (SELECT Folder FROM TrainingMarkers)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "MarkersFrom",
            table: "TrainingMaps");
    }
}
