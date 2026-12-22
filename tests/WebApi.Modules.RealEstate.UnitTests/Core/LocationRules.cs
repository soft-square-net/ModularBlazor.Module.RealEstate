using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Locations;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;

public class LocationRules
{
    private static Location Governorate() => Location.Create(LocationKind.Governorate, null, "Cairo", "القاهرة", "Cairo");

    [Fact]
    public void ACodeIsLowerCasedAndNamesAreTrimmed()
    {
        var place = Location.Create(LocationKind.Governorate, null, " Cairo ", " القاهرة ", " Cairo ");

        place.Code.ShouldBe("cairo");
        place.NameAr.ShouldBe("القاهرة");
        place.NameEn.ShouldBe("Cairo");
    }

    [Fact]
    public void TheTreeGoesGovernorateCityDistrict()
    {
        var cairo = Governorate();
        var city = Location.Create(LocationKind.City, cairo, "new-cairo", "القاهرة الجديدة", "New Cairo");
        Location.Create(LocationKind.District, city, "fifth-settlement", "التجمع الخامس", "Fifth Settlement").Kind.ShouldBe(LocationKind.District);

        Should.Throw<DomainException>(() => Location.Create(LocationKind.City, null, "x", "س", "x"));
        Should.Throw<DomainException>(() => Location.Create(LocationKind.District, cairo, "x", "س", "x"));
        Should.Throw<DomainException>(() => Location.Create(LocationKind.Governorate, city, "x", "س", "x"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Not A Code")]
    [InlineData("-bad")]
    [InlineData("القاهرة")]
    public void TheCodeIsADashedAsciiKey(string code) =>
        Should.Throw<DomainException>(() => Location.Create(LocationKind.Governorate, null, code, "س", "x"));

    [Fact]
    public void BothNamesAreRequiredAndRenamingBumpsTheVersion()
    {
        Should.Throw<DomainException>(() => Location.Create(LocationKind.Governorate, null, "x", "", "x"));
        Should.Throw<DomainException>(() => Location.Create(LocationKind.Governorate, null, "x", "س", " "));
        var place = Governorate();

        place.Rename("الجيزة", "Giza");

        place.NameEn.ShouldBe("Giza");
        place.Version.ShouldBe(1);
    }

    [Fact]
    public void EgyptHas27UniqueGovernoratesThatAreValidPlaces()
    {
        EgyptGovernorates.All.Count.ShouldBe(27);
        EgyptGovernorates.All.Select(g => g.Code).Distinct().Count().ShouldBe(27);
        foreach (var (code, ar, en) in EgyptGovernorates.All)
            Location.Create(LocationKind.Governorate, null, code, ar, en).Code.ShouldBe(code);
    }
}
