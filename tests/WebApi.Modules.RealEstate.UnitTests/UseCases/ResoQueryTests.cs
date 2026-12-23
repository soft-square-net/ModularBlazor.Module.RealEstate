using System.Xml.Linq;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>The RESO Web API's query reader: what $filter, $orderby, $select, $top and $expand accept, and what they refuse.</summary>
public sealed class ResoQueryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private static Listing Make(string title, decimal price, string city, int beds, ListingPurpose purpose = ListingPurpose.ForSale, string? remarks = null, bool furnished = false)
    {
        var l = Listing.Create("agent-1", new ListingDetails(title, purpose, "Residential", "Apartment", price, "EGP", BedroomsTotal: beds, LivingArea: 120m,
            Country: "EG", City: city, PublicRemarks: remarks, Latitude: 30.01m, Longitude: 31.43m, Furnished: furnished), Now);
        return l;
    }

    private static readonly Listing[] Listings =
    [
        Make("A", 1_000_000m, "القاهرة", 2),
        Make("B", 3_000_000m, "Cairo", 4, remarks: "Garden view", furnished: true),
        Make("C", 500_000m, "Giza", 1, ListingPurpose.ForRent, "Near the metro")
    ];

    private static string[] Match(string filter)
    {
        var query = ResoQueryReader.Read(new ResoOptions(Filter: filter));
        var test = query.Filter!.Compile();
        return [.. Listings.Where(test).Select(l => l.Title)];
    }

    [Theory]
    [InlineData("ListPrice gt 900000 and City eq 'Cairo'", "B")]
    [InlineData("ListPrice le 1000000", "A,C")]
    [InlineData("BedroomsTotal ge 2 and not (City eq 'Cairo')", "A")]
    [InlineData("City eq 'Cairo' or City eq 'Giza'", "B,C")]
    [InlineData("contains(PublicRemarks,'view')", "B")]
    [InlineData("startswith(City,'Gi') or endswith(City,'iro')", "B,C")]
    [InlineData("PublicRemarks eq null", "A")]
    [InlineData("PublicRemarks ne null and X_Purpose eq 'Rent'", "C")]
    [InlineData("Furnished", "B")]
    [InlineData("Furnished eq true", "B")]
    [InlineData("LivingArea eq 120", "A,B,C")]
    [InlineData("Latitude gt 30", "A,B,C")]
    public void AFilterIsReadAndMeansWhatODataSays(string filter, string expected) => string.Join(",", Match(filter)).ShouldBe(expected);

    [Fact]
    public void ATextWithAQuoteInsideIsOneValueNeverMoreFilter()
    {
        // 'x'' or 1 eq 1' is the text  x' or 1 eq 1  : it matches no city.
        Match("City eq 'x'' or 1 eq 1'").ShouldBeEmpty();
        Match("City eq 'Cairo'' '").ShouldBeEmpty();
    }

    [Fact]
    public void TheStatusAndTheKeyAreCheckedAgainstTheirValues()
    {
        ResoQueryReader.Read(new ResoOptions(Filter: "StandardStatus eq 'Active'")).Filter.ShouldNotBeNull();
        ResoQueryReader.Read(new ResoOptions(Filter: "StandardStatus eq 'Coming Soon'")).Filter.ShouldNotBeNull();
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Filter: "StandardStatus eq 'Draft'")));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Filter: "ListingKey eq 'not-a-guid'")));
        ResoQueryReader.Read(new ResoOptions(Filter: $"ListingKey eq '{Guid.NewGuid()}'")).Filter.ShouldNotBeNull();
    }

    [Fact]
    public void ADateIsReadAsAMomentInUtc()
    {
        var filter = ResoQueryReader.Read(new ResoOptions(Filter: "ModificationTimestamp gt 2026-12-22T08:00:00Z")).Filter!.Compile();
        filter(Listings[0]).ShouldBeTrue();
        ResoQueryReader.Read(new ResoOptions(Filter: "ModificationTimestamp ge 2026-12-23T00:00:00Z")).Filter!.Compile()(Listings[0]).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Owner eq 'x'")]                      // not a RESO field of this module
    [InlineData("ListPrice eq 'ten'")]
    [InlineData("City gt 'A'")]                       // text is compared with eq and ne only
    [InlineData("City eq")]
    [InlineData("City eq 'a")]
    [InlineData("(City eq 'a'")]
    [InlineData("City eq 'a' and")]
    [InlineData("City eq 'a' City eq 'b'")]
    [InlineData("ListPrice eq 1 ; drop table")]
    [InlineData("contains(ListPrice,'1')")]
    [InlineData("City eq null null")]
    [InlineData("LivingAreaUnits eq 'x'")]            // worked out, not stored
    [InlineData("ListPrice gt null")]
    [InlineData("ListAgentKey eq null")]
    [InlineData("ListAgentKey gt '3f2504e0-4f89-11d3-9a0c-0305e82c3301'")]
    [InlineData("ListAgentKey eq 'agent-1'")]               // the user id is not a key of the feed
    [InlineData("contains(ListOfficeKey,'a')")]
    [InlineData("ListAgentKey eq '3f2504e0-4f89-11d3-9a0c-0305e82c3301' and ListOfficeKey eq '3f2504e0-4f89-11d3-9a0c-0305e82c3301' and ListAgentKey eq '3f2504e0-4f89-11d3-9a0c-0305e82c3301' and ListAgentKey eq '3f2504e0-4f89-11d3-9a0c-0305e82c3301' and ListAgentKey eq '3f2504e0-4f89-11d3-9a0c-0305e82c3301' and ListAgentKey eq '3f2504e0-4f89-11d3-9a0c-0305e82c3301'")]
    [InlineData("Furnished eq 'yes'")]
    [InlineData("BedroomsTotal eq 99999999999999999999")]
    public void AFilterTheApiCannotReadIsRefusedNotIgnored(string filter) =>
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Filter: filter)));

    [Fact]
    public void AnAgentOrAgencyFilterReadsTheUserIdsTheHandlerFilledIn()
    {
        var key = Guid.NewGuid();
        var q = ResoQueryReader.Read(new ResoOptions(Filter: $"ListAgentKey eq '{key}' or ListOfficeKey ne '{key:N}'"));
        q.AgentRefs!.Select(r => (r.Office, r.Key)).ShouldBe([(false, key), (true, key)]);
        var filter = q.Filter!.Compile();
        q.AgentRefs![0].UserIds = ["agent-1"];       // the first listing's agent is that profile
        q.AgentRefs![1].UserIds = ["agent-9"];       // and nobody of the first listing is in the agency
        filter(Listings[0]).ShouldBeTrue();
        q.AgentRefs![0].UserIds = [];                 // a key nobody listed matches nothing
        filter(Listings[0]).ShouldBeTrue();           // ne agency is still true for them
        q.AgentRefs![1].UserIds = ["agent-1"];
        filter(Listings[0]).ShouldBeFalse();
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(OrderBy: "ListAgentKey")));
    }

    [Fact]
    public void AFilterThatIsTooLongOrTooNestedIsRefused()
    {
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Filter: new string('a', 2001))));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Filter: string.Concat(Enumerable.Repeat("not ", 30)) + "Furnished")));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Filter: string.Join(" and ", Enumerable.Repeat("ListPrice gt 1", 120)))));
    }

    [Fact]
    public void OrderBySelectTopSkipAndExpandAreReadAndCheckedTogether()
    {
        var q = ResoQueryReader.Read(new ResoOptions(OrderBy: "ListPrice desc, City", Select: "City,ListPrice", Expand: "Media", Top: 5, Skip: 10, Count: true));

        q.OrderBy.Select(o => (o.Field.Name, o.Descending)).ShouldBe([("ListPrice", true), ("City", false)]);
        q.Select!.Select(f => f.Name).ShouldBe(["ListingKey", "City", "ListPrice"]); // the key is always there
        q.ExpandMedia.ShouldBeTrue();
        (q.Top, q.Skip, q.Count).ShouldBe((5, 10, true));
        ResoQueryReader.Read(new ResoOptions()).Top.ShouldBe(100);
        ResoQueryReader.Read(new ResoOptions(Select: "*")).Select.ShouldBeNull();
    }

    [Theory]
    [InlineData("Owner")]
    public void ASelectOfAnUnknownFieldIsRefused(string select) =>
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Select: select)));

    [Fact]
    public void OtherOptionsAreRefused()
    {
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(OrderBy: "Nope")));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(OrderBy: "City sideways")));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(OrderBy: "LivingAreaUnits")));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Expand: "Owner")));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Top: 201)));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Top: -1)));
        Should.Throw<ResoQueryException>(() => ResoQueryReader.Read(new ResoOptions(Skip: 100_001)));
    }

    [Fact]
    public void AListingIsWrittenWithRESONamesAndNothingOfTheOwnerOrTheAgent()
    {
        var l = Make("A", 1_000_000m, "Cairo", 2, remarks: "x");
        l.ChangeStatus(ListingStatus.Active, null, Now);

        var record = ResoWriter.Property(l, ResoQueryReader.Read(new ResoOptions()));

        record["StandardStatus"]!.ToString().ShouldBe("Active");
        record["ListPrice"]!.GetValue<decimal>().ShouldBe(1_000_000m);
        record["X_Purpose"]!.ToString().ShouldBe("Sale");
        record["LivingAreaUnits"]!.ToString().ShouldBe("Square Meters");
        record["ModificationTimestamp"]!.ToString().ShouldEndWith("Z");
        record.Select(p => p.Key).ShouldBe(ResoModel.Property.Select(f => f.Name));
        record["ListAgentKey"].ShouldBeNull();
        record["ListOfficeKey"].ShouldBeNull();
        record.ToJsonString().ShouldNotContain(l.ListAgentKey);
        record.ContainsKey("Media").ShouldBeFalse();
    }

    [Fact]
    public void TheMetadataDeclaresPropertyWithItsKeyAndMedia()
    {
        var doc = XDocument.Parse(ResoMetadata.Csdl());
        XNamespace edm = "http://docs.oasis-open.org/odata/ns/edm";

        var property = doc.Descendants(edm + "EntityType").Single(e => (string?)e.Attribute("Name") == "Property");
        property.Element(edm + "Key")!.Element(edm + "PropertyRef")!.Attribute("Name")!.Value.ShouldBe("ListingKey");
        property.Elements(edm + "Property").Select(p => (string)p.Attribute("Name")!).ShouldBe(ResoModel.Property.Select(f => f.Name));
        property.Element(edm + "NavigationProperty")!.Attribute("Type")!.Value.ShouldBe("Collection(ModularBlazor.RealEstate.Media)");
        doc.Descendants(edm + "EntitySet").Select(e => (string)e.Attribute("Name")!).ShouldBe(["Property", "Lookup", "Member", "Office", "OpenHouse"]);
        doc.Descendants(edm + "EntityType").Select(e => (string)e.Attribute("Name")!).ShouldBe(["Property", "Media", "Lookup", "Member", "Office", "OpenHouse"]);
    }

    [Fact]
    public void LookupsListTheFixedEnumerationsWithoutDraftStates()
    {
        var (page, error) = ResoLookups.Query(null, null, null, count: true);

        error.ShouldBeNull();
        page!.Count.ShouldBe(ResoLookups.All.Count);
        var keys = page.Items.Select(i => (string)i["LookupKey"]!).ToList();
        keys.ShouldContain("StandardStatus:Coming Soon");
        keys.ShouldContain("StandardStatus:Active Under Contract");
        keys.ShouldContain("X_Purpose:Rent");
        keys.ShouldContain("MediaCategory:Floor Plan");
        keys.ShouldNotContain(k => k.Contains("Draft") || k.Contains("In Review") || k.Contains("InReview"));
        keys.Distinct().Count().ShouldBe(keys.Count);
    }

    [Fact]
    public void LookupsFilterByNameAndRefuseAnythingElse()
    {
        var (page, _) = ResoLookups.Query("LookupName eq 'X_Purpose'", null, null, false);
        page!.Items.Count.ShouldBe(2);
        page.Count.ShouldBeNull();

        ResoLookups.Query("LookupValue eq 'Sale'", null, null, false).Error.ShouldNotBeNull();
        ResoLookups.Query("LookupName eq 'x' or true", null, null, false).Error.ShouldNotBeNull();
        ResoLookups.Query(null, 501, null, false).Error.ShouldNotBeNull();
        ResoLookups.Query(null, null, -1, false).Error.ShouldNotBeNull();
        ResoLookups.Query(null, 0, null, true).Page!.Items.ShouldBeEmpty();
    }
}
