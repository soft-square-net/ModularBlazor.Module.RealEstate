using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// Gives the leads that came in before phase A2 the unit path of their listing (new leads copy it when they arrive), so a grant on a unit covers them. Nothing else is
/// changed, and running it again changes nothing. It is portable on purpose (two repositories, no provider SQL).
/// </summary>
public sealed class LeadUnitBackfill(IReadRepository<Listing> listings, IRepository<Lead> leads)
{
    public const int Batch = 200;

    /// <summary>Returns how many leads were given a unit path.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var changed = 0;
        var after = 0;
        while (true)
        {
            var page = await listings.ListAsync(new ListingsWithUnitAfterSpec(after, Batch), ct);
            if (page.Count == 0) break;
            foreach (var listing in page)
                foreach (var lead in await leads.ListAsync(new LeadsOfListingSpec(listing.Id), ct))
                    if (lead.SetUnitPath(listing.UnitPath)) changed++;
            after = page[^1].Id;
        }
        if (changed > 0) await leads.SaveChangesAsync(ct);
        return changed;
    }
}

/// <summary>Runs <see cref="LeadUnitBackfill"/> once for every active tenant a few minutes after the module starts, then ends (it is a one-off for leads that predate phase A2).</summary>
public sealed class LeadUnitBackfillJob(ITenantDirectory directory, IServiceProvider services, ILogger<LeadUnitBackfillJob> log) : BackgroundService
{
    public static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRunDelay, stoppingToken);
            await RunOnceAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var total = 0;
        foreach (var tenant in directory.All.Where(t => t.IsActive))
        {
            try
            {
                await using var scope = services.CreateTenantScope(tenant);
                total += await scope.ServiceProvider.GetRequiredService<LeadUnitBackfill>().RunAsync(ct);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogError(e, "Real Estate: the unit paths of the leads of tenant {Tenant} could not be filled", tenant.Id);
            }
        }
        if (total > 0) log.LogInformation("Real Estate: {Count} leads were given the unit of their listing", total);
        return total;
    }
}
