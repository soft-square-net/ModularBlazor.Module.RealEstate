using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>What one run of one source did. <see cref="Ran"/> is false when another run held the source's lock.</summary>
public sealed record ImportRunResult(int Created, int Updated, int Unchanged, int Skipped, string? Error, IReadOnlyList<string> SkipReasons, int Expired = 0, bool FullPass = false, bool Ran = true);

/// <summary>
/// One run of one source in the current tenant. It takes the source's lock, reads what changed since the stored watermark, and creates or updates
/// the local listing of every record (matched by the source's own key, so a record that comes again never makes a second listing; an unchanged one
/// is not written). Once a week it also does a full pass: a listing the source no longer serves goes to <c>Expired</c> (never deleted), and one that
/// is served again is brought back. A record this module cannot take is skipped with a reason and never stops the run. If the source fails half way,
/// what was done stays done: the watermark moves only as far as the records that were handled, the error is stored, and the source backs off.
/// </summary>
public sealed class ImportRunner(IRepository<Listing> listings, IRepository<ImportedListing> imported, IRepository<ImportState> states, IIntegrationEvents events,
    TimeProvider clock, ILogger<ImportRunner> log, PictureCopier? copier = null)
{
    private const int MaxReasons = 20;
    private const int MaxReturnsPerPass = 50;

    /// <summary>True when the source has never run in this tenant, or its interval has passed since the last run, and it is neither locked nor backing off after failures.</summary>
    public async Task<bool> IsDueAsync(string sourceName, ImportSourceOptions options, CancellationToken ct)
    {
        var state = await states.FirstOrDefaultAsync(new ImportStateBySourceSpec(sourceName), ct);
        if (state is null) return true;
        var now = clock.GetUtcNow();
        if (state.IsLocked(now) || state.IsBackingOff(now)) return false;
        return state.LastRunAt is not { } last || now - last >= options.Interval;
    }

    public async Task<ImportRunResult> RunAsync(string sourceName, ImportSourceOptions options, IResoSource source, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var state = await states.FirstOrDefaultAsync(new ImportStateBySourceSpec(sourceName), ct);
        var isNew = state is null;
        state ??= ImportState.For(sourceName);
        if (!state.TryLock(now)) return new ImportRunResult(0, 0, 0, 0, null, [], Ran: false);
        try
        {
            if (isNew) await states.AddAsync(state, ct); else await states.UpdateAsync(state, ct);
        }
        // A lost race on the lock row (a concurrency token, and a unique index for the first run). UseCases does not reference EF Core, so the exception is told by name.
        catch (Exception e) when (e.GetType().Name.StartsWith("DbUpdate", StringComparison.Ordinal))
        {
            log.LogInformation("Real Estate import {Source}: another run took the lock first", sourceName);
            return new ImportRunResult(0, 0, 0, 0, null, [], Ran: false);
        }

        int created = 0, updated = 0, unchanged = 0, skipped = 0, expired = 0;
        var reasons = new List<string>();
        DateTimeOffset? reached = null;
        string? error = null;
        var fullPass = false;
        var root = new Uri(options.BaseUrl.TrimEnd('/') + "/");

        void Skip(string reason)
        {
            skipped++;
            if (reasons.Count < MaxReasons) reasons.Add(reason);
        }

        void Count(Written w)
        {
            switch (w)
            {
                case Written.Created: created++; break;
                case Written.Updated: updated++; break;
                default: unchanged++; break;
            }
        }

        try
        {
            await foreach (var item in source.PullAsync(state.Watermark, ct))
            {
                var outcome = ResoImportMapper.Map(item, options.DefaultCurrency, root);
                if (outcome.Record is null) Skip(outcome.Skipped ?? "not importable");
                else
                {
                    try { Count(await WriteAsync(sourceName, options, outcome.Record, clock.GetUtcNow(), ct)); }
                    catch (DomainException e) { Skip($"{outcome.Record.Key}: {e.Message}"); }
                }
                if (outcome.Modified is { } modified && (reached is null || modified > reached)) reached = modified;
            }

            if (state.FullPassDue(clock.GetUtcNow()))
            {
                fullPass = true;
                var served = new HashSet<string>(StringComparer.Ordinal);
                await foreach (var key in source.PullKeysAsync(ct)) served.Add(key);
                var rows = await imported.ListAsync(new ImportedBySourceSpec(sourceName), ct);
                if (served.Count == 0 && rows.Count > 0)
                    throw new ImportSourceException("The source served no listings at all; nothing is taken down.");

                var returned = 0;
                foreach (var row in rows)
                {
                    if (served.Contains(row.SourceKey))
                    {
                        if (row.TakenDownAt is null || returned >= MaxReturnsPerPass) continue;
                        returned++;
                        var record = await source.GetAsync(row.SourceKey, ct);
                        var mapped = record is null ? null : ResoImportMapper.Map(record, options.DefaultCurrency, root).Record;
                        if (mapped is null) { Skip($"{row.SourceKey}: served again but cannot be read"); continue; }
                        try { Count(await WriteAsync(sourceName, options, mapped, clock.GetUtcNow(), ct)); }
                        catch (DomainException e) { Skip($"{row.SourceKey}: {e.Message}"); }
                    }
                    else if (row.TakenDownAt is null && await TakeDownAsync(row, ct)) expired++;
                }
            }
        }
        catch (ImportSourceException e) { error = e.Message; }

        var finished = clock.GetUtcNow();
        state.Finished(finished, reached, created, updated, skipped, error, expired, fullPass && error is null, reasons);
        await states.UpdateAsync(state, ct);
        if (error is not null) log.LogWarning("Real Estate import {Source}: {Error}", sourceName, error);
        log.LogInformation("Real Estate import {Source}: {Created} created, {Updated} updated, {Unchanged} unchanged, {Skipped} skipped, {Expired} taken down", sourceName, created, updated, unchanged, skipped, expired);
        return new ImportRunResult(created, updated, unchanged, skipped, error, reasons, expired, fullPass, true);
    }

    /// <summary>
    /// Takes down up to <paramref name="max"/> listings of a source that is no longer read (an agency switched off): each goes to <c>Expired</c>, never deleted.
    /// True when more are left, so the caller (or the job) comes back for them.
    /// </summary>
    public async Task<bool> TakeDownSourceAsync(string sourceName, int max, CancellationToken ct)
    {
        var rows = await imported.ListAsync(new ImportedLiveBySourceSpec(sourceName, max + 1), ct);
        foreach (var row in rows.Take(max)) await TakeDownAsync(row, ct);
        return rows.Count > max;
    }

    private enum Written { Created, Updated, Unchanged }

    /// <summary>The source stopped serving this listing: it leaves the market (and the row remembers it, so a later return is noticed). False when it was off the market already.</summary>
    private async Task<bool> TakeDownAsync(ImportedListing row, CancellationToken ct)
    {
        var listing = await listings.FirstOrDefaultAsync(new ListingByIdSpec(row.ListingId), ct);
        if (listing is null)
        {
            row.TakenDown(clock.GetUtcNow()); // the local listing is gone: remember it, so a pass does not come back to it for ever
            await imported.UpdateAsync(row, ct);
            return false;
        }
        var from = listing.Status;
        row.TakenDown(clock.GetUtcNow());
        var tookDown = listing.TakeDown(clock.GetUtcNow());
        var copies = copier?.Withdraw(listing) ?? []; // a listing that left the feed keeps no copies
        if (tookDown)
            events.Publish(RealEstateEvents.ListingStatusChanged, new ListingStatusChanged(listing.Id, listing.Version, from.ToString(), listing.Status.ToString()), RealEstateEvents.ListingSubject(listing.Id));
        await listings.UpdateAsync(listing, ct); // one save: the listing, the row and the event
        if (copier is not null && copies.Count > 0) await copier.DeleteUnusedAsync(copies, ct);
        return tookDown;
    }

    private async Task<Written> WriteAsync(string sourceName, ImportSourceOptions options, MappedRecord record, DateTimeOffset now, CancellationToken ct)
    {
        var row = await imported.FirstOrDefaultAsync(new ImportedBySourceKeySpec(sourceName, record.Key), ct);
        if (row is null)
        {
            var listing = Listing.Import(options.ListAgentUserId, record.Details, record.Status, now, record.Media, sourceName);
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

        if (row.ContentHash == record.Hash && row.TakenDownAt is null)
        {
            row.Seen(record.Modified, record.Hash, now);
            await imported.UpdateAsync(row, ct);
            return Written.Unchanged;
        }

        var listingOfRow = await listings.FirstOrDefaultAsync(new ListingByIdSpec(row.ListingId), ct)
            ?? throw new DomainException("the local listing of this record is gone");
        listingOfRow.ApplyImport(record.Details, record.Status, now, record.Media, sourceName);
        events.Publish(RealEstateEvents.ListingChanged, new ListingChanged(listingOfRow.Id, listingOfRow.Version, listingOfRow.Title), RealEstateEvents.ListingSubject(listingOfRow.Id));
        row.Seen(record.Modified, record.Hash, now);
        await listings.UpdateAsync(listingOfRow, ct); // one save: the listing, the row and the event
        if (copier is not null) await copier.DeleteUnusedAsync(listingOfRow.TakeOrphanedCopies(), ct); // copies of pictures the record no longer has
        return Written.Updated;
    }
}
