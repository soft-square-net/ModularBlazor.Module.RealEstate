using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Config;

public sealed class ListingConfiguration : IEntityTypeConfiguration<Listing>
{
    public void Configure(EntityTypeBuilder<Listing> listing)
    {
        listing.ToTable("listings");
        listing.HasIndex(l => l.ListingKey).IsUnique();
        // Enums as text: readable in the database and stable when a value is added in the middle.
        listing.Property(l => l.Status).HasConversion<string>().HasMaxLength(24);
        listing.Property(l => l.Purpose).HasConversion<string>().HasMaxLength(16);
        listing.Property(l => l.Origin).HasConversion<string>().HasMaxLength(16).HasDefaultValue(ListingOrigin.Local);
        listing.Property(l => l.SourceName).HasMaxLength(Listing.SourceNameLength);
        listing.Property(l => l.PortalHiddenNote).HasMaxLength(Listing.HiddenNoteLength);
        listing.HasIndex(l => new { l.TenantId, l.SourceName });
        listing.Property(l => l.Title).HasMaxLength(Listing.TitleMaxLength);
        listing.Property(l => l.PropertyType).HasMaxLength(Listing.TypeMaxLength);
        listing.Property(l => l.PropertySubType).HasMaxLength(Listing.TypeMaxLength);
        listing.Property(l => l.ListPrice).HasPrecision(18, 2);
        listing.Property(l => l.OriginalListPrice).HasPrecision(18, 2);
        listing.Property(l => l.ClosePrice).HasPrecision(18, 2);
        listing.Property(l => l.Currency).HasMaxLength(3);
        listing.Property(l => l.LivingArea).HasPrecision(12, 2);
        listing.Property(l => l.Country).HasMaxLength(2);
        listing.Property(l => l.StateOrProvince).HasMaxLength(Listing.NameMaxLength);
        listing.Property(l => l.City).HasMaxLength(Listing.NameMaxLength);
        listing.Property(l => l.UnparsedAddress).HasMaxLength(Listing.AddressMaxLength);
        listing.Property(l => l.Latitude).HasPrecision(9, 6);
        listing.Property(l => l.Longitude).HasPrecision(9, 6);
        // Bounded, so every engine stores it as an ordinary string column (Oracle: NVARCHAR2(2000)).
        listing.Property(l => l.PublicRemarks).HasMaxLength(Listing.RemarksMaxLength);
        listing.Property(l => l.ListAgentKey).HasMaxLength(Listing.UserIdLength);
        listing.Property(l => l.UnitPath).HasMaxLength(UnitPathRules.MaxLength);
        listing.Ignore(l => l.Scopes);
        listing.Ignore(l => l.ReviewLive);
        listing.Ignore(l => l.PicturesToCopy);
        listing.Property(l => l.ReviewRunId).HasMaxLength(Listing.RunIdMaxLength);
        listing.Property(l => l.ReviewNote).HasMaxLength(Listing.ReviewNoteMaxLength);
        listing.Property(l => l.ReviewedBy).HasMaxLength(Listing.UserIdLength);
        listing.HasIndex(l => l.UnitId);
        listing.Property(l => l.Version).IsConcurrencyToken();
        listing.HasIndex(l => new { l.IsFeatured, l.Status });
        // The filters of a list: status first, then the usual narrowing columns.
        listing.HasIndex(l => new { l.Status, l.Purpose, l.City });
        listing.HasIndex(l => l.ListPrice);
        // A place in use cannot be deleted from under its listings (the delete use case says so first).
        listing.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);

        listing.Navigation(l => l.PriceHistory).UsePropertyAccessMode(PropertyAccessMode.Field);
        listing.HasMany(l => l.PriceHistory).WithOne().HasForeignKey(c => c.ListingId).OnDelete(DeleteBehavior.Cascade);
        listing.Navigation(l => l.Media).UsePropertyAccessMode(PropertyAccessMode.Field);
        listing.HasMany(l => l.Media).WithOne().HasForeignKey(m => m.ListingId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ListingMediaConfiguration : IEntityTypeConfiguration<ListingMedia>
{
    public void Configure(EntityTypeBuilder<ListingMedia> media)
    {
        media.ToTable("listing_media");
        media.Property(m => m.Kind).HasConversion<int>();
        media.Property(m => m.Url).HasMaxLength(Listing.UrlMaxLength);
        media.Property(m => m.AssetId).HasMaxLength(Listing.AssetIdMaxLength);
        media.Property(m => m.SourceUrl).HasMaxLength(Listing.UrlMaxLength);
        media.Property(m => m.ContentHash).HasMaxLength(ListingMedia.HashLength);
        media.Ignore(m => m.IsCopy);
        media.Ignore(m => m.NeedsCopy);
        media.HasIndex(m => m.ContentHash);
        media.Property(m => m.Caption).HasMaxLength(Listing.CaptionMaxLength);
        media.HasIndex(m => new { m.ListingId, m.SortOrder });
    }
}

public sealed class PriceChangeConfiguration : IEntityTypeConfiguration<PriceChange>
{
    public void Configure(EntityTypeBuilder<PriceChange> change)
    {
        change.ToTable("price_changes");
        change.Property(c => c.OldPrice).HasPrecision(18, 2);
        change.Property(c => c.NewPrice).HasPrecision(18, 2);
        change.Property(c => c.Currency).HasMaxLength(3);
        change.Property(c => c.ChangedBy).HasMaxLength(Listing.UserIdLength);
    }
}

public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> place)
    {
        place.ToTable("locations"); // Kind stays a number, so ordering by it is tree order
        place.Property(l => l.Code).HasMaxLength(Location.CodeMaxLength);
        place.Property(l => l.NameAr).HasMaxLength(Location.NameMaxLength);
        place.Property(l => l.NameEn).HasMaxLength(Location.NameMaxLength);
        place.Property(l => l.Version).IsConcurrencyToken();
        place.HasIndex(l => new { l.TenantId, l.Code }).IsUnique();
        place.HasIndex(l => l.ParentId);
        place.HasOne<Location>().WithMany().HasForeignKey(l => l.ParentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ReviewOccurrenceConfiguration : IEntityTypeConfiguration<ReviewOccurrence>
{
    public void Configure(EntityTypeBuilder<ReviewOccurrence> occurrence)
    {
        occurrence.ToTable("review_occurrences");
        occurrence.HasKey(o => o.Id);
        occurrence.Property(o => o.Id).HasMaxLength(36);
        occurrence.Property(o => o.Event).HasMaxLength(ReviewOccurrence.EventMaxLength);
        // The run is set once by the confirm route; two confirmations at once cannot both win.
        occurrence.Property(o => o.RunId).HasMaxLength(Listing.RunIdMaxLength).IsConcurrencyToken();
        occurrence.HasIndex(o => o.ListingId);
    }
}

public sealed class AppliedReviewCommandConfiguration : IEntityTypeConfiguration<AppliedReviewCommand>
{
    public void Configure(EntityTypeBuilder<AppliedReviewCommand> applied)
    {
        applied.ToTable("review_commands");
        applied.HasKey(c => c.CommandId);
        applied.Property(c => c.CommandId).HasMaxLength(64);
        applied.Property(c => c.RequestHash).HasMaxLength(64);
        applied.Property(c => c.Response).HasMaxLength(AppliedReviewCommand.ResponseMaxLength);
    }
}
