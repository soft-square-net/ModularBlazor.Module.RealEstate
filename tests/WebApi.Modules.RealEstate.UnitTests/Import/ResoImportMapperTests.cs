using System.Net;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Import;

/// <summary>A RESO record from a source becomes a listing's details, and nothing a source sends is trusted.</summary>
public sealed class ResoImportMapperTests
{
    private const string Full = """
        {
          "ListingKey": "3f2504e0-4f89-11d3-9a0c-0305e82c3301",
          "StandardStatus": "Active",
          "X_Purpose": "Rent",
          "ListPrice": 25000.5,
          "X_Currency": "EGP",
          "PropertyType": "Residential",
          "PropertySubType": "Apartment",
          "BedroomsTotal": 3,
          "BathroomsTotalInteger": 2,
          "LivingArea": 1000,
          "LivingAreaUnits": "Square Feet",
          "YearBuilt": 2019,
          "Furnished": true,
          "Country": "eg",
          "StateOrProvince": "Cairo",
          "City": "New Cairo",
          "UnparsedAddress": "5th Settlement",
          "Latitude": 30.01,
          "Longitude": 31.43,
          "PublicRemarks": "Bright flat",
          "ModificationTimestamp": "2026-12-22T09:00:00Z",
          "SomethingWeDoNotHave": "ignored"
        }
        """;

    private static JsonObject Record(string json = Full) => JsonNode.Parse(json)!.AsObject();

    [Fact]
    public void AFullRecordIsReadFieldByField()
    {
        var outcome = ResoImportMapper.Map(Record(), "EGP");

        outcome.Skipped.ShouldBeNull();
        var r = outcome.Record!;
        r.Key.ShouldBe("3f2504e0-4f89-11d3-9a0c-0305e82c3301");
        r.Modified.ShouldBe(new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero));
        r.Status.ShouldBe(ListingStatus.Active);
        r.Details.Purpose.ShouldBe(ListingPurpose.ForRent);
        r.Details.ListPrice.ShouldBe(25000.5m);
        r.Details.LivingArea.ShouldBe(92.9m);          // 1000 square feet, in square metres
        r.Details.Country.ShouldBe("EG");
        r.Details.City.ShouldBe("New Cairo");
        r.Details.Furnished.ShouldBe(true);
        r.Details.Title.ShouldBe("Apartment - New Cairo");
        r.Details.Latitude.ShouldBe(30.01m);
        r.Hash.Length.ShouldBe(64);
    }

    [Fact]
    public void TheSameRecordHasTheSameFingerprintAndAChangeChangesIt()
    {
        var a = ResoImportMapper.Map(Record(), "EGP").Record!;
        var b = ResoImportMapper.Map(Record(), "EGP").Record!;
        var changed = ResoImportMapper.Map(Record(Full.Replace("25000.5", "26000")), "EGP").Record!;
        var movedOn = ResoImportMapper.Map(Record(Full.Replace("2026-12-22T09:00:00Z", "2026-12-23T09:00:00Z")), "EGP").Record!;

        b.Hash.ShouldBe(a.Hash);
        changed.Hash.ShouldNotBe(a.Hash);
        movedOn.Hash.ShouldBe(a.Hash);                 // only the source's timestamp moved: nothing to write
    }

    [Theory]
    [InlineData("\"ListingKey\": \"3f2504e0-4f89-11d3-9a0c-0305e82c3301\",", "")]                 // no key
    [InlineData("\"ModificationTimestamp\": \"2026-12-22T09:00:00Z\",", "")]
    [InlineData("\"PropertyType\": \"Residential\",", "")]
    [InlineData("\"StandardStatus\": \"Active\"", "\"StandardStatus\": \"Draft\"")]            // not a RESO status
    [InlineData("\"StandardStatus\": \"Active\"", "\"StandardStatus\": \"Delete\"")]
    public void ARecordThisModuleCannotTakeIsSkippedWithAReason(string from, string to)
    {
        var outcome = ResoImportMapper.Map(Record(Full.Replace(from, to)), "EGP");

        outcome.Record.ShouldBeNull();
        outcome.Skipped.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void ASkippedRecordWithATimestampStillLetsTheRunMovePast()
    {
        var outcome = ResoImportMapper.Map(Record(Full.Replace("\"Active\"", "\"Draft\"")), "EGP");

        outcome.Record.ShouldBeNull();
        outcome.Modified.ShouldBe(new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("\"LivingAreaUnits\": \"Square Feet\"", "\"LivingAreaUnits\": \"Acres\"")]
    [InlineData("\"LivingAreaUnits\": \"Square Feet\"", "\"LivingAreaUnits\": null")]
    public void AnAreaWithoutAKnownUnitIsLeftOut(string from, string to) =>
        ResoImportMapper.Map(Record(Full.Replace(from, to)), "EGP").Record!.Details.LivingArea.ShouldBeNull();

    [Fact]
    public void ValuesThatDoNotFitAreDroppedOrCutNeverTrusted()
    {
        var json = Full.Replace("\"ListPrice\": 25000.5", "\"ListPrice\": \"lots\"")
            .Replace("\"BedroomsTotal\": 3", "\"BedroomsTotal\": 1.5")
            .Replace("\"YearBuilt\": 2019", "\"YearBuilt\": 12")
            .Replace("\"Latitude\": 30.01", "\"Latitude\": 300")
            .Replace("\"Country\": \"eg\"", "\"Country\": \"Egypt\"")
            .Replace("Bright flat", new string('x', 5000));

        var d = ResoImportMapper.Map(Record(json), "EGP").Record!.Details;

        d.ListPrice.ShouldBeNull();
        d.BedroomsTotal.ShouldBeNull();
        d.YearBuilt.ShouldBeNull();
        d.Latitude.ShouldBeNull();
        d.Longitude.ShouldBeNull();                    // both or neither
        d.Country.ShouldBeNull();
        d.PublicRemarks!.Length.ShouldBe(Listing.RemarksMaxLength);
    }

    [Fact]
    public void ThePurposeAndCurrencyFallBackToWhatTheSourceImplies()
    {
        var json = Full.Replace("\"X_Purpose\": \"Rent\",", "").Replace("\"X_Currency\": \"EGP\",", "").Replace("\"Residential\"", "\"Residential Lease\"");

        var d = ResoImportMapper.Map(Record(json), "sar").Record!.Details;

        d.Purpose.ShouldBe(ListingPurpose.ForRent);
        d.Currency.ShouldBe("SAR");
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.32.0.1", true)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("2606:4700:4700::1111", true)]
    public void OnlyPublicAddressesAreReachable(string address, bool expected) => AddressRules.IsPublic(IPAddress.Parse(address)).ShouldBe(expected);

    [Fact]
    public void ASourceListedWithWrongSettingsSaysWhatIsWrong()
    {
        var ok = new ImportSourceOptions { BaseUrl = "https://mls.example/reso", Tenant = "acme", ListAgentUserId = "svc" };
        ok.Problem().ShouldBeNull();
        new ImportSourceOptions { BaseUrl = "http://mls.example/reso", Tenant = "acme", ListAgentUserId = "svc" }.Problem().ShouldNotBeNull();
        new ImportSourceOptions { BaseUrl = "https://user:pw@mls.example/reso", Tenant = "acme", ListAgentUserId = "svc" }.Problem().ShouldNotBeNull();
        new ImportSourceOptions { BaseUrl = "https://mls.example/reso", Tenant = "", ListAgentUserId = "svc" }.Problem().ShouldNotBeNull();
        new ImportSourceOptions { BaseUrl = "https://mls.example/reso", Tenant = "acme", ListAgentUserId = "svc", TokenUrl = "https://id.example/token" }.Problem().ShouldNotBeNull(); // no client
    }
}

/// <summary>The source's pictures are kept as references, never fetched.</summary>
public sealed class ResoImportMediaTests
{
    private static readonly Uri Root = new("https://mls.example/api/realestate/reso/");

    private static JsonObject Media(string json) => JsonNode.Parse($$"""{"Media": {{json}} }""")!.AsObject();

    [Fact]
    public void PicturesKeepTheirAddressOrderCategoryAndCaption()
    {
        var media = ResoImportMapper.Media(Media("""
            [{"MediaURL":"https://cdn.example/b.jpg","MediaCategory":"Photo","Order":2,"ShortDescription":"Kitchen"},
             {"MediaURL":"https://cdn.example/a.jpg","Order":1},
             {"MediaURL":"https://cdn.example/plan.pdf","MediaCategory":"Floor Plan","Order":3},
             {"MediaURL":"https://tour.example/x","MediaCategory":"Virtual Tour","Order":4}]
            """), Root);

        media.Select(m => (m.Kind, m.Url, m.Caption)).ShouldBe([
            (MediaKind.Photo, "https://cdn.example/a.jpg", null),
            (MediaKind.Photo, "https://cdn.example/b.jpg", "Kitchen"),
            (MediaKind.FloorPlan, "https://cdn.example/plan.pdf", null),
            (MediaKind.Tour360, "https://tour.example/x", null)]);
        media.ShouldAllBe(m => m.AssetId == null);     // nothing of ours: it is the source's file
    }

    [Fact]
    public void APathIsReadAgainstTheSourcesHostAndUnsafeAddressesAreDropped()
    {
        var media = ResoImportMapper.Media(Media("""
            [{"MediaURL":"/files/a.jpg"},
             {"MediaURL":"//evil.example/a.jpg"},
             {"MediaURL":"http://cdn.example/b.jpg"},
             {"MediaURL":"javascript:alert(1)"},
             {"MediaURL":"https://user:pw@cdn.example/c.jpg"},
             {"MediaURL":"https://cdn.example/d.jpg","MediaCategory":"Audio"},
             {"ShortDescription":"no address"}]
            """), Root);

        media.Select(m => m.Url).ShouldBe(["https://mls.example/files/a.jpg"]);
    }

    [Fact]
    public void TooManyPicturesAreCutToTheModulesLimits()
    {
        var photos = string.Join(',', Enumerable.Range(1, 60).Select(i => $$"""{"MediaURL":"https://cdn.example/{{i}}.jpg","Order":{{i}}}"""));
        var plans = string.Join(',', Enumerable.Range(1, 9).Select(i => $$"""{"MediaURL":"https://cdn.example/p{{i}}.pdf","MediaCategory":"Floor Plan","Order":{{100 + i}}}"""));

        var media = ResoImportMapper.Media(Media($"[{photos},{plans}]"), Root);

        media.Count(m => m.Kind == MediaKind.Photo).ShouldBe(Listing.MaxPhotos);
        media.Count(m => m.Kind == MediaKind.FloorPlan).ShouldBe(Listing.MaxOtherMedia);
        media.First().Url.ShouldBe("https://cdn.example/1.jpg");
    }

    [Fact]
    public void NoMediaMeansNoPicturesAndAChangedPictureChangesTheFingerprint()
    {
        ResoImportMapper.Media(JsonNode.Parse("{}")!.AsObject(), Root).ShouldBeEmpty();
        ResoImportMapper.Media(JsonNode.Parse("""{"Media":"nope"}""")!.AsObject(), Root).ShouldBeEmpty();

        var d = new ListingDetails("t", ListingPurpose.ForSale, "Residential");
        var one = ResoImportMapper.Hash(d, ListingStatus.Active, [new MediaInput(MediaKind.Photo, "https://cdn.example/a.jpg")]);
        var other = ResoImportMapper.Hash(d, ListingStatus.Active, [new MediaInput(MediaKind.Photo, "https://cdn.example/b.jpg")]);
        one.ShouldNotBe(other);
    }
}
