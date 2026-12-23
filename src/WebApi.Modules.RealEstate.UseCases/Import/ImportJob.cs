using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>
/// Reads every enabled import source of <c>RealEstate:Import:Sources</c> when it is due (its <c>IntervalHours</c> passed since its last run in
/// its tenant): a few minutes after the module starts, then looking again every <see cref="Tick"/>. A source with wrong settings, an unknown or
/// inactive tenant, or a failing source is logged and the others go on. Sources are read one after the other, never at the same time.
/// The agencies of every tenant's portal registry (<see cref="PortalAgency"/>) are read the same way, and the take-down of an agency that was switched off is finished.
/// </summary>
public sealed class ImportJob(ITenantDirectory directory, IServiceProvider services, IResoSourceFactory sources, IOptionsMonitor<ImportOptions> options, ILogger<ImportJob> log) : BackgroundService
{
    public static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(4);
    public static readonly TimeSpan Tick = TimeSpan.FromMinutes(10);
    public const int TakeDownBatch = 500;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRunDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);
                await RunRegistryOnceAsync(stoppingToken);
                await Task.Delay(Tick, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    /// <summary>One look at every enabled source; returns how many of them ran.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var ran = 0;
        foreach (var (name, source) in options.CurrentValue.Sources.Where(s => s.Value.Enabled))
        {
            try
            {
                if (source.Problem() is { } problem) { log.LogWarning("Real Estate import {Source}: settings not usable: {Problem}", name, problem); continue; }
                var tenant = directory.All.FirstOrDefault(t => string.Equals(t.Id, source.Tenant, StringComparison.OrdinalIgnoreCase));
                if (tenant is null || !tenant.IsActive) { log.LogWarning("Real Estate import {Source}: tenant '{Tenant}' is unknown or not active", name, source.Tenant); continue; }

                await using var scope = services.CreateTenantScope(tenant);
                var runner = scope.ServiceProvider.GetRequiredService<ImportRunner>();
                if (!await runner.IsDueAsync(name, source, ct)) continue;
                using var feed = sources.Create(name, source);
                await runner.RunAsync(name, source, feed, ct);
                ran++;
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogError(e, "Real Estate import {Source} failed", name);
            }
        }
        return ran;
    }

    /// <summary>One look at the portal registry of every active tenant: finishes pending take-downs, then reads each enabled agency that is due. Returns how many agencies ran.</summary>
    public async Task<int> RunRegistryOnceAsync(CancellationToken ct)
    {
        var ran = 0;
        foreach (var tenant in directory.All.Where(t => t.IsActive))
        {
            try
            {
                await using var scope = services.CreateTenantScope(tenant);
                var provider = scope.ServiceProvider;
                var agencies = provider.GetRequiredService<IRepository<PortalAgency>>();
                var runner = provider.GetRequiredService<ImportRunner>();
                var clock = provider.GetRequiredService<TimeProvider>();

                foreach (var agency in await agencies.ListAsync(new TakeDownPendingPortalAgenciesSpec(), ct))
                {
                    if (await runner.TakeDownSourceAsync(agency.SourceName, TakeDownBatch, ct)) continue;
                    agency.TakeDownFinished(clock.GetUtcNow());
                    await agencies.UpdateAsync(agency, ct);
                }

                var copier = provider.GetRequiredService<PictureCopier>();
                foreach (var agency in await agencies.ListAsync(new CopyCleanupPendingPortalAgenciesSpec(), ct))
                {
                    if (await copier.RemoveCopiesAsync(agency.SourceName, TakeDownBatch, ct)) continue;
                    agency.CopyCleanupFinished(clock.GetUtcNow());
                    await agencies.UpdateAsync(agency, ct);
                }

                var enabled = await agencies.ListAsync(new EnabledPortalAgenciesSpec(), ct);
                if (enabled.Count == 0) continue;
                var protector = provider.GetRequiredService<ISecretProtector>();
                foreach (var agency in enabled)
                {
                    try
                    {
                        var source = PortalAgencySource.TryBuild(agency, tenant.Id, protector, options.CurrentValue.AllowedHosts, out var problem);
                        if (source is null) { log.LogWarning("Real Estate portal agency {Agency} ({Tenant}): not read: {Problem}", agency.Slug, tenant.Id, problem); continue; }
                        if (await runner.IsDueAsync(agency.SourceName, source, ct))
                        {
                            using var feed = sources.Create(agency.SourceName, source);
                            await runner.RunAsync(agency.SourceName, source, feed, ct);
                            ran++;
                        }
                        // The pictures of an agency that agreed to copies, a pass at a time (the budget spreads a first big run over several ticks).
                        if (agency.CopyPictures) await copier.CopyAsync(agency.SourceName, ct);
                    }
                    catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
                    {
                        log.LogError(e, "Real Estate portal agency {Agency} ({Tenant}) failed", agency.Slug, tenant.Id);
                    }
                }
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogError(e, "Real Estate portal registry of tenant {Tenant} failed", tenant.Id);
            }
        }
        return ran;
    }
}
