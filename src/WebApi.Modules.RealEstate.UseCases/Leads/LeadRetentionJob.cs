using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// Deletes the enquiries (leads) that passed their retention time, for every active tenant, on its own: a few minutes after the module starts
/// and then every <see cref="RealEstateOptions.LeadPurgeIntervalHours"/> hours (0 switches it off). Each tenant is handled in its own scope with
/// <see cref="PurgeExpiredLeadsCommand"/>, in rounds of up to <see cref="PurgeExpiredLeadsCommand.Max"/> until a round deletes fewer; a tenant that
/// fails is logged and the others go on. Never deletes anything a person has not been told about: the consent text each lead stored names the
/// months. The Leads page's "Delete expired" button runs the same command at any time.
/// </summary>
public sealed class LeadRetentionJob(ITenantDirectory directory, IServiceProvider services, IOptions<RealEstateOptions> options, ILogger<LeadRetentionJob> log) : BackgroundService
{
    /// <summary>The wait before the first run, so the module's start is not slowed.</summary>
    public static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(3);

    /// <summary>The most rounds a tenant gets in one run (1000 leads each), so one tenant cannot hold the job.</summary>
    public const int MaxRounds = 100;

    public static TimeSpan? Interval(RealEstateOptions settings) =>
        settings.LeadPurgeIntervalHours <= 0 ? null : TimeSpan.FromHours(Math.Clamp(settings.LeadPurgeIntervalHours, 1, 168));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRunDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                // Read each time: the host's settings page can change it while the module runs.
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

    /// <summary>One pass over every active tenant; returns how many leads were deleted.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var total = 0;
        foreach (var tenant in directory.All.Where(t => t.IsActive))
        {
            try
            {
                await using var scope = services.CreateTenantScope(tenant);
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                for (var round = 0; round < MaxRounds; round++)
                {
                    var result = await sender.Send(new PurgeExpiredLeadsCommand(), ct);
                    if (!result.IsSuccess) { log.LogWarning("Real Estate: leads of tenant {Tenant} could not be purged: {Status}", tenant.Id, result.Status); break; }
                    total += result.Value.Deleted;
                    if (result.Value.Deleted < PurgeExpiredLeadsCommand.Max) break;
                }
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogError(e, "Real Estate: purging the leads of tenant {Tenant} failed", tenant.Id);
            }
        }
        if (total > 0) log.LogInformation("Real Estate: {Count} leads past their retention time were deleted", total);
        return total;
    }
}
