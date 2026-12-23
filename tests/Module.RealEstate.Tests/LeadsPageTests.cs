using System.Text.Json;
using Microsoft.AspNetCore.Components;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.RealEstate.Pages;

namespace soft.square.net.Module.RealEstate.Tests;

/// <summary>The Leads inbox against a fake API (bUnit): list, open with the consent text, follow up, erase in two steps, Arabic texts. Golden/leads.{culture}.html hold its markup.</summary>
public sealed class LeadsPageTests : RealEstateTestContext
{
    private IRenderedComponent<Leads> Loaded()
    {
        var cut = Render<Leads>();
        cut.WaitForAssertion(() => cut.Find(".mn-pager span").TextContent.ShouldNotBeEmpty());
        return cut;
    }

    private IRenderedComponent<Leads> Opened()
    {
        var cut = Loaded();
        cut.InvokeAsync(() => cut.FindComponent<MudTailDataTable>().Instance.OnRowClick.InvokeAsync("5"));
        cut.WaitForAssertion(() => cut.Find("#mn-lead-status"));
        return cut;
    }

    [Fact]
    public void It_reads_the_first_page_of_leads()
    {
        var cut = Loaded();

        Api.Calls.ShouldBe([("GET", "/api/realestate/leads?page=1&pageSize=20")]);
        cut.Find(".mn-pager span").TextContent.ShouldBe("Page 1 of 1 (1 leads)");
    }

    [Fact]
    public void A_lead_opens_with_the_consent_the_visitor_accepted_and_what_they_typed_marked_dir_auto()
    {
        var cut = Opened();

        cut.Find(".mn-facts").TextContent.ShouldContain("أوافق على حفظ بياناتي");
        cut.FindAll(".mn-facts dd")[0].GetAttribute("dir").ShouldBe("auto");
        cut.FindAll(".mn-facts dd")[1].QuerySelector("bdi")!.GetAttribute("dir").ShouldBe("ltr"); // a phone number
    }

    [Fact]
    public void A_lead_nobody_has_yet_can_be_taken_and_then_names_its_assignee()
    {
        var cut = Opened();

        cut.Find("#mn-lead-assignee").TextContent.ShouldContain("Nobody yet");
        cut.FindAll("#mn-lead-unassign").ShouldBeEmpty();
        cut.Find("#mn-lead-assign-save").HasAttribute("disabled").ShouldBeTrue(); // nobody picked yet
        cut.Find("#mn-lead-take").Click();

        cut.WaitForAssertion(() => cut.Find("#mn-lead-assignee").TextContent.ShouldContain("Mona Agent"));
        Api.Calls.ShouldContain(("POST", "/api/realestate/leads/5/take?version=0"));
        cut.FindAll("#mn-lead-take").ShouldBeEmpty();
        cut.Find("#mn-lead-unassign").ShouldNotBeNull();
    }

    [Fact]
    public void The_inbox_can_be_narrowed_to_the_leads_assigned_to_me_or_to_nobody()
    {
        var cut = Loaded();

        cut.Find("#mn-lead-filter-assigned").Change("me");
        cut.Find("form.mn-actions").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("GET", "/api/realestate/leads?page=1&pageSize=20&assigned=me")));
        cut.Find("#mn-lead-filter-assigned").Change("none");
        cut.Find("form.mn-actions").Submit();
        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("GET", "/api/realestate/leads?page=1&pageSize=20&assigned=none")));
    }

    [Fact]
    public void A_lead_passed_on_to_an_agency_has_no_assignment_to_make()
    {
        var cut = Opened("6");

        cut.FindAll("#mn-lead-assign").ShouldBeEmpty();
        cut.FindAll("#mn-lead-assignee").ShouldBeEmpty();
    }

    [Fact]
    public void The_assignment_texts_are_arabic_in_arabic() => InCulture("ar", () =>
    {
        var cut = Opened();

        cut.Find("#mn-lead-assignee").TextContent.ShouldContain("لا أحد بعد");
        cut.Find("#mn-lead-take").TextContent.Trim().ShouldBe("أخذه");
        cut.Find("#mn-lead-filter-assigned option[value=none]").TextContent.Trim().ShouldBe("بلا مسؤول");
    });

    private IRenderedComponent<Leads> MyLeads()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/realestate/my-leads");
        var cut = Render<Leads>();
        cut.WaitForAssertion(() => cut.Find(".mn-pager span").TextContent.ShouldNotBeEmpty());
        return cut;
    }

    [Fact]
    public void My_leads_reads_the_callers_own_list_and_offers_no_export_purge_or_filter_by_assignee()
    {
        var cut = MyLeads();

        Api.Calls.ShouldBe([("GET", "/api/realestate/leads/mine?page=1&pageSize=20")]);
        cut.FindAll("#mn-copy-csv").ShouldBeEmpty();
        cut.FindAll("#mn-purge").ShouldBeEmpty();
        cut.FindAll("#mn-lead-filter-assigned").ShouldBeEmpty();
        cut.Markup.ShouldContain("The enquiries that are yours");
    }

    [Fact]
    public void An_own_lead_opens_for_follow_up_without_erasing_assigning_or_taking()
    {
        var cut = MyLeads();
        cut.InvokeAsync(() => cut.FindComponent<MudTailDataTable>().Instance.OnRowClick.InvokeAsync("5"));
        cut.WaitForAssertion(() => cut.Find("#mn-lead-status"));

        cut.FindAll("#mn-erase").ShouldBeEmpty();
        cut.FindAll("#mn-lead-assign").ShouldBeEmpty();
        cut.FindAll("#mn-lead-take").ShouldBeEmpty();
        cut.Find("#mn-lead-note").ShouldNotBeNull();
    }

    private IRenderedComponent<Leads> Opened(string id)
    {
        var cut = Loaded();
        cut.InvokeAsync(() => cut.FindComponent<MudTailDataTable>().Instance.OnRowClick.InvokeAsync(id));
        cut.WaitForAssertion(() => cut.Find("#mn-lead-status"));
        return cut;
    }

    [Fact]
    public void A_lead_passed_on_to_an_agency_says_so_and_shows_that_its_contact_details_were_erased()
    {
        var cut = Opened("6");

        cut.Find("#mn-lead-forward").TextContent.ShouldStartWith("Delivered to the agency on");
        cut.Find("#mn-lead-erased").TextContent.ShouldContain("the agency has them");
        cut.Find(".mn-facts").TextContent.ShouldContain("agency:cairo");
        cut.FindAll("#mn-forward-retry").ShouldBeEmpty();
    }

    [Fact]
    public void A_lead_the_agency_refused_shows_why_and_can_be_tried_again_at_the_version_read()
    {
        var cut = Opened("7");

        cut.Find("#mn-lead-forward").TextContent.ShouldBe("Not delivered: The agency no longer lists this property.");
        cut.Find("#mn-forward-retry").Click();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/realestate/leads/7/forward?version=3")));
        cut.WaitForAssertion(() => cut.Find("#mn-lead-forward").TextContent.ShouldBe("Waiting to be sent to the agency."));
    }

    [Fact]
    public void Following_up_sends_the_version_read_the_status_and_the_note()
    {
        var cut = Opened();

        cut.Find("#mn-lead-status").Change("1");
        cut.Find("#mn-lead-note").Change("called, viewing Friday");
        cut.Find("form.mn-form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/realestate/leads/5")));
        using var body = JsonDocument.Parse(Api.Bodies.Last());
        body.RootElement.GetProperty("version").GetInt32().ShouldBe(0);
        body.RootElement.GetProperty("status").GetInt32().ShouldBe(1);
        body.RootElement.GetProperty("note").GetString().ShouldBe("called, viewing Friday");
    }

    [Fact]
    public void Erasing_needs_a_second_click_and_deletes_at_the_version_read()
    {
        var cut = Opened();

        cut.Find("#mn-erase").Click();
        Api.Calls.ShouldNotContain(c => c.Method == "DELETE");
        cut.Find("#mn-erase-confirm").Click();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(("DELETE", "/api/realestate/leads/5?version=0")));
    }

    [Fact]
    public void In_arabic_every_text_is_arabic() => InCulture("ar", () =>
    {
        var cut = Loaded();

        cut.Find(".mn-pager span").TextContent.ShouldBe("الصفحة 1 من 1 (1 استفسار)");
        cut.Find("#mn-copy-csv").TextContent.ShouldBe("نسخ CSV");
        cut.FindAll("#mn-lead-filter-status option").Select(o => o.TextContent.Trim()).ShouldContain("تم التواصل");
    });

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_page_matches_its_golden_file(string culture) => InCulture(culture, () =>
    {
        var cut = Opened();

        // Times are shown in the machine's time zone (the page uses ToLocalTime), so the golden file holds a placeholder.
        Golden.Match($"leads.{culture}", System.Text.RegularExpressions.Regex.Replace(cut.Markup, @"\d{4}-\d{2}-\d{2} \d{2}:\d{2}", "yyyy-MM-dd HH:mm"));
    });
}
