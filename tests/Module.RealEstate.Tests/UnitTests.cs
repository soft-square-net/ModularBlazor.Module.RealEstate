using System.Text.Json;
using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

/// <summary>Filing a listing in an Organization unit: the picker lists the tenant's units, and the save sends the unit with its path.</summary>
public sealed class UnitTests : RealEstateTestContext
{
    private IRenderedComponent<Listings> OpenListingTwo()
    {
        var cut = Render<Listings>();
        cut.WaitForAssertion(() => cut.Find(".mn-pager span").TextContent.ShouldNotBeEmpty());
        cut.InvokeAsync(() => cut.FindComponent<soft.square.net.ModularBlazor.Abstractions.MudTail.MudTailDataTable>().Instance.OnRowClick.InvokeAsync("2"));
        return cut;
    }

    [Fact]
    public void The_picker_lists_the_units_of_the_tenant_and_a_pick_sends_the_unit_and_its_path()
    {
        Api.OrganizationInstalled = true;
        var cut = OpenListingTwo();
        cut.WaitForAssertion(() => cut.FindAll("select[aria-label=Unit] option").Count.ShouldBe(3)); // none, the branch and its team; the unit outside the tenant is left out

        cut.Find("select[aria-label=Unit]").Change("22222222222222222222222222222222");
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Set unit").Click();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/realestate/listings/2/unit")));
        using var body = JsonDocument.Parse(Api.Bodies.Last());
        body.RootElement.GetProperty("version").GetInt32().ShouldBe(2);
        body.RootElement.GetProperty("unitId").GetGuid().ToString().ShouldBe("22222222-2222-2222-2222-222222222222");
        body.RootElement.GetProperty("unitPath").GetString().ShouldBe("/11111111111111111111111111111111/22222222222222222222222222222222");
    }

    [Fact]
    public void Without_Organization_the_unit_section_is_not_shown()
    {
        var cut = OpenListingTwo();
        cut.WaitForAssertion(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Promote"));

        cut.FindAll("select[aria-label=Unit]").ShouldBeEmpty();
    }
}
