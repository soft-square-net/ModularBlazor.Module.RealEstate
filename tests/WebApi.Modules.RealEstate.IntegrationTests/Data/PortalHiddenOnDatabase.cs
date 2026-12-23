using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>Two agencies' copies of one flat, against SQLite: the finder sees them, hiding one takes it off every public query and staff can show it again.</summary>
public sealed class PortalHiddenOnDatabase : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly RealEstateDatabase _database = new();
    private readonly TestClock _clock = new(Now);

    public void Dispose() => _database.Dispose();

    private async Task<(Listing A, Listing B)> SetUpAsync()
    {
        await using var context = _database.For("acme");
        var repo = new EfRepository<Listing>(context);
        ListingDetails Details(decimal area, decimal price) =>
            new("Flat", ListingPurpose.ForSale, "Residential", "Apartment", price, "EGP", BedroomsTotal: 3, LivingArea: area, Country: "EG", City: "Cairo", PublicRemarks: "x");
        var a = await repo.AddAsync(Listing.Import("bot", Details(120, 2_000_000), ListingStatus.Active, Now, null, "agency:cairo-homes"), Ct);
        var b = await repo.AddAsync(Listing.Import("bot", Details(121, 2_030_000), ListingStatus.Active, Now, null, "agency:nile-estates"), Ct);
        return (a, b);
    }

    [Fact]
    public async Task The_finder_reads_the_agencies_listings_and_hiding_one_takes_it_off_the_public_queries_and_staff_can_show_it_again()
    {
        var (a, b) = await SetUpAsync();
        await using (var context = _database.For("acme"))
        {
            var groups = (await new ListPossibleDuplicatesHandler(new EfRepository<Listing>(context)).Handle(new ListPossibleDuplicatesQuery(), Ct)).Value;
            groups.Single().Items.Select(i => i.Id).ShouldBe([a.Id, b.Id]);
        }

        await using (var context = _database.For("acme"))
        {
            var handler = new SetListingPortalHiddenHandler(new EfRepository<Listing>(context), _clock);
            (await handler.Handle(new SetListingPortalHiddenCommand(b.Id, b.Version, true, "same flat"), Ct)).Value.Hidden.ShouldBeTrue();
        }

        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            (await repo.FirstOrDefaultAsync(new ListingOnMarketByKeySpec(b.ListingKey), Ct)).ShouldBeNull();
            (await repo.FirstOrDefaultAsync(new ListingOnMarketByKeySpec(a.ListingKey), Ct)).ShouldNotBeNull();
            (await repo.ListAsync(new PublicFeedSpec(1, 50), Ct)).Select(l => l.Id).ShouldBe([a.Id]);
            (await repo.ListAsync(new ResoPropertiesSpec(null, [], 0, 50, false), Ct)).Select(l => l.Id).ShouldBe([a.Id]);
            (await repo.FirstOrDefaultAsync(new ResoPropertyByKeySpec(b.ListingKey, false), Ct)).ShouldBeNull();
            // Staff still see it, and the finder still lists it (as hidden) so it can be shown again.
            (await repo.FirstOrDefaultAsync(new ListingReadByIdSpec(b.Id), Ct))!.PortalHiddenNote.ShouldBe("same flat");
            (await new ListPossibleDuplicatesHandler(repo).Handle(new ListPossibleDuplicatesQuery(), Ct)).Value.Single().Items.Single(i => i.Id == b.Id).Hidden.ShouldBeTrue();
        }

        await using (var context = _database.For("acme"))
        {
            var current = (await new EfRepository<Listing>(context).FirstOrDefaultAsync(new ListingReadByIdSpec(b.Id), Ct))!;
            var handler = new SetListingPortalHiddenHandler(new EfRepository<Listing>(context), _clock);
            // A stale version is refused; the right one shows it again.
            (await handler.Handle(new SetListingPortalHiddenCommand(b.Id, current.Version - 1, false, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.Conflict);
            (await handler.Handle(new SetListingPortalHiddenCommand(b.Id, current.Version, false, null), Ct)).Value.Hidden.ShouldBeFalse();
        }
        await using (var context = _database.For("acme"))
            (await new EfRepository<Listing>(context).FirstOrDefaultAsync(new ListingOnMarketByKeySpec(b.ListingKey), Ct)).ShouldNotBeNull();
    }
}
