using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// A visitor's enquiry about a listing on the market. <paramref name="Consent"/> must be true (the form's unticked box).
/// <paramref name="Website"/> is a honeypot field no person sees: a bot fills it, and then nothing is stored (the answer is the same).
/// </summary>
public sealed record SubmitLeadCommand(Guid ListingKey, string? Name, string? Phone, string? Email, string? Message, string? Language, bool Consent, string? Website)
    : ICommand<Result<LeadReceipt>>;

public sealed class SubmitLeadHandler(IRepository<Lead> leads, IReadRepository<Listing> listings, IIntegrationEvents events, IOptions<RealEstateOptions> options, TimeProvider clock)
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
        var lead = Lead.Create(listing.Id, listing.ListAgentKey,
            new LeadInput(command.Name ?? "", command.Phone, command.Email, command.Message, LeadConsent.For(language, months), language), now, months);
        await leads.AddAsync(lead, ct); // saved: the id exists now
        events.Publish(RealEstateEvents.LeadReceived, new LeadReceived(lead.Id, listing.Id, listing.ListAgentKey), RealEstateEvents.LeadSubject(lead.Id));
        await leads.SaveChangesAsync(ct);
        return new LeadReceipt(true);
    }
}

/// <summary>The consent text for a language (what the form shows beside its box).</summary>
public sealed record GetLeadConsentQuery(string? Language) : IQuery<Result<LeadConsentDto>>;

public sealed class GetLeadConsentHandler(IOptions<RealEstateOptions> options) : IQueryHandler<GetLeadConsentQuery, Result<LeadConsentDto>>
{
    public ValueTask<Result<LeadConsentDto>> Handle(GetLeadConsentQuery query, CancellationToken ct)
    {
        var settings = options.Value;
        var language = LeadConsent.LanguageOf(query.Language);
        var privacy = string.IsNullOrWhiteSpace(settings.PrivacyUrl) ? null : settings.PrivacyUrl;
        return ValueTask.FromResult<Result<LeadConsentDto>>(new LeadConsentDto(language, LeadConsent.For(language, Math.Clamp(settings.LeadRetentionMonths, 1, 120)), privacy));
    }
}
