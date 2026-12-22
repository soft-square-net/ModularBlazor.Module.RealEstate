using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

public sealed class EfRepositoryLocations : IDisposable
{
    private readonly RealEstateDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task StoresTheTreePerTenantAndFindsByCode()
    {
        await using (var acme = _database.For("acme"))
        {
            var repo = new EfRepository<Location>(acme);
            var cairo = await repo.AddAsync(Location.Create(LocationKind.Governorate, null, "cairo", "القاهرة", "Cairo"), Ct);
            await repo.AddAsync(Location.Create(LocationKind.City, cairo, "new-cairo", "القاهرة الجديدة", "New Cairo"), Ct);
        }
        await using (var globex = _database.For("globex"))
            await new EfRepository<Location>(globex).AddAsync(Location.Create(LocationKind.Governorate, null, "cairo", "القاهرة", "Cairo"), Ct); // same code, other tenant

        await using var check = _database.For("acme");
        var places = new EfRepository<Location>(check);
        (await places.ListAsync(new LocationsSpec(), Ct)).Select(l => l.Code).ShouldBe(["cairo", "new-cairo"]);
        (await places.AnyAsync(new LocationByCodeSpec("new-cairo"), Ct)).ShouldBeTrue();
        var cairoId = (await places.FirstOrDefaultAsync(new LocationByCodeSpec("cairo"), Ct))!.Id;
        (await places.ListAsync(new LocationsSpec(cairoId), Ct)).Select(l => l.Code).ShouldBe(["new-cairo"]);
    }

    [Fact]
    public async Task ACodeIsUniqueInATenant()
    {
        await using var context = _database.For("acme");
        var repo = new EfRepository<Location>(context);
        await repo.AddAsync(Location.Create(LocationKind.Governorate, null, "giza", "الجيزة", "Giza"), Ct);

        await Should.ThrowAsync<DbUpdateException>(() => repo.AddAsync(Location.Create(LocationKind.Governorate, null, "giza", "الجيزة", "Giza"), Ct));
    }

    [Fact]
    public async Task ListingsAreFoundByTheirLocation()
    {
        int placeId;
        await using (var context = _database.For("acme"))
            placeId = (await new EfRepository<Location>(context).AddAsync(Location.Create(LocationKind.Governorate, null, "cairo", "القاهرة", "Cairo"), Ct)).Id;
        await using (var context = _database.For("acme"))
        {
            var details = new ListingDetails("A", ListingPurpose.ForSale, "Residential", LocationId: placeId);
            var repo = new EfRepository<Listing>(context);
            await repo.AddAsync(Listing.Create("agent-1", details, DateTimeOffset.UnixEpoch), Ct);
            await repo.AddAsync(Listing.Create("agent-1", details with { Title = "B", LocationId = null }, DateTimeOffset.UnixEpoch), Ct);
        }

        await using var check = _database.For("acme");
        var found = await new EfRepository<Listing>(check).ListAsync(new ListingsPageSpec(new ListingFilter(LocationId: placeId), 1, 20), Ct);
        found.Select(l => l.Title).ShouldBe(["A"]);
        (await new EfRepository<Listing>(check).AnyAsync(new ListingsPageSpec(new ListingFilter(LocationId: placeId), 1, 1), Ct)).ShouldBeTrue();
    }
}
