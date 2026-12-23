using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "realestate" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity, stamps the
/// tenant on save and dispatches domain events. The entity mappings are the <c>IEntityTypeConfiguration</c> classes in
/// <c>Data/Config</c>; the migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>.
/// <para><see cref="UsesIntegrationEvents"/> maps the platform's integration outbox and inbox (tables
/// <c>integration_outbox</c> and <c>integration_inbox</c> in this schema; migration <c>IntegrationEvents</c>). A module
/// that neither publishes nor subscribes removes the override, that migration and <c>AddIntegrationEvents</c>.</para>
/// </summary>
public sealed class RealEstateDbContext(DbContextOptions<RealEstateDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "realestate";

    protected override bool UsesIntegrationEvents => true;

    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<AgentProfile> AgentProfiles => Set<AgentProfile>();
    public DbSet<OpenHouse> OpenHouses => Set<OpenHouse>();
    public DbSet<ReviewOccurrence> ReviewOccurrences => Set<ReviewOccurrence>();
    public DbSet<AppliedReviewCommand> AppliedReviewCommands => Set<AppliedReviewCommand>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<ImportedListing> ImportedListings => Set<ImportedListing>();
    public DbSet<ImportState> ImportStates => Set<ImportState>();
    public DbSet<PortalAgency> PortalAgencies => Set<PortalAgency>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
}
