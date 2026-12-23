using Ardalis.Specification;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.OpenHouseAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.OpenHouses;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>Open houses: the record's rules, who may add or delete them, and the RESO OpenHouse records.</summary>
public class OpenHouses
{
    private readonly IReadRepository<Listing> _listings = Substitute.For<IReadRepository<Listing>>();
    private readonly IRepository<OpenHouse> _houses = Substitute.For<IRepository<OpenHouse>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly TestClock _clock = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private DateTimeOffset Soon => _clock.Now.AddDays(2);

    public OpenHouses()
    {
        _access.UserId.Returns("agent-9");
        var listing = Listing.Create("agent-9", ListingRules.Details(), _clock.Now);
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    [Fact]
    public async Task TheOwnerAddsAnOpenHouseAndItIsStored()
    {
        OpenHouse? stored = null;
        _houses.CountAsync(Arg.Any<ISpecification<OpenHouse>>(), Arg.Any<CancellationToken>()).Returns(0);
        _houses.AddAsync(Arg.Do<OpenHouse>(h => stored = h), Arg.Any<CancellationToken>()).Returns(c => c.Arg<OpenHouse>());

        var result = await new AddOpenHouseHandler(_listings, _houses, _access, _clock).Handle(new AddOpenHouseCommand(1, Soon, Soon.AddHours(3), "  Bring ID  "), Ct);

        result.IsSuccess.ShouldBeTrue();
        stored!.Remarks.ShouldBe("Bring ID");
        stored.OpenHouseKey.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task SomeoneWithoutTheRightCannotAddOrDelete()
    {
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        _access.HasPermissionAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(false);

        (await new AddOpenHouseHandler(_listings, _houses, _access, _clock).Handle(new AddOpenHouseCommand(1, Soon, Soon.AddHours(2), null), Ct)).Status.ShouldBe(ResultStatus.Forbidden);
        (await new DeleteOpenHouseHandler(_listings, _houses, _access).Handle(new DeleteOpenHouseCommand(1, 5), Ct)).Status.ShouldBe(ResultStatus.Forbidden);
        await _houses.DidNotReceive().AddAsync(Arg.Any<OpenHouse>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AListingHasAtMostThirtyOpenHouses()
    {
        _houses.CountAsync(Arg.Any<ISpecification<OpenHouse>>(), Arg.Any<CancellationToken>()).Returns(OpenHouse.MaxPerListing);

        (await new AddOpenHouseHandler(_listings, _houses, _access, _clock).Handle(new AddOpenHouseCommand(1, Soon, Soon.AddHours(2), null), Ct)).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task DeletingTakesTheEventAndIsQuietWhenItIsGone()
    {
        var house = OpenHouse.Create(1, Soon, Soon.AddHours(2), null, _clock.Now);
        _houses.FirstOrDefaultAsync(Arg.Any<ISpecification<OpenHouse>>(), Arg.Any<CancellationToken>()).Returns(house, (OpenHouse?)null);
        var handler = new DeleteOpenHouseHandler(_listings, _houses, _access);

        (await handler.Handle(new DeleteOpenHouseCommand(1, 5), Ct)).IsSuccess.ShouldBeTrue();
        (await handler.Handle(new DeleteOpenHouseCommand(1, 5), Ct)).IsSuccess.ShouldBeTrue();

        await _houses.Received(1).DeleteAsync(house, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void TheRulesOfTheRecord()
    {
        var now = _clock.Now;
        Should.Throw<DomainException>(() => OpenHouse.Create(1, Soon, Soon, null, now));                                  // ends after it starts
        Should.Throw<DomainException>(() => OpenHouse.Create(1, Soon, Soon.AddHours(13), null, now));                     // too long
        Should.Throw<DomainException>(() => OpenHouse.Create(1, now.AddDays(-2), now.AddDays(-2).AddHours(2), null, now)); // past
        Should.Throw<DomainException>(() => OpenHouse.Create(1, now.AddDays(400), now.AddDays(400).AddHours(2), null, now)); // too far ahead
        Should.Throw<DomainException>(() => OpenHouse.Create(1, Soon, Soon.AddHours(2), new string('x', OpenHouse.RemarksMaxLength + 1), now));
        Should.Throw<DomainException>(() => OpenHouse.Create(0, Soon, Soon.AddHours(2), null, now));
        OpenHouse.Create(1, now.AddHours(-1), now.AddHours(2), null, now).EndsAt.ShouldBe(now.AddHours(2)); // one that is on right now is fine
    }

    [Fact]
    public async Task TheFeedAnswersTimesInUtcWithTheListingsPublicKeyAndNothingPersonal()
    {
        var listing = Listing.Create("agent-9", ListingRules.Details(), _clock.Now);
        var house = OpenHouse.Create(1, Soon, Soon.AddHours(3), "Gate 2", _clock.Now);
        typeof(OpenHouse).GetProperty(nameof(OpenHouse.Listing))!.SetValue(house, listing);
        var reader = Substitute.For<IReadRepository<OpenHouse>>();
        reader.ListAsync(Arg.Any<ISpecification<OpenHouse>>(), Arg.Any<CancellationToken>()).Returns([house]);
        reader.CountAsync(Arg.Any<ISpecification<OpenHouse>>(), Arg.Any<CancellationToken>()).Returns(1);

        var result = await new GetResoOpenHousesHandler(reader, _clock).Handle(new GetResoOpenHousesQuery(null, null, true), Ct);

        var record = result.Value.Items.ShouldHaveSingleItem();
        record["ListingKey"]!.GetValue<string>().ShouldBe(listing.ListingKey.ToString());
        record["OpenHouseRemarks"]!.GetValue<string>().ShouldBe("Gate 2");
        record["OpenHouseStartTime"]!.GetValue<string>().ShouldEndWith("Z");
        record.Select(p => p.Key).ShouldBe(ResoOpenHouses.Fields.Select(f => f.Name));
        record.ToJsonString().ShouldNotContain("agent-9");
        result.Value.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AnUnknownOrOverKeyIsNotFoundAndTopOverTheLimitIsInvalid()
    {
        var reader = Substitute.For<IReadRepository<OpenHouse>>();

        (await new GetResoOpenHouseHandler(reader, _clock).Handle(new GetResoOpenHouseQuery(Guid.NewGuid()), Ct)).Status.ShouldBe(ResultStatus.NotFound);
        (await new GetResoOpenHousesHandler(reader, _clock).Handle(new GetResoOpenHousesQuery(ResoMembers.MaxTop + 1, null, false), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void TheMetadataDeclaresOpenHouseAsAnEntitySet() =>
        ResoMetadata.Csdl().ShouldContain("EntitySet Name=\"OpenHouse\"");
}
