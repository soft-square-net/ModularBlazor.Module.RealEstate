using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>What one run of one source did.</summary>
public sealed record ImportRunResult(int Created, int Updated, int Unchanged, int Skipped, string? Error, IReadOnlyList<string> SkipReasons);

/// <summary>
/// One run of one source in the current tenant: reads what changed since the stored watermark, and creates or updates the local listing of
/// every record (matched by the source's own key, so a record that comes again never makes a second listing; an unchanged one is not written).
/// A record this module cannot take is skipped with a reason and never stops the run. If the source fails half way, what was done stays done:
/// the watermark moves only as far as the records that were handled, and the error is stored for the report.
/// </summary>
public sealed class ImportRunner(IRepository<Listing> listings, IRepository<ImportedListing> imported, IRepository<ImportState> states, IIntegrationEvents events,
    TimeProvider clock, ILogger<ImportRunner> log)
{
    private const int MaxReasons = 20;

    /// <summary>True when the source has never run in this tenant, or its interval has passed since the last run.</summary>
    public async Task<bool> IsDueAsync(string sourceName, ImportSourceOptions options, CancellationToken ct)
    {
        var state = await states.FirstOrDefaultAsync(new ImportStateBySourceSpec(sourceName), ct);
        return state?.LastRunAt is not { } last || clock.GetUtcNow() - last >= options.Interval;
    }

    public async Task<ImportRunResult> RunAsync(string sourceName, ImportSourceOptions options, IResoSource source, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var state = await states.FirstOrDefaultAsync(new ImportStateBySourceSpec(sourceName), ct);
        var isNew = state is null;
        state ??= ImportState.For(sourceName);

        int created = 0, updated = 0, unchanged = 0, skipped = 0;
        var reasons = new List<string>();
        DateTimeOffset? reached = null;
        string? error = null;

        void Skip(string reason)
        {
            skipped++;
            if (reasons.Count < MaxReasons) reasons.Add(reason);
        }

        try
        {
            await foreach (var item in source.PullAsync(state.Watermark, ct))
            {
                var outcome = ResoImportMapper.Map(item, options.DefaultCurrency);
                if (outcome.Record is null)
                {
                    Skip(outcome.Skipped ?? "not importable");
                }
                else
                {
                    var record = outcome.Record;
                    try
                    {
                        switch (await WriteAsync(sourceName, options, record, now, ct))
                        {
                            case Written.Created: created++; break;
                            case Written.Updated: updated++; break;
                            default: unchanged++; break;
                        }
                    }
                    catch (DomainException e) { Skip($"{record.Key}: {e.Message}"); }
                }
                if (outcome.Modified is { } modified && (reached is null || modified > reached)) reached = modified;
            }
        }
        catch (ImportSourceException e) { error = e.Message; }

        state.Finished(clock.GetUtcNow(), reached, created, updated, skipped, error);
        if (isNew) await states.AddAsync(state, ct); else await states.UpdateAsync(state, ct);
        if (error is not null) log.LogWarning("Real Estate import {Source}: {Error}", sourceName, error);
        log.LogInformation("Real Estate import {Source}: {Created} created, {Updated} updated, {Unchanged} unchanged, {Skipped} skipped", sourceName, created, updated, unchanged, skipped);
        return new ImportRunResult(created, updated, unchanged, skipped, error, reasons);
    }

    private enum Written { Created, Updated, Unchanged }

    private async Task<Written> WriteAsync(string sourceName, ImportSourceOptions options, MappedRecord record, DateTimeOffset now, CancellationToken ct)
    {
        var row = await imported.FirstOrDefaultAsync(new ImportedBySourceKeySpec(sourceName, record.Key), ct);
        if (row is null)
        {
            var listing = Listing.Import(options.ListAgentUserId, record.Details, record.Status, now);
            await listings.AddAsync(listing, ct);
            try
            {
                events.Publish(RealEstateEvents.ListingChanged, new ListingChanged(listing.Id, listing.Version, listing.Title), RealEstateEvents.ListingSubject(listing.Id));
                await imported.AddAsync(ImportedListing.Create(sourceName, record.Key, listing.Id, record.Modified, record.Hash, now), ct);
            }
            catch
            {
                await listings.DeleteAsync(listing, CancellationToken.None); // no orphan that the next run would duplicate
                throw;
            }
            return Written.Created;
        }

        if (row.ContentHash == record.Hash)
        {
            row.Seen(record.Modified, record.Hash, now);
            await imported.UpdateAsync(row, ct);
            return Written.Unchanged;
        }

        var listingOfRow = await listings.FirstOrDefaultAsync(new ListingByIdSpec(row.ListingId), ct)
            ?? throw new DomainException("the local listing of this record is gone");
        listingOfRow.ApplyImport(record.Details, record.Status, now);
        events.Publish(RealEstateEvents.ListingChanged, new ListingChanged(listingOfRow.Id, listingOfRow.Version, listingOfRow.Title), RealEstateEvents.ListingSubject(listingOfRow.Id));
        row.Seen(record.Modified, record.Hash, now);
        await listings.UpdateAsync(listingOfRow, ct); // one save: the listing, the row and the event
        return Written.Updated;
    }
}
