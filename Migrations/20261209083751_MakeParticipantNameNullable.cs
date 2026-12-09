using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RollCall.Migrations
{
    /// <inheritdoc />
    public partial class MakeParticipantNameNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DisplayName",
                table: "Participants");

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "Participants",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Name",
                table: "Participants");

            migrationBuilder.AddColumn<string>(
                name: "DisplayName",
                table: "Participants",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }
    }
}
