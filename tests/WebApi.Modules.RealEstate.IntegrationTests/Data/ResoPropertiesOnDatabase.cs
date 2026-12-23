using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>The RESO Web API's filter, ordering, paging, count and media on a real database (SQLite): only listings on the market, only RESO fields.</summary>
public sealed class ResoPropertiesOnDatabase : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private readonly RealEstateDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private async Task<Listing> AddAsync(string title, decimal price, string city, int beds, ListingStatus status, string tenant = "acme", ListingPurpose purpose = ListingPurpose.ForSale)
    {
        await using var context = _database.For(tenant);
        var listing = Listing.Create("agent-1", new ListingDetails(title, purpose, "Residential", "Apartment", price, "EGP", BedroomsTotal: beds, LivingArea: 100m,
            Country: "EG", City: city, PublicRemarks: "remarks " + title, Latitude: 30.01m, Longitude: 31.43m), Now);
        if (status != ListingStatus.Draft) listing.ChangeStatus(status, null, Now);
        return await new EfRepository<Listing>(context).AddAsync(listing, Ct);
    }

    private async Task<ResoPage> ListAsync(ResoOptions options, string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        var result = await new GetResoPropertiesHandler(new EfRepository<Listing>(context), new EfRepository<AgentProfile>(context)).Handle(new GetResoPropertiesQuery(options), Ct);
        result.IsSuccess.ShouldBeTrue(string.Join(";", result.ValidationErrors.Select(e => e.ErrorMessage)));
        return result.Value;
    }

    [Fact]
    public async Task AListingNamesItsAgentAndAgencyOnlyWhileTheAgentIsListed()
    {
        var unit = Guid.NewGuid();
        var listed = await AddAsync("listed", 1m, "Cairo", 1, ListingStatus.Active);
        await using (var context = _database.For("acme"))
            await new EfRepository<AgentProfile>(context).AddAsync(AgentProfile.Create("agent-1", "Mona", unit, "Nile Homes", "I agree", Now), Ct);

        var page = await ListAsync(new ResoOptions());
        Guid memberKey;
        await using (var read = _database.For("acme")) memberKey = (await new EfRepository<AgentProfile>(read).ListAsync(Ct)).Single().MemberKey;

        page.Items.Single()["ListAgentKey"]!.ToString().ShouldBe(memberKey.ToString());
        page.Items.Single()["ListOfficeKey"]!.ToString().ShouldBe(unit.ToString("N"));
        page.Items.Single()["ListAgentKey"]!.ToString().ShouldNotBe("agent-1");

        // The agent withdraws: the listing stays, but names nobody.
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<AgentProfile>(context);
            await repo.DeleteAsync((await repo.ListAsync(Ct)).Single(), Ct);
        }
        var after = (await ListAsync(new ResoOptions(Select: "ListAgentKey,ListOfficeKey"))).Items.Single();
        after["ListAgentKey"].ShouldBeNull();
        after["ListOfficeKey"].ShouldBeNull();
        listed.ListAgentKey.ShouldBe("agent-1");
    }

    [Fact]
    public async Task ListingsCanBeFilteredByTheirAgentOrAgency()
    {
        var unit = Guid.NewGuid();
        await AddAsync("one", 1m, "Cairo", 1, ListingStatus.Active);
        await using (var context = _database.For("acme"))
        {
            var other = Listing.Create("agent-2", new ListingDetails("two", ListingPurpose.ForSale, "Residential", "Apartment", 2m, "EGP", Country: "EG", City: "Giza"), Now);
            other.ChangeStatus(ListingStatus.Active, null, Now);
            await new EfRepository<Listing>(context).AddAsync(other, Ct);
            var profiles = new EfRepository<AgentProfile>(context);
            await profiles.AddAsync(AgentProfile.Create("agent-1", "Mona", unit, "Nile Homes", "I agree", Now), Ct);
            await profiles.AddAsync(AgentProfile.Create("agent-2", "Omar", unit, "Nile Homes", "I agree", Now), Ct);
        }
        Guid first;
        await using (var read = _database.For("acme")) first = (await new EfRepository<AgentProfile>(read).ListAsync(Ct)).Single(p => p.UserId == "agent-1").MemberKey;

        (await ListAsync(new ResoOptions(Filter: $"ListAgentKey eq '{first}'"))).Items.Count.ShouldBe(1);
        (await ListAsync(new ResoOptions(Filter: $"ListAgentKey eq '{first}'", Select: "City"))).Items.Single()["City"]!.ToString().ShouldBe("Cairo");
        (await ListAsync(new ResoOptions(Filter: $"ListOfficeKey eq '{unit:N}'", OrderBy: "City"))).Items.Count.ShouldBe(2);
        (await ListAsync(new ResoOptions(Filter: $"ListAgentKey ne '{first}'", Select: "City"))).Items.Single()["City"]!.ToString().ShouldBe("Giza");
        (await ListAsync(new ResoOptions(Filter: $"ListAgentKey eq '{Guid.NewGuid()}'"))).Items.ShouldBeEmpty();
        (await ListAsync(new ResoOptions(Filter: $"ListOfficeKey eq '{Guid.NewGuid():N}'", Count: true))).Count.ShouldBe(0);
    }

    [Fact]
    public async Task OnlyListingsOnTheMarketOfTheTenantAreServed()
    {
        await AddAsync("on", 1_000_000m, "Cairo", 2, ListingStatus.Active);
        await AddAsync("soon", 2_000_000m, "Cairo", 3, ListingStatus.ComingSoon);
        await AddAsync("draft", 3_000_000m, "Cairo", 3, ListingStatus.Draft);
        await AddAsync("sold", 4_000_000m, "Cairo", 3, ListingStatus.Active);
        await AddAsync("other tenant", 5_000_000m, "Cairo", 3, ListingStatus.Active, tenant: "globex");
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var sold = (await repo.ListAsync(Ct)).Single(l => l.Title == "sold");
            sold.ChangeStatus(ListingStatus.Closed, 4_000_000m, Now);
            await repo.UpdateAsync(sold, Ct);
        }

        var page = await ListAsync(new ResoOptions(Count: true, OrderBy: "ListPrice"));

        page.Items.Select(i => i["ListPrice"]!.GetValue<decimal>()).ShouldBe([1_000_000m, 2_000_000m]);
        page.Items.Select(i => i["StandardStatus"]!.ToString()).ShouldBe(["Active", "Coming Soon"]);
        page.Count.ShouldBe(2);
        page.NextSkip.ShouldBeNull();
    }

    [Fact]
    public async Task FilterOrderSelectAndPagingRunInTheDatabase()
    {
        foreach (var (title, price, city, beds) in new[] { ("a", 1m, "Cairo", 1), ("b", 2m, "Cairo", 2), ("c", 3m, "Giza", 3), ("d", 4m, "Cairo", 4) })
            await AddAsync(title, price * 1_000_000m, city, beds, ListingStatus.Active);

        var page = await ListAsync(new ResoOptions(Filter: "City eq 'Cairo' and BedroomsTotal ge 2", OrderBy: "ListPrice desc", Select: "ListPrice,City", Top: 1, Skip: 1, Count: true));

        page.Count.ShouldBe(2);                                              // the count ignores the window
        page.Items.Count.ShouldBe(1);
        page.Items[0]["ListPrice"]!.GetValue<decimal>().ShouldBe(2_000_000m);
        page.Items[0].Select(p => p.Key).ShouldBe(["ListingKey", "ListPrice", "City"]);
        (await ListAsync(new ResoOptions(Filter: "contains(PublicRemarks,'remarks c') and X_Purpose eq 'Sale'"))).Items.Count.ShouldBe(1);
        (await ListAsync(new ResoOptions(Filter: "City eq 'x'' or 1 eq 1'"))).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task WithoutATopThePageIsCutAndTheNextOneIsNamed()
    {
        for (var i = 0; i < 103; i++) await AddAsync($"l{i}", 1_000m + i, "Cairo", 2, ListingStatus.Active);

        var first = await ListAsync(new ResoOptions());
        var second = await ListAsync(new ResoOptions(Skip: first.NextSkip));

        first.Items.Count.ShouldBe(100);
        first.NextSkip.ShouldBe(100);
        second.Items.Count.ShouldBe(3);
        second.NextSkip.ShouldBeNull();
        first.Items.Concat(second.Items).Select(i => i["ListingKey"]!.ToString()).Distinct().Count().ShouldBe(103); // no repeat, no gap
    }

    [Fact]
    public async Task MediaComesWithExpandAndOneListingIsReadByKey()
    {
        var saved = await AddAsync("a", 1_000_000m, "Cairo", 2, ListingStatus.Active);
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Listing>(context);
            var listing = (await repo.ListAsync(Ct)).Single();
            listing.SetMedia([new MediaInput(MediaKind.Photo, "https://cdn.example/1.jpg", null, "Front"), new MediaInput(MediaKind.FloorPlan, "https://cdn.example/plan.pdf")], Now);
            await repo.UpdateAsync(listing, Ct);
        }

        var withMedia = (await ListAsync(new ResoOptions(Expand: "Media"))).Items.Single();
        var without = (await ListAsync(new ResoOptions())).Items.Single();

        var media = withMedia["Media"]!.AsArray();
        media.Select(m => (m!["MediaCategory"]!.ToString(), m["MediaURL"]!.ToString(), m["Order"]!.GetValue<int>())).ShouldBe([("Photo", "https://cdn.example/1.jpg", 0), ("Floor Plan", "https://cdn.example/plan.pdf", 1)]);
        media[0]!["ResourceRecordKey"]!.ToString().ShouldBe(saved.ListingKey.ToString());
        without.ContainsKey("Media").ShouldBeFalse();

        await using var read = _database.For("acme");
        var one = await new GetResoPropertyHandler(new EfRepository<Listing>(read), new EfRepository<AgentProfile>(read)).Handle(new GetResoPropertyQuery(saved.ListingKey, null, "Media"), Ct);
        one.IsSuccess.ShouldBeTrue();
        one.Value["City"]!.ToString().ShouldBe("Cairo");
        (await new GetResoPropertyHandler(new EfRepository<Listing>(read), new EfRepository<AgentProfile>(read)).Handle(new GetResoPropertyQuery(Guid.NewGuid(), null, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
    }

    [Fact]
    public async Task ADraftIsNotFoundByItsKeyAndABadQueryIsInvalid()
    {
        var draft = await AddAsync("draft", 1m, "Cairo", 1, ListingStatus.Draft);
        await using var context = _database.For("acme");

        (await new GetResoPropertyHandler(new EfRepository<Listing>(context), new EfRepository<AgentProfile>(context)).Handle(new GetResoPropertyQuery(draft.ListingKey, null, null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
        (await new GetResoPropertiesHandler(new EfRepository<Listing>(context), new EfRepository<AgentProfile>(context)).Handle(new GetResoPropertiesQuery(new ResoOptions(Filter: "Owner eq 'x'")), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.Invalid);
    }
}
