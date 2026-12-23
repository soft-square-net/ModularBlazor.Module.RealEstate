using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>
/// One import source of this tenant and how it is doing. Only what an operator needs: the host name of the source (never the address with its
/// path, a user name, a token or the client secret) and the counts and errors of the last run.
/// </summary>
public sealed record ImportSourceDto(string Name, bool Enabled, string Host, int IntervalHours, string? SettingsProblem,
    DateTimeOffset? LastRunAt, int Created, int Updated, int Skipped, int Expired, IReadOnlyList<string> SkipReasons, string? LastError,
    DateTimeOffset? Watermark, DateTimeOffset? LastFullPassAt, int Failures, DateTimeOffset? BackoffUntil, bool Running, int Listings, int TakenDown);

public sealed record ImportReport(IReadOnlyList<ImportSourceDto> Sources);

/// <summary>The import sources configured for the current tenant, with the state of each (the report page and <c>GET /import/sources</c>).</summary>
public sealed record GetImportReportQuery : IQuery<Result<ImportReport>>;

public sealed class GetImportReportHandler(IOptionsMonitor<ImportOptions> options, ITenantContext tenant, IReadRepository<ImportState> states,
    IReadRepository<ImportedListing> imported, TimeProvider clock) : IQueryHandler<GetImportReportQuery, Result<ImportReport>>
{
    public async ValueTask<Result<ImportReport>> Handle(GetImportReportQuery query, CancellationToken ct)
    {
        var mine = tenant.Tenant?.Id;
        var now = clock.GetUtcNow();
        var report = new List<ImportSourceDto>();
        foreach (var (name, source) in options.CurrentValue.Sources.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (mine is null || !string.Equals(source.Tenant, mine, StringComparison.OrdinalIgnoreCase)) continue; // another tenant's source is none of this one's business
            var state = await states.FirstOrDefaultAsync(new ImportStateBySourceSpec(name), ct);
            var rows = await imported.ListAsync(new ImportedBySourceSpec(name), ct);
            report.Add(new ImportSourceDto(name, source.Enabled, HostOf(source.BaseUrl), source.IntervalHours, source.Problem(),
                state?.LastRunAt, state?.LastCreated ?? 0, state?.LastUpdated ?? 0, state?.LastSkipped ?? 0, state?.LastExpired ?? 0,
                state?.LastSkipReasons?.Split('\n', StringSplitOptions.RemoveEmptyEntries) ?? [], state?.LastError,
                state?.Watermark, state?.LastFullPassAt, state?.Failures ?? 0, state is { } s && s.IsBackingOff(now) ? s.BackoffUntil : null,
                state?.IsLocked(now) ?? false, rows.Count, rows.Count(r => r.TakenDownAt is not null)));
        }
        return new ImportReport(report);
    }

    private static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Authority : "";
}
