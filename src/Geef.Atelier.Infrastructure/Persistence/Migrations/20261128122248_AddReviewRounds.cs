using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Geef.Atelier.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds what runs with review rounds store per iteration and finding. Only nullable columns are added, so an image that does not
    /// know them keeps reading and writing the database; there is no way down.
    /// </summary>
    public partial class AddReviewRounds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AdvisorsCostEur",
                table: "Iterations",
                type: "numeric(10,6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Decision",
                table: "Iterations",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "Iterations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CriterionId",
                table: "Findings",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Disposition",
                table: "Findings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }
    }
}
