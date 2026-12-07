using BookKiosk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookKiosk.Infrastructure.Data.Configurations;

public sealed class OrderAppliedPromotionConfiguration : IEntityTypeConfiguration<OrderAppliedPromotion>
{
    public void Configure(EntityTypeBuilder<OrderAppliedPromotion> builder)
    {
        builder.HasKey(x => x.OrderAppliedPromotionId);
        builder.HasIndex(x => new { x.OrderId, x.PromotionTypeAtTime }).IsUnique();
        builder.Property(x => x.PromotionNameAtTime).HasMaxLength(255).IsRequired();
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.Property(x => x.MinOrderValueAtTime).HasPrecision(18, 2);
        builder.Property(x => x.VoucherCodeAtTime).HasMaxLength(32).IsUnicode(false);
        builder.HasOne(x => x.Order).WithMany(x => x.AppliedPromotions)
            .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Promotion).WithMany()
            .HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.SetNull);
    }
}
