using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Config;

public sealed class ImportedListingConfiguration : IEntityTypeConfiguration<ImportedListing>
{
    public void Configure(EntityTypeBuilder<ImportedListing> row)
    {
        row.ToTable("imported_listings");
        row.Property(r => r.SourceName).HasMaxLength(ImportedListing.SourceNameLength);
        row.Property(r => r.SourceKey).HasMaxLength(ImportedListing.SourceKeyLength);
        row.Property(r => r.ContentHash).HasMaxLength(ImportedListing.HashLength);
        row.HasIndex(r => new { r.TenantId, r.SourceName, r.SourceKey }).IsUnique();
        row.HasIndex(r => r.ListingId);
    }
}

public sealed class ImportStateConfiguration : IEntityTypeConfiguration<ImportState>
{
    public void Configure(EntityTypeBuilder<ImportState> state)
    {
        state.ToTable("import_states");
        state.Property(s => s.SourceName).HasMaxLength(ImportedListing.SourceNameLength);
        state.Property(s => s.LastError).HasMaxLength(ImportState.ErrorLength);
        state.Property(s => s.LastSkipReasons).HasMaxLength(ImportState.ReasonsLength);
        state.Property(s => s.LockedUntil).IsConcurrencyToken();
        state.HasIndex(s => new { s.TenantId, s.SourceName }).IsUnique();
    }
}
