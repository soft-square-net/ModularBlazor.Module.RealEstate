using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Lifecycle;

/// <summary>
/// Applies time to every active tenant's listings on its own (see <see cref="RunListingLifecycleCommand"/>): shortly after the module
/// starts and then every <see cref="RealEstateOptions.LifecycleIntervalMinutes"/> minutes (0 switches it off; the publish endpoint
/// <c>POST /listings/lifecycle/run</c> still works). A tenant that fails is logged and the others go on.
/// </summary>
public sealed class ListingLifecycleJob(ITenantDirectory directory, IServiceProvider services, IOptions<RealEstateOptions> options, ILogger<ListingLifecycleJob> log) : BackgroundService
{
    public static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(2);
    public const int MaxRounds = 50;

    public static TimeSpan? Interval(RealEstateOptions settings) =>
        settings.LifecycleIntervalMinutes <= 0 ? null : TimeSpan.FromMinutes(Math.Clamp(settings.LifecycleIntervalMinutes, 1, 1440));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRunDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                if (Interval(options.Value) is not { } interval)
                {
                    await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
                    continue;
                }
                await RunOnceAsync(stoppingToken);
                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    /// <summary>One pass over every active tenant; returns what changed in all of them.</summary>
    public async Task<LifecycleResult> RunOnceAsync(CancellationToken ct)
    {
        LifecycleResult total = new(0, 0, 0);
        foreach (var tenant in directory.All.Where(t => t.IsActive))
        {
            try
            {
                await using var scope = services.CreateTenantScope(tenant);
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                for (var round = 0; round < MaxRounds; round++)
                {
                    var result = await sender.Send(new RunListingLifecycleCommand(), ct);
                    if (!result.IsSuccess) { log.LogWarning("Real Estate: listings of tenant {Tenant} could not be updated: {Status}", tenant.Id, result.Status); break; }
                    total = new(total.Released + result.Value.Released, total.Expired + result.Value.Expired, total.Unfeatured + result.Value.Unfeatured);
                    if (result.Value.Total < RunListingLifecycleCommand.Max) break;
                }
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogError(e, "Real Estate: the lifecycle run of tenant {Tenant} failed", tenant.Id);
            }
        }
        if (total.Total > 0)
            log.LogInformation("Real Estate: {Released} holds released, {Expired} listings expired, {Unfeatured} promotions ended", total.Released, total.Expired, total.Unfeatured);
        return total;
    }
}
