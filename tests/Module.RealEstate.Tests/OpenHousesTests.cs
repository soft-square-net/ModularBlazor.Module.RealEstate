using System.Text.Json;
using soft.square.net.Module.RealEstate.Components;

namespace soft.square.net.Module.RealEstate.Tests;

/// <summary>The open houses of a listing against a fake API (bUnit): list, add with the dates typed, remove. Golden/open-houses.{culture}.html hold its markup.</summary>
public sealed class OpenHousesTests : RealEstateTestContext
{
    private IRenderedComponent<OpenHouses> Loaded()
    {
        var cut = Render<OpenHouses>(p => p.Add(c => c.ListingId, 2));
        cut.WaitForAssertion(() => cut.Find(".mn-openhouse-row"));
        return cut;
    }

    [Fact]
    public void It_lists_the_open_houses_of_the_listing_with_the_remarks_marked_dir_auto()
    {
        var cut = Loaded();

        Api.Calls.ShouldBe([("GET", "/api/realestate/listings/2/open-houses")]);
        cut.Find(".mn-openhouse-row span.mn-muted").GetAttribute("dir").ShouldBe("auto");
        cut.Find(".mn-openhouse-row").TextContent.ShouldContain("Bring ID");
    }

    [Fact]
    public void Adding_sends_both_instants_and_the_remarks_then_reads_the_list_again()
    {
        var cut = Loaded();

        cut.Find("#mn-oh-start").Change("2027-01-16T10:00");
        cut.Find("#mn-oh-end").Change("2027-01-16T12:00");
        cut.Find("#mn-oh-remarks").Change("  Bring ID  ");
        cut.Find("form.mn-openhouse-form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/realestate/listings/2/open-houses")));
        using var body = JsonDocument.Parse(Api.Bodies.Last());
        var starts = body.RootElement.GetProperty("startsAt").GetDateTimeOffset();
        var ends = body.RootElement.GetProperty("endsAt").GetDateTimeOffset();
        (ends - starts).ShouldBe(TimeSpan.FromHours(2));
        body.RootElement.GetProperty("remarks").GetString().ShouldBe("Bring ID");
        cut.WaitForAssertion(() => Api.Calls.Count(c => c is ("GET", "/api/realestate/listings/2/open-houses")).ShouldBe(2));
    }

    [Fact]
    public void Adding_without_both_dates_asks_for_them_and_calls_nothing()
    {
        var cut = Loaded();

        cut.Find("#mn-oh-start").Change("2027-01-16T10:00");
        cut.Find("form.mn-openhouse-form").Submit();

        cut.Find("[role=alert]").TextContent.ShouldBe("Give both a start and an end.");
        Api.Calls.ShouldNotContain(c => c.Method == "POST");
    }

    [Fact]
    public void Removing_deletes_that_open_house()
    {
        var cut = Loaded();

        cut.Find(".mn-openhouse-row button").Click();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("DELETE", "/api/realestate/listings/2/open-houses/7")));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_markup_matches_its_golden_file(string culture) => InCulture(culture, () =>
    {
        var cut = Loaded();

        // The open house's times are shown in the machine's time zone, so the golden file holds a placeholder.
        Golden.Match($"open-houses.{culture}", System.Text.RegularExpressions.Regex.Replace(cut.Markup, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2} → \d{2}:\d{2}", "yyyy-MM-dd HH:mm → HH:mm"));
    });
}
