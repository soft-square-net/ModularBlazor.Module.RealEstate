using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>
/// Reads every enabled import source of <c>RealEstate:Import:Sources</c> when it is due (its <c>IntervalHours</c> passed since its last run in
/// its tenant): a few minutes after the module starts, then looking again every <see cref="Tick"/>. A source with wrong settings, an unknown or
/// inactive tenant, or a failing source is logged and the others go on. Sources are read one after the other, never at the same time.
/// </summary>
public sealed class ImportJob(ITenantDirectory directory, IServiceProvider services, IResoSourceFactory sources, IOptionsMonitor<ImportOptions> options, ILogger<ImportJob> log) : BackgroundService
{
    public static readonly TimeSpan FirstRunDelay = TimeSpan.FromMinutes(4);
    public static readonly TimeSpan Tick = TimeSpan.FromMinutes(10);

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
}
