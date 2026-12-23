using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Files;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

/// <summary>What one pass of copying did. <see cref="Available"/> is false when the host cannot store files (no Storage), so nothing was tried.</summary>
public sealed record PictureCopyResult(int Copied, int Failed, int Skipped, bool Available = true, bool MoreToDo = false);

/// <summary>
/// Keeps the portal's own copies of an agency's photos (phase P5), for agencies that agreed to it. A pass takes the live listings of a source that still have a
/// hotlinked photo, downloads each (public addresses only, size and time limits, a budget per pass), checks that it is a picture, and hands it to the host's
/// <see cref="IFileIngest"/> (Storage). A listing whose photo was copied before, or whose bytes are the same as another's, reuses that file (SHA-256).
/// <para>
/// A picture that cannot be copied stays a hotlink (never an error for the record): a failure counts a try, and after
/// <see cref="ListingMedia.MaxCopyTries"/> it is left alone; one that is too big or not a picture is given up at once. Without a file store on the host
/// (<c>IFileIngest</c> missing, or no Storage module loaded) nothing is tried and nothing is lost.
/// </para>
/// </summary>
public sealed class PictureCopier(IRepository<Listing> listings, IRepository<ImportState> states, IPictureFetcher fetcher, IIntegrationEvents events,
    IOptionsMonitor<ImportOptions> options, TimeProvider clock, ILogger<PictureCopier> log, IFileIngest? ingest = null)
{
    public const string Owner = "realestate";

    public bool Available => ingest is not null;

    /// <summary>One copy pass for one source. The result is also stored on the source's import state, for the report.</summary>
    public async Task<PictureCopyResult> CopyAsync(string sourceName, CancellationToken ct)
    {
        if (ingest is null) return new(0, 0, 0, Available: false);
        var limits = options.CurrentValue.Pictures;
        var budget = limits.PassBudgetBytes;
        var timeout = TimeSpan.FromSeconds(Math.Clamp(limits.FetchTimeoutSeconds, 3, 120));
        var folder = "agencies/" + (sourceName.StartsWith(PortalAgency.SourcePrefix, StringComparison.Ordinal) ? sourceName[PortalAgency.SourcePrefix.Length..] : sourceName);
        int copied = 0, failed = 0, skipped = 0;
        var seen = new Dictionary<string, (string Url, string AssetId)>(StringComparer.Ordinal); // hash -> a file stored in this pass, before it is saved
        var batch = await listings.ListAsync(new ListingsWithPicturesToCopySpec(sourceName, Math.Max(1, limits.ListingsPerPass) + 1), ct);
        var more = batch.Count > limits.ListingsPerPass;
        var stop = false;

        foreach (var listing in batch.Take(Math.Max(1, limits.ListingsPerPass)))
        {
            var copiedHere = 0;
            foreach (var picture in listing.PicturesToCopy.ToList())
            {
                if (budget <= 0) { skipped++; more = true; stop = true; break; }
                if (!Uri.TryCreate(picture.Url, UriKind.Absolute, out var address)) { listing.PictureCopyFailed(picture, final: true); skipped++; continue; }

                var fetch = await fetcher.FetchAsync(address, Math.Min(limits.MaxFileBytes, budget), timeout, ct);
                if (!fetch.Ok)
                {
                    listing.PictureCopyFailed(picture, fetch.Final);
                    if (fetch.Final) skipped++; else failed++;
                    continue;
                }
                budget -= fetch.Bytes!.Length;
                var type = Sniff(fetch.Bytes);
                if (type is null) { listing.PictureCopyFailed(picture, final: true); skipped++; continue; }

                var hash = Convert.ToHexStringLower(SHA256.HashData(fetch.Bytes));
                (string Url, string AssetId)? file = seen.TryGetValue(hash, out var inPass) ? inPass : await ExistingCopyAsync(hash, ct);
                if (file is null)
                {
                    using var content = new MemoryStream(fetch.Bytes, writable: false);
                    var result = await ingest.StoreAsync(new FileIngestRequest(Owner, hash[..24] + Extension(type), type, content) { Folder = folder }, ct);
                    switch (result.Outcome)
                    {
                        case FileIngestOutcome.Done when result.File is { } stored:
                            file = (stored.Url, stored.AssetId);
                            break;
                        case FileIngestOutcome.NoStorage:
                            return await FinishAsync(sourceName, new(copied, failed, skipped, Available: false), ct); // no file store here after all: nothing was lost
                        case FileIngestOutcome.Rejected:
                            listing.PictureCopyFailed(picture, final: true);
                            skipped++;
                            continue;
                        default:
                            listing.PictureCopyFailed(picture);
                            failed++;
                            continue;
                    }
                }
                seen[hash] = file.Value;
                listing.PictureCopied(picture, file.Value.Url, file.Value.AssetId, hash, clock.GetUtcNow());
                copied++;
                copiedHere++;
            }

            // Published before the save, like the importer does: the event is saved with the listing, in one go.
            if (copiedHere > 0)
                events.Publish(RealEstateEvents.ListingChanged, new ListingChanged(listing.Id, listing.Version, listing.Title), RealEstateEvents.ListingSubject(listing.Id));
            await listings.UpdateAsync(listing, ct);
            if (stop) break;
        }

        return await FinishAsync(sourceName, new(copied, failed, skipped, MoreToDo: more), ct);
    }

    /// <summary>
    /// Withdraws up to <paramref name="max"/> listings' copies of a source (their photos go back to the agency's address) and deletes the files nothing
    /// else uses. True when more listings are left.
    /// </summary>
    public async Task<bool> RemoveCopiesAsync(string sourceName, int max, CancellationToken ct)
    {
        var rows = await listings.ListAsync(new ListingsWithCopiesSpec(sourceName, max + 1), ct);
        var assets = new List<string>();
        foreach (var listing in rows.Take(max))
        {
            assets.AddRange(listing.WithdrawCopies(clock.GetUtcNow()));
            events.Publish(RealEstateEvents.ListingChanged, new ListingChanged(listing.Id, listing.Version, listing.Title), RealEstateEvents.ListingSubject(listing.Id));
            await listings.UpdateAsync(listing, ct);
        }
        await DeleteUnusedAsync(assets, ct);
        return rows.Count > max;
    }

    /// <summary>A listing leaves the feed: its copies are withdrawn (the caller saves the listing), and the files nothing else uses are deleted by <see cref="DeleteUnusedAsync"/> afterwards.</summary>
    public IReadOnlyList<string> Withdraw(Listing listing) => listing.WithdrawCopies(clock.GetUtcNow());

    /// <summary>Deletes the Storage files that no listing uses any more. A failure is logged and left for the next sweep; it never fails the record.</summary>
    public async Task DeleteUnusedAsync(IEnumerable<string> assetIds, CancellationToken ct)
    {
        if (ingest is null) return;
        foreach (var asset in assetIds.Distinct(StringComparer.Ordinal))
        {
            try
            {
                if (await listings.AnyAsync(new ListingUsingAssetSpec(asset), ct)) continue;
                var outcome = await ingest.DeleteAsync(asset, ct);
                if (outcome is FileIngestOutcome.Failed) log.LogWarning("Real Estate: the copy {Asset} could not be deleted; it stays in Storage", asset);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogWarning(e, "Real Estate: the copy {Asset} could not be deleted", asset);
            }
        }
    }

    private async Task<(string Url, string AssetId)?> ExistingCopyAsync(string hash, CancellationToken ct)
    {
        var same = await listings.FirstOrDefaultAsync(new ListingWithCopyHashSpec(hash), ct);
        var picture = same?.Media.FirstOrDefault(m => m.ContentHash == hash && m.AssetId is not null);
        return picture is null ? null : (picture.Url, picture.AssetId!);
    }

    private async Task<PictureCopyResult> FinishAsync(string sourceName, PictureCopyResult result, CancellationToken ct)
    {
        try
        {
            if (await states.FirstOrDefaultAsync(new ImportStateBySourceSpec(sourceName), ct) is { } state)
            {
                state.PicturesDone(clock.GetUtcNow(), result.Copied, result.Failed, result.Skipped);
                await states.UpdateAsync(state, ct);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Real Estate: the picture counts of {Source} could not be saved", sourceName);
        }
        if (result.Copied + result.Failed + result.Skipped > 0)
            log.LogInformation("Real Estate pictures {Source}: {Copied} copied, {Failed} failed, {Skipped} skipped", sourceName, result.Copied, result.Failed, result.Skipped);
        return result;
    }

    private static string Extension(string type) => type switch { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", _ => ".avif" };

    /// <summary>The picture type the first bytes say (JPEG, PNG, WebP or AVIF), never what a server claimed; null for anything else.</summary>
    public static string? Sniff(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length >= 8 && b[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "image/png";
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b.Slice(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        if (b.Length >= 12 && b.Slice(4, 4).SequenceEqual("ftyp"u8) && (b.Slice(8, 4).SequenceEqual("avif"u8) || b.Slice(8, 4).SequenceEqual("avis"u8))) return "image/avif";
        return null;
    }
}
