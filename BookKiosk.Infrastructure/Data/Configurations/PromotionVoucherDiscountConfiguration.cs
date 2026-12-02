using BookKiosk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookKiosk.Infrastructure.Data.Configurations;

public sealed class PromotionVoucherDiscountConfiguration : IEntityTypeConfiguration<PromotionVoucherDiscount>
{
    public void Configure(EntityTypeBuilder<PromotionVoucherDiscount> builder)
    {
        builder.HasKey(x => x.PromotionId);
        builder.Property(x => x.Code).HasMaxLength(32).IsUnicode(false).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.MinOrderValue).HasPrecision(18, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_PromotionVoucherDiscounts_MinOrderValue", "[MinOrderValue] > 0");
            t.HasCheckConstraint("CK_PromotionVoucherDiscounts_DiscountAmount", "[DiscountAmount] > 0");
            t.HasCheckConstraint("CK_PromotionVoucherDiscounts_UsageLimit", "[UsageLimit] IS NULL OR [UsageLimit] >= 1");
            t.HasCheckConstraint("CK_PromotionVoucherDiscounts_PerMemberLimit", "[PerMemberLimit] IS NULL OR [PerMemberLimit] >= 1");
            t.HasCheckConstraint("CK_PromotionVoucherDiscounts_Benefit", "[DiscountAmount] < [MinOrderValue]");
            t.HasCheckConstraint("CK_PromotionVoucherDiscounts_MemberLimit", "[PerMemberLimit] IS NULL OR [MemberOnly] = 1");
        });
        builder.HasOne(x => x.Promotion).WithOne(p => p.VoucherDiscount)
            .HasForeignKey<PromotionVoucherDiscount>(x => x.PromotionId).OnDelete(DeleteBehavior.Cascade);
    }
}
