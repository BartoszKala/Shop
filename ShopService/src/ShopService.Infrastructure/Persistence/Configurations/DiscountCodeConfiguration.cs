using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopService.Domain.Entities;

namespace ShopService.Infrastructure.Persistence.Configurations;

internal sealed class DiscountCodeConfiguration : IEntityTypeConfiguration<DiscountCode>
{
    public void Configure(EntityTypeBuilder<DiscountCode> builder)
    {
        builder.HasIndex(d => d.Code).IsUnique();

        builder.Property(d => d.Code).HasMaxLength(DiscountCode.CodeMaxLength);
        builder.Property(d => d.DiscountType).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.DiscountValue).HasPrecision(10, 2);
        builder.Property(d => d.AssignedEmail).HasMaxLength(DiscountCode.EmailMaxLength);
        builder.Property(d => d.Note).HasMaxLength(DiscountCode.NoteMaxLength);
        builder.Property(d => d.Version).IsRowVersion();
    }
}
