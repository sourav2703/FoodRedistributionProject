using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FoodRedistribution.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddListingPhoto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PhotoFileName",
                table: "FoodListings",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PhotoFileName",
                table: "FoodListings");
        }
    }
}
