using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>Where an enquiry about a listing goes, and the consent text the visitor must accept for that: the portal's own, or the two-party text for an agency's listing.</summary>
public sealed record LeadRoute(string Consent, string? SourceName)
{
    public bool Forwarded => SourceName is not null;

    /// <summary>
    /// A listing a portal agency publishes (and that is switched on) is forwarded to that agency; any other listing is the tenant's own.
    /// The form, the stored consent and the forwarding all use this one answer, so what the visitor accepted is what is stored.
    /// </summary>
    public static async Task<LeadRoute> ForAsync(Listing listing, string language, int retentionMonths, IReadRepository<PortalAgency> agencies, CancellationToken ct)
    {
        if (listing.SourceName is { } source && source.StartsWith(PortalAgency.SourcePrefix, StringComparison.Ordinal))
        {
            var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyBySlugSpec(source[PortalAgency.SourcePrefix.Length..]), ct);
            if (agency is { Enabled: true, DeletedAt: null })
            {
                var name = language == "ar" ? (agency.NameAr.Length > 0 ? agency.NameAr : agency.NameEn) : (agency.NameEn.Length > 0 ? agency.NameEn : agency.NameAr);
                return new LeadRoute(LeadConsent.ForAgency(language, retentionMonths, name), agency.SourceName);
            }
        }
        return new LeadRoute(LeadConsent.For(language, retentionMonths), null);
    }
}
