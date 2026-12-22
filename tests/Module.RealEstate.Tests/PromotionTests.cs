using System.Text.Json;
using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

/// <summary>The promotion section of the Listings page for a listing on the market: promote with the version read, paid or not.</summary>
public sealed class PromotionTests : RealEstateTestContext
{
    [Fact]
    public void A_listing_on_the_market_can_be_promoted_as_sponsored_and_the_page_shows_it()
    {
        var cut = Render<Listings>();
        cut.WaitForAssertion(() => cut.Find(".mn-pager span").TextContent.ShouldNotBeEmpty());
        cut.InvokeAsync(() => cut.FindComponent<soft.square.net.ModularBlazor.Abstractions.MudTail.MudTailDataTable>().Instance.OnRowClick.InvokeAsync("2"));
        cut.WaitForAssertion(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Promote"));

        cut.Find(".mn-row-actions input[type=checkbox]").Change(true);
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Promote").Click();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/realestate/listings/2/featured")));
        using var body = JsonDocument.Parse(Api.Bodies.Last());
        body.RootElement.GetProperty("version").GetInt32().ShouldBe(2);
        body.RootElement.GetProperty("sponsored").GetBoolean().ShouldBeTrue();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Sponsored"));
        cut.FindAll("button").Select(b => b.TextContent.Trim()).ShouldContain("End promotion");
    }
}
