using BookKiosk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookKiosk.Infrastructure.Data.Configurations;

public sealed class PromotionOrderDiscountTierConfiguration : IEntityTypeConfiguration<PromotionOrderDiscountTier>
{
    public void Configure(EntityTypeBuilder<PromotionOrderDiscountTier> builder)
    {
        builder.HasKey(x => new { x.PromotionId, x.TierLevel });
        builder.Property(x => x.MinOrderValue).HasPrecision(18, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_PromotionOrderDiscountTiers_TierLevel", "[TierLevel] IN (1,2,3)");
            t.HasCheckConstraint("CK_PromotionOrderDiscountTiers_MinOrderValue", "[MinOrderValue] >= 0");
            t.HasCheckConstraint("CK_PromotionOrderDiscountTiers_DiscountAmount", "[DiscountAmount] > 0");
        });
        builder.HasOne(x => x.Promotion).WithMany(p => p.OrderDiscountTiers)
            .HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.Cascade);
    }
}
