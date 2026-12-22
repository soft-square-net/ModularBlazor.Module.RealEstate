using System.Text.Json;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Share.All;
using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

/// <summary>The photos and files of a listing on the Listings page: shown in order, changed in the form, saved with the version read.</summary>
public sealed class MediaTests : RealEstateTestContext
{
    private IRenderedComponent<Listings> OpenListing()
    {
        var cut = Render<Listings>();
        cut.WaitForAssertion(() => cut.Find(".mn-pager span").TextContent.ShouldNotBeEmpty());
        cut.InvokeAsync(() => cut.FindComponent<MudTailDataTable>().Instance.OnRowClick.InvokeAsync("2"));
        cut.WaitForAssertion(() => cut.Find("#mn-add-media"));
        return cut;
    }

    [Fact]
    public void The_listings_media_is_shown_in_order_with_a_map_link()
    {
        var cut = OpenListing();

        cut.FindAll(".mn-media-row .mn-media-url").Select(u => u.TextContent).ShouldBe(["https://cdn.example/1.jpg", "https://cdn.example/plan.png"]);
        cut.FindAll(".mn-media-row select").Select(s => s.GetAttribute("value") ?? "").Count().ShouldBe(2);
        cut.Find("#mn-map").GetAttribute("href").ShouldBe("https://www.openstreetmap.org/?mlat=30.0131&mlon=31.4381#map=17/30.0131/31.4381");
        cut.Find("#mn-lat").GetAttribute("value").ShouldBe("30.0131");
    }

    [Fact]
    public void Picked_public_files_are_added_and_saved_with_the_version_read()
    {
        Dialogs.FindProvider(PickerCapabilities.Asset).Returns("storage/pick-asset"); // a default interface method: the substitute needs it said
        Dialogs.ShowAsync("storage/pick-asset", Arg.Any<object?>(), Arg.Any<DialogOptions?>(), Arg.Any<CancellationToken>()).Returns(DialogResult.Ok(new PickerResult(
            ["f2", "f3", "f4"],
            [new PickedItem("f2", "kitchen.jpg", Url: "https://cdn.example/kitchen.jpg"), new PickedItem("f3", "brochure.pdf", Url: "https://cdn.example/brochure.pdf"),
             new PickedItem("f4", "private.jpg")])));
        var cut = OpenListing();

        cut.Find("#mn-add-media").Click();
        cut.WaitForAssertion(() => cut.FindAll(".mn-media-row").Count.ShouldBe(4));
        cut.Find("#mn-save-media").Click();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/realestate/listings/2/media")));
        using var body = JsonDocument.Parse(Api.Bodies.Last());
        body.RootElement.GetProperty("version").GetInt32().ShouldBe(2);
        var items = body.RootElement.GetProperty("items").EnumerateArray().ToList();
        items.Select(i => i.GetProperty("url").GetString()).ShouldBe(["https://cdn.example/1.jpg", "https://cdn.example/plan.png", "https://cdn.example/kitchen.jpg", "https://cdn.example/brochure.pdf"]);
        items.Select(i => i.GetProperty("kind").GetInt32()).ShouldBe([0, 1, 0, 2]); // a .pdf is a brochure
        items[2].GetProperty("assetId").GetString().ShouldBe("f2");
    }

    [Fact]
    public void Media_can_be_reordered_and_removed()
    {
        var cut = OpenListing();

        cut.FindAll(".mn-media-row button")[1].Click(); // the first row: move down
        cut.FindAll(".mn-media-url").Select(u => u.TextContent).ShouldBe(["https://cdn.example/plan.png", "https://cdn.example/1.jpg"]);
        cut.FindAll(".mn-media-row button")[2].Click(); // the first row: remove
        cut.FindAll(".mn-media-url").Select(u => u.TextContent).ShouldBe(["https://cdn.example/1.jpg"]);
    }

    [Fact]
    public void The_media_texts_are_arabic_for_an_arabic_user() => InCulture("ar", () =>
    {
        var cut = OpenListing();

        cut.Find("#mn-add-media").TextContent.ShouldBe("إضافة ملفات");
        cut.Find("#mn-save-media").TextContent.ShouldBe("حفظ الصور والملفات");
        cut.Find("label[for=mn-lat]").TextContent.ShouldBe("خط العرض");
    });
}
