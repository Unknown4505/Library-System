using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookKiosk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPromotionV8 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PromotionMinOrderValueAtTime",
                table: "Orders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PromotionTierLevelAtTime",
                table: "Orders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoucherCodeAtTime",
                table: "Orders",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PromotionOrderDiscountTiers",
                columns: table => new
                {
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    TierLevel = table.Column<int>(type: "int", nullable: false),
                    MinOrderValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionOrderDiscountTiers", x => new { x.PromotionId, x.TierLevel });
                    table.CheckConstraint("CK_PromotionOrderDiscountTiers_DiscountAmount", "[DiscountAmount] > 0");
                    table.CheckConstraint("CK_PromotionOrderDiscountTiers_MinOrderValue", "[MinOrderValue] >= 0");
                    table.CheckConstraint("CK_PromotionOrderDiscountTiers_TierLevel", "[TierLevel] IN (1,2,3)");
                    table.ForeignKey(
                        name: "FK_PromotionOrderDiscountTiers_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "PromotionId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PromotionVoucherDiscounts",
                columns: table => new
                {
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    MinOrderValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    UsageLimit = table.Column<int>(type: "int", nullable: true),
                    PerMemberLimit = table.Column<int>(type: "int", nullable: true),
                    MemberOnly = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionVoucherDiscounts", x => x.PromotionId);
                    table.CheckConstraint("CK_PromotionVoucherDiscounts_DiscountAmount", "[DiscountAmount] > 0");
                    table.CheckConstraint("CK_PromotionVoucherDiscounts_Benefit", "[DiscountAmount] < [MinOrderValue]");
                    table.CheckConstraint("CK_PromotionVoucherDiscounts_MemberLimit", "[PerMemberLimit] IS NULL OR [MemberOnly] = 1");
                    table.CheckConstraint("CK_PromotionVoucherDiscounts_MinOrderValue", "[MinOrderValue] > 0");
                    table.CheckConstraint("CK_PromotionVoucherDiscounts_PerMemberLimit", "[PerMemberLimit] IS NULL OR [PerMemberLimit] >= 1");
                    table.CheckConstraint("CK_PromotionVoucherDiscounts_UsageLimit", "[UsageLimit] IS NULL OR [UsageLimit] >= 1");
                    table.ForeignKey(
                        name: "FK_PromotionVoucherDiscounts_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "PromotionId",
                        onDelete: ReferentialAction.Cascade);
                });

            // Preserve every V7.1 order-discount benefit as a legacy level 1.
            // Levels 2/3 are deliberately not invented; CMS labels these rows as legacy
            // until an administrator explicitly supplies a valid three-tier replacement.
            migrationBuilder.Sql("""
                INSERT INTO [PromotionOrderDiscountTiers]
                    ([PromotionId], [TierLevel], [MinOrderValue], [DiscountAmount])
                SELECT legacy.[PromotionId], 1, legacy.[MinOrderValue], legacy.[DiscountAmount]
                FROM [PromotionOrderDiscounts] AS legacy
                WHERE NOT EXISTS (
                    SELECT 1 FROM [PromotionOrderDiscountTiers] AS tier
                    WHERE tier.[PromotionId] = legacy.[PromotionId] AND tier.[TierLevel] = 1
                );
                """);

            migrationBuilder.CreateTable(
                name: "VoucherRedemptions",
                columns: table => new
                {
                    VoucherRedemptionId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    MemberId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RedeemedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReleasedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VoucherRedemptions", x => x.VoucherRedemptionId);
                    table.CheckConstraint("CK_VoucherRedemptions_Status", "[Status] IN (1,2,3)");
                    table.ForeignKey(
                        name: "FK_VoucherRedemptions_Members_MemberId",
                        column: x => x.MemberId,
                        principalTable: "Members",
                        principalColumn: "MemberId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VoucherRedemptions_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "OrderId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VoucherRedemptions_PromotionVoucherDiscounts_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "PromotionVoucherDiscounts",
                        principalColumn: "PromotionId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PromotionVoucherDiscounts_Code",
                table: "PromotionVoucherDiscounts",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VoucherRedemptions_MemberId",
                table: "VoucherRedemptions",
                column: "MemberId");

            migrationBuilder.CreateIndex(
                name: "IX_VoucherRedemptions_OrderId",
                table: "VoucherRedemptions",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VoucherRedemptions_PromotionId_MemberId_Status",
                table: "VoucherRedemptions",
                columns: new[] { "PromotionId", "MemberId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_VoucherRedemptions_PromotionId_Status",
                table: "VoucherRedemptions",
                columns: new[] { "PromotionId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PromotionOrderDiscountTiers");

            migrationBuilder.DropTable(
                name: "VoucherRedemptions");

            migrationBuilder.DropTable(
                name: "PromotionVoucherDiscounts");

            migrationBuilder.DropColumn(
                name: "PromotionMinOrderValueAtTime",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PromotionTierLevelAtTime",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "VoucherCodeAtTime",
                table: "Orders");
        }
    }
}
