using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FoodRedistribution.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLiveDeliveryTrackingAndRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "LastKnownLat",
                table: "Reservations",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "LastKnownLng",
                table: "Reservations",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LocationUpdatedAtUtc",
                table: "Reservations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OnTheWayAtUtc",
                table: "Reservations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PickedUpAtUtc",
                table: "Reservations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupProofPhotoUrl",
                table: "Reservations",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VolunteerAssignedAtUtc",
                table: "Reservations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VolunteerName",
                table: "Reservations",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VolunteerPhone",
                table: "Reservations",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VolunteerVehicleNo",
                table: "Reservations",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ClaimChatMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClaimId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    SenderRole = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    SentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClaimChatMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClaimChatMessages_Reservations_ClaimId",
                        column: x => x.ClaimId,
                        principalTable: "Reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HandoverRatings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClaimId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stars = table.Column<int>(type: "int", nullable: false),
                    Tags = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Comment = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HandoverRatings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HandoverRatings_Reservations_ClaimId",
                        column: x => x.ClaimId,
                        principalTable: "Reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClaimChatMessages_ClaimId_SentAtUtc",
                table: "ClaimChatMessages",
                columns: new[] { "ClaimId", "SentAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_HandoverRatings_ClaimId_FromUserId",
                table: "HandoverRatings",
                columns: new[] { "ClaimId", "FromUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HandoverRatings_ToUserId_CreatedAtUtc",
                table: "HandoverRatings",
                columns: new[] { "ToUserId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClaimChatMessages");

            migrationBuilder.DropTable(
                name: "HandoverRatings");

            migrationBuilder.DropColumn(
                name: "LastKnownLat",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "LastKnownLng",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "LocationUpdatedAtUtc",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "OnTheWayAtUtc",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "PickedUpAtUtc",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "PickupProofPhotoUrl",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "VolunteerAssignedAtUtc",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "VolunteerName",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "VolunteerPhone",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "VolunteerVehicleNo",
                table: "Reservations");
        }
    }
}
