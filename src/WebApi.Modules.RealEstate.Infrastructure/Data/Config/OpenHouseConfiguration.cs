using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Config;

public sealed class OpenHouseConfiguration : IEntityTypeConfiguration<OpenHouse>
{
    public void Configure(EntityTypeBuilder<OpenHouse> house)
    {
        house.ToTable("open_houses");
        house.Property(o => o.Remarks).HasMaxLength(OpenHouse.RemarksMaxLength);
        house.HasOne(o => o.Listing).WithMany().HasForeignKey(o => o.ListingId).OnDelete(DeleteBehavior.Cascade);
        house.HasIndex(o => o.OpenHouseKey).IsUnique();
        house.HasIndex(o => new { o.ListingId, o.StartsAt });
        house.HasIndex(o => o.EndsAt);
    }
}
