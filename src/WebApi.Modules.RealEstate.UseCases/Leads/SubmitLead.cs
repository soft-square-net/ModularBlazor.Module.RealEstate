using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// A visitor's enquiry about a listing on the market. <paramref name="Consent"/> must be true (the form's unticked box).
/// <paramref name="Website"/> is a honeypot field no person sees: a bot fills it, and then nothing is stored (the answer is the same).
/// </summary>
public sealed record SubmitLeadCommand(Guid ListingKey, string? Name, string? Phone, string? Email, string? Message, string? Language, bool Consent, string? Website,
    string? ForwardedFrom = null, string? ForwardedConsent = null)
    : ICommand<Result<LeadReceipt>>;

public sealed class SubmitLeadHandler(IRepository<Lead> leads, IReadRepository<Listing> listings, IReadRepository<PortalAgency> agencies, IIntegrationEvents events, IOptions<RealEstateOptions> options, TimeProvider clock, LeadMail mail)
    : ICommandHandler<SubmitLeadCommand, Result<LeadReceipt>>
{
    public async ValueTask<Result<LeadReceipt>> Handle(SubmitLeadCommand command, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(command.Website)) return new LeadReceipt(true); // a bot: look like success, store nothing
        if (!command.Consent) return Result<LeadReceipt>.Invalid(new ValidationError(nameof(command.Consent), "Accept the consent text to send your enquiry."));

        var listing = await listings.FirstOrDefaultAsync(new ListingOnMarketByKeySpec(command.ListingKey), ct);
        if (listing is null) return Result<LeadReceipt>.NotFound("This property is not available.");

        var now = clock.GetUtcNow();
        var settings = options.Value;
        if (await leads.CountAsync(new RecentLeadsSpec(now.AddHours(-1)), ct) >= settings.LeadsPerHour)
            return Result<LeadReceipt>.Unavailable("Too many enquiries just now; please try again in a little while.");

        var months = Math.Clamp(settings.LeadRetentionMonths, 1, 120);
        var language = LeadConsent.LanguageOf(command.Language);
        var route = await LeadRoute.ForAsync(listing, language, months, agencies, ct);
        // An enquiry another site forwarded: say so in the private note (what the visitor accepted there is claimed by the sender, so it is only a note, never this lead's consent).
        string? note = null;
        if (!string.IsNullOrWhiteSpace(command.ForwardedFrom))
        {
            var from = command.ForwardedFrom.Trim();
            var accepted = string.IsNullOrWhiteSpace(command.ForwardedConsent) ? "" : " The sender says the visitor accepted this text there: " + command.ForwardedConsent.Trim();
            note = $"Forwarded from {(from.Length > 64 ? from[..64] : from)}.{accepted}";
            if (note.Length > Lead.NoteMaxLength) note = note[..Lead.NoteMaxLength];
        }
        var lead = Lead.Create(listing.Id, listing.ListAgentKey,
            new LeadInput(command.Name ?? "", command.Phone, command.Email, command.Message, route.Consent, language), now, months, route.SourceName, note, listing.UnitPath);
        await leads.AddAsync(lead, ct); // saved: the id exists now
        events.Publish(RealEstateEvents.LeadReceived, new LeadReceived(lead.Id, listing.Id, listing.ListAgentKey), RealEstateEvents.LeadSubject(lead.Id));
        mail.LeadReceived(lead, listing); // before the save, so it commits with the lead
        await leads.SaveChangesAsync(ct);
        return new LeadReceipt(true);
    }
}

/// <summary>The consent text for a language (what the form shows beside its box).</summary>
public sealed record GetLeadConsentQuery(string? Language, Guid? ListingKey = null) : IQuery<Result<LeadConsentDto>>;

public sealed class GetLeadConsentHandler(IOptions<RealEstateOptions> options, IReadRepository<Listing> listings, IReadRepository<PortalAgency> agencies) : IQueryHandler<GetLeadConsentQuery, Result<LeadConsentDto>>
{
    public async ValueTask<Result<LeadConsentDto>> Handle(GetLeadConsentQuery query, CancellationToken ct)
    {
        var settings = options.Value;
        var language = LeadConsent.LanguageOf(query.Language);
        var privacy = string.IsNullOrWhiteSpace(settings.PrivacyUrl) ? null : settings.PrivacyUrl;
        var months = Math.Clamp(settings.LeadRetentionMonths, 1, 120);
        // For an agency's listing on a portal the visitor accepts the two-party text, so a client that names the listing is told that one.
        var listing = query.ListingKey is { } key ? await listings.FirstOrDefaultAsync(new ListingOnMarketByKeySpec(key), ct) : null;
        var text = listing is null ? LeadConsent.For(language, months) : (await LeadRoute.ForAsync(listing, language, months, agencies, ct)).Consent;
        return new LeadConsentDto(language, text, privacy);
    }
}
