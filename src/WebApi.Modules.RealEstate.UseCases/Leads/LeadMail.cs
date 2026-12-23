using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// Asks the platform's mail module to tell an agent about a lead. The text says only that a lead was handed to them and names the listing (its title and number): never the
/// visitor's name, phone, email or message, which stay in the app. Published with the lead's own save (call it before the save), so nothing is sent for a change that rolled back;
/// the mail module looks the address up, honours the member's choices and skips non-members. A request that cannot be built is dropped: a lead is never lost because of mail.
/// </summary>
public sealed class LeadMail(IReadRepository<Listing> listings, IOptions<RealEstateOptions> options, IIntegrationEvents events)
{
    public const string AssignedKind = "realestate.lead-assigned";
    public const string NewKind = "realestate.lead-new";

    /// <summary>The lead was just assigned (<paramref name="previous"/> had it before). Nothing for "unassigned", for oneself, for an erased lead or when mail is off.</summary>
    public async Task LeadAssignedAsync(Lead lead, string by, CancellationToken ct)
    {
        var settings = options.Value.Notify;
        if (settings.Leads == LeadMailMode.Off) return;
        if (lead.AssignedUserId is not { Length: > 0 } user || user == by || lead.ErasedAt is not null) return;

        var title = (await listings.FirstOrDefaultAsync(new ListingHeadSpec(lead.ListingId), ct))?.Title;
        var named = Named(title, lead.ListingId);
        var url = Button(settings.AppBaseUrl);
        var content = new Dictionary<string, MailContent>
        {
            ["en"] = new("A lead was assigned to you",
                [$"An enquiry about the listing {named} was handed to you.", "Open it in the app to read it and follow it up."],
                url is null ? null : "Open my leads", url),
            ["ar"] = new("أُسند إليك طلب جديد",
                [$"أُسند إليك استفسار عن العقار {named}.", "افتحه في التطبيق لقراءته ومتابعته."],
                url is null ? null : "افتح طلباتي", url),
        };
        Send(new MailRequest([user], AssignedKind, content, by), lead);
    }

    /// <summary>
    /// A new lead came in (call it before the save that stores it, with the lead's id already set). Tells the listing's agent, only when mail for new leads is on
    /// (<see cref="LeadMailMode.AssignedAndNew"/>), the lead was not passed on to an agency, and nobody has it yet (a lead is never "new" once assigned).
    /// </summary>
    public void LeadReceived(Lead lead, Listing listing)
    {
        var settings = options.Value.Notify;
        if (settings.Leads != LeadMailMode.AssignedAndNew) return;
        if (lead.SourceName is not null || lead.AssignedUserId is not null || listing.ListAgentKey is not { Length: > 0 } agent) return;

        var named = Named(listing.Title, listing.Id);
        var url = Button(settings.AppBaseUrl);
        var content = new Dictionary<string, MailContent>
        {
            ["en"] = new("A new enquiry about your listing",
                [$"A visitor sent an enquiry about the listing {named}.", "Open it in the app to read it and answer."],
                url is null ? null : "Open my leads", url),
            ["ar"] = new("استفسار جديد عن عقارك",
                [$"أرسل زائر استفسارًا عن العقار {named}.", "افتحه في التطبيق لقراءته والرد عليه."],
                url is null ? null : "افتح طلباتي", url),
        };
        Send(new MailRequest([agent], NewKind, content), lead);
    }

    private static string Named(string? title, int listingId) => string.IsNullOrWhiteSpace(title) ? $"#{listingId}" : $"{title} (#{listingId})";

    private void Send(MailRequest request, Lead lead)
    {
        try { events.RequestMail(request, RealEstateEvents.LeadSubject(lead.Id)); }
        catch (ArgumentException) { /* our own text is invalid: a bug to fix, never a reason to refuse a lead or an assignment */ }
    }

    private static string? Button(string? baseUrl) =>
        Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/realestate/my-leads"
            : null;
}
