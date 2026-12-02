using BookKiosk.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BookKiosk.Infrastructure.Data.Configurations;

public sealed class VoucherRedemptionConfiguration : IEntityTypeConfiguration<VoucherRedemption>
{
    public void Configure(EntityTypeBuilder<VoucherRedemption> builder)
    {
        builder.HasKey(x => x.VoucherRedemptionId);
        builder.ToTable(t => t.HasCheckConstraint("CK_VoucherRedemptions_Status", "[Status] IN (1,2,3)"));
        builder.HasIndex(x => x.OrderId).IsUnique();
        builder.HasIndex(x => new { x.PromotionId, x.Status });
        builder.HasIndex(x => new { x.PromotionId, x.MemberId, x.Status });
        builder.HasOne(x => x.Voucher).WithMany(v => v.Redemptions)
            .HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Order).WithOne(o => o.VoucherRedemption)
            .HasForeignKey<VoucherRedemption>(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Member).WithMany(m => m.VoucherRedemptions)
            .HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
    }
}
