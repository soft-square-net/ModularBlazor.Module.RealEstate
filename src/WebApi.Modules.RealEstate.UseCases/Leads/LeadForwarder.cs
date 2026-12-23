using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// Passes the enquiries about an agency's listings on to that agency (one tenant at a time): for each lead that is due, finds the agency and the agency's own
/// key of the listing, posts it, and then either erases the visitor's contact details here (the agency has them now) or schedules the next try with a
/// back-off. A lead whose agency, listing or address can no longer be used is marked not delivered, with the reason, and keeps its contact details so staff can answer.
/// </summary>
public sealed class LeadForwarder(IRepository<Lead> leads, IReadRepository<Listing> listings, IReadRepository<ImportedListing> imported, IReadRepository<PortalAgency> agencies,
    ILeadSink sink, IOptionsMonitor<ImportOptions> importOptions, ITenantContext tenant, TimeProvider clock)
{
    public const int Batch = 50;
    /// <summary>How many waiting leads one pass looks at (the due ones among them are sent, at most <see cref="Batch")). More waiting than this is only seen as the first ones are delivered.</summary>
    public const int Window = 500;

    /// <summary>Forwards the leads that are due; returns how many were delivered.</summary>
    public async Task<int> ForwardDueAsync(CancellationToken ct)
    {
        var delivered = 0;
        var due = (await leads.ListAsync(new PendingLeadsSpec(Window), ct)).Where(l => l.NextForwardAt is { } at && at <= clock.GetUtcNow()).Take(Batch).ToList();
        foreach (var lead in due)
        {
            var result = await TryAsync(lead, ct);
            var now = clock.GetUtcNow();
            if (result.Accepted) { lead.ForwardSucceeded(now); delivered++; }
            else lead.ForwardFailed(result.Error ?? "unknown error", result.Permanent, now);
            await leads.UpdateAsync(lead, ct);
        }
        return delivered;
    }

    private async Task<LeadSendResult> TryAsync(Lead lead, CancellationToken ct)
    {
        if (lead.SourceName is not { } source || !source.StartsWith(PortalAgency.SourcePrefix, StringComparison.Ordinal)) return LeadSendResult.Refused("This enquiry is not about an agency's listing.");
        var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyBySlugSpec(source[PortalAgency.SourcePrefix.Length..]), ct);
        if (agency is null || agency.DeletedAt is not null) return LeadSendResult.Refused("The agency is no longer in the registry.");
        if (!agency.Enabled) return LeadSendResult.Refused("The agency is switched off.");
        if (PortalAgencySource.LeadsUrl(agency, importOptions.CurrentValue.AllowedHosts, out var problem) is not { } url) return LeadSendResult.Refused(problem!);

        var listing = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(lead.ListingId), ct);
        var row = listing is null ? null : await imported.FirstOrDefaultAsync(new ImportedByListingSpec(listing.Id), ct);
        if (row is null || !Guid.TryParse(row.SourceKey, out var key)) return LeadSendResult.Refused("The agency's own key of the listing is not known.");

        return await sink.SendAsync(url, agency.RemoteTenant,
            new ForwardedLead(key, lead.Name, lead.Phone, lead.Email, lead.Message, lead.Language, "portal:" + tenant.Tenant.Id, lead.ConsentText), ct);
    }
}

/// <summary>Runs <see cref="LeadForwarder"/> for every active tenant every <see cref="Tick"/>. A tenant that fails is logged and the others go on.</summary>
public sealed class LeadForwardJob(ITenantDirectory directory, IServiceProvider services, ILogger<LeadForwardJob> log) : BackgroundService
{
    public static readonly TimeSpan FirstRunDelay = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRunDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);
                await Task.Delay(Tick, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    /// <summary>One look at every active tenant; returns how many leads were delivered.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var delivered = 0;
        foreach (var tenant in directory.All.Where(t => t.IsActive))
        {
            try
            {
                await using var scope = services.CreateTenantScope(tenant);
                delivered += await scope.ServiceProvider.GetRequiredService<LeadForwarder>().ForwardDueAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogError(e, "Real Estate lead forwarding for tenant {Tenant} failed", tenant.Id);
            }
        }
        return delivered;
    }
}
