using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>Who sees which lead (phase A2) against a real database (SQLite), and the one-off fill of the unit paths of older leads.</summary>
public sealed class LeadVisibilityOnDatabase : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly Guid Branch = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Team = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly string BranchPath = "/" + UnitPathRules.Id(Branch);
    private static readonly string TeamPath = BranchPath + "/" + UnitPathRules.Id(Team);
    private static readonly string OtherPath = "/" + UnitPathRules.Id(Guid.Parse("33333333-3333-3333-3333-333333333333"));
    private readonly RealEstateDatabase _database = new();

    private static ListingDetails Details() => new("Apartment - Cairo", ListingPurpose.ForSale, "Residential", "Apartment", 1_000_000m, "EGP", Country: "EG", City: "Cairo");

    public void Dispose() => _database.Dispose();

    private async Task SeedAsync()
    {
        await using var context = _database.For("acme");
        var repo = new EfRepository<Lead>(context);
        foreach (var (name, agent, unit, assigned) in new (string, string, string?, string?)[]
        {
            ("InTeam", "agent-9", TeamPath, null), ("InBranch", "agent-9", BranchPath, null), ("Elsewhere", "agent-9", OtherPath, null),
            ("NoUnit", "agent-9", null, null), ("MyListing", "clerk", OtherPath, null), ("HandedToMe", "agent-9", OtherPath, "clerk"),
            ("MineButTaken", "clerk", OtherPath, "user-2"),
        })
        {
            var lead = Lead.Create(7, agent, new LeadInput(name, "01001234567", null, null, "I agree", "en"), Now, 24, unitPath: unit);
            if (assigned is not null) lead.Assign(assigned, "boss", Now);
            await repo.AddAsync(lead, Ct);
        }
    }

    private static IAccessScopes Caller(string me, params string[] scopes)
    {
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns(me);
        access.ScopesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([.. scopes]);
        return access;
    }

    private async Task<string[]> InboxAsync(IAccessScopes access)
    {
        await using var context = _database.For("acme");
        var page = await new ListLeadsHandler(new EfRepository<Lead>(context), Options.Create(new RealEstateOptions()), access).Handle(new ListLeadsQuery(new LeadFilter()), Ct);
        page.IsSuccess.ShouldBeTrue();
        page.Value.Total.ShouldBe(page.Value.Items.Count);
        return [.. page.Value.Items.Select(l => l.Name).Order()];
    }

    [Fact]
    public async Task ATenantGrantSeesAllAUnitGrantSeesItsUnitAndOwnLeadsAndNoGrantSeesOnlyOwnInTheMyLeadsList()
    {
        await SeedAsync();

        (await InboxAsync(Caller("head", AccessScope.Tenant))).Length.ShouldBe(7);
        (await InboxAsync(Caller("clerk", $"unit:{UnitPathRules.Id(Branch)}"))).ShouldBe(["HandedToMe", "InBranch", "InTeam", "MyListing"]);
        (await InboxAsync(Caller("clerk", $"unit:{UnitPathRules.Id(Team)}"))).ShouldBe(["HandedToMe", "InTeam", "MyListing"]);
        (await InboxAsync(Caller("clerk"))).ShouldBe(["HandedToMe", "MyListing"]);

        await using var context = _database.For("acme");
        var mine = await new ListMyLeadsHandler(new EfRepository<Lead>(context), Options.Create(new RealEstateOptions()), Caller("clerk", AccessScope.Tenant))
            .Handle(new ListMyLeadsQuery(new LeadFilter(Text: "listing")), Ct);
        mine.Value.Items.Select(l => l.Name).ShouldBe(["MyListing"]);
        var mineAll = await new ListMyLeadsHandler(new EfRepository<Lead>(context), Options.Create(new RealEstateOptions()), Caller("clerk", AccessScope.Tenant))
            .Handle(new ListMyLeadsQuery(new LeadFilter()), Ct);
        mineAll.Value.Items.Select(l => l.Name).Order().ShouldBe(["HandedToMe", "MyListing"]); // a tenant grant does not widen "mine"
    }

    [Fact]
    public async Task TheExportFollowsTheSameVisibility()
    {
        await SeedAsync();
        await using var context = _database.For("acme");

        var csv = await new ExportLeadsHandler(new EfRepository<Lead>(context), Caller("clerk", $"unit:{UnitPathRules.Id(Team)}")).Handle(new ExportLeadsQuery(new LeadFilter()), Ct);

        csv.Value.ShouldContain("InTeam");
        csv.Value.ShouldContain("MyListing");
        csv.Value.ShouldNotContain("Elsewhere");
        csv.Value.ShouldNotContain("InBranch");
    }

    [Fact]
    public async Task TheBackfillGivesOlderLeadsTheUnitOfTheirListingOnceAndTouchesNothingElse()
    {
        int inUnit, withoutUnit;
        await using (var context = _database.For("acme"))
        {
            var listings = new EfRepository<Listing>(context);
            var a = Listing.Create("agent-9", Details(), Now);
            a.SetUnit(Team, TeamPath, Now);
            var b = Listing.Create("agent-9", Details(), Now);
            await listings.AddAsync(a, Ct);
            await listings.AddAsync(b, Ct);
            inUnit = a.Id;
            withoutUnit = b.Id;
            var leads = new EfRepository<Lead>(context);
            foreach (var listing in new[] { inUnit, withoutUnit })
                await leads.AddAsync(Lead.Create(listing, "agent-9", new LeadInput("Mona", "01001234567", null, null, "I agree", "en"), Now, 24), Ct);
        }

        await using (var context = _database.For("acme"))
            (await new LeadUnitBackfill(new EfRepository<Listing>(context), new EfRepository<Lead>(context)).RunAsync(Ct)).ShouldBe(1);
        await using (var context = _database.For("acme"))
        {
            var all = await new EfRepository<Lead>(context).ListAsync(Ct);
            all.Single(l => l.ListingId == inUnit).UnitPath.ShouldBe(TeamPath);
            all.Single(l => l.ListingId == withoutUnit).UnitPath.ShouldBeNull();
            (await new LeadUnitBackfill(new EfRepository<Listing>(context), new EfRepository<Lead>(context)).RunAsync(Ct)).ShouldBe(0);
        }
    }
}
