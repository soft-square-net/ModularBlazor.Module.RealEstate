using Ardalis.Specification;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Locations;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

public class LocationHandlers
{
    private readonly IRepository<Location> _places = Substitute.For<IRepository<Location>>();
    private readonly IReadRepository<Listing> _listings = Substitute.For<IReadRepository<Listing>>();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Location Stored()
    {
        var place = Location.Create(LocationKind.Governorate, null, "cairo", "القاهرة", "Cairo");
        _places.FirstOrDefaultAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns(place);
        return place;
    }

    [Fact]
    public async Task CreateRefusesADuplicateCode()
    {
        _places.AnyAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns(true);

        var result = await new CreateLocationHandler(_places).Handle(new CreateLocationCommand(LocationKind.Governorate, null, "cairo", "القاهرة", "Cairo"), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        await _places.DidNotReceiveWithAnyArgs().AddAsync(default!, Ct);
    }

    [Fact]
    public async Task CreateIsNotFoundForAMissingParent()
    {
        _places.FirstOrDefaultAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns((Location?)null);

        var result = await new CreateLocationHandler(_places).Handle(new CreateLocationCommand(LocationKind.City, 9, "x", "س", "x"), Ct);

        result.Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task RenameChecksTheVersion()
    {
        Stored();

        (await new RenameLocationHandler(_places).Handle(new RenameLocationCommand(1, 5, "س", "x"), Ct)).Status.ShouldBe(ResultStatus.Conflict);
        (await new RenameLocationHandler(_places).Handle(new RenameLocationCommand(1, 0, "الجيزة", "Giza"), Ct)).Value.NameEn.ShouldBe("Giza");
    }

    [Fact]
    public async Task DeleteRefusesAPlaceWithChildrenOrListings()
    {
        Stored();
        _places.AnyAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns(true);
        (await new DeleteLocationHandler(_places, _listings).Handle(new DeleteLocationCommand(1, 0), Ct)).Status.ShouldBe(ResultStatus.Conflict);

        _places.AnyAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns(false);
        _listings.AnyAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(true);
        (await new DeleteLocationHandler(_places, _listings).Handle(new DeleteLocationCommand(1, 0), Ct)).Status.ShouldBe(ResultStatus.Conflict);

        await _places.DidNotReceiveWithAnyArgs().DeleteAsync(default!, Ct);
    }

    [Fact]
    public async Task DeleteRemovesAFreePlace()
    {
        Stored();
        _places.AnyAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns(false);
        _listings.AnyAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(false);

        (await new DeleteLocationHandler(_places, _listings).Handle(new DeleteLocationCommand(1, 0), Ct)).Status.ShouldBe(ResultStatus.NoContent);
        await _places.Received(1).DeleteAsync(Arg.Any<Location>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAddsOnlyTheMissingGovernorates()
    {
        _places.AnyAsync(Arg.Any<ISpecification<Location>>(), Arg.Any<CancellationToken>()).Returns(false, true, false);

        var added = (await new SeedEgyptHandler(_places).Handle(new SeedEgyptCommand(), Ct)).Value;

        added.ShouldBe(26); // the second governorate was reported present, the rest missing
    }
}
