using System.Text.RegularExpressions;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

/// <summary>
/// A property for sale or rent, stored per tenant. This is the module's structured side of a listing: what is
/// queried by number (price, rooms, area, place), its status and its price history. The descriptive content (photos,
/// text in several languages, floor plans) is a Content post made of Dynamic Fields, linked by
/// <see cref="PostPublicId"/>. Field names follow the RESO Data Dictionary 2.1 where it has one. Rules throw
/// <see cref="DomainException"/> (the endpoints answer 409); state changes only through the methods.
/// </summary>
public sealed partial class Listing : AggregateRoot<int>, ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int TypeMaxLength = 64;
    public const int NameMaxLength = 100;
    public const int AddressMaxLength = 300;
    public const int RemarksMaxLength = 2000;
    public const int UserIdLength = 128;

    private readonly List<PriceChange> _priceHistory = [];
    private readonly List<ListingMedia> _media = [];

    private Listing() { } // EF Core

    /// <summary>Set by the platform's TenantDbContext when the listing is saved.</summary>
    public string TenantId { get; set; } = "";

    /// <summary>The public id (RESO <c>ListingKey</c>): stable, never reused, safe to show in URLs and feeds.</summary>
    public Guid ListingKey { get; private set; }

    public ListingStatus Status { get; private set; }

    /// <summary>Local (an agent of the tenant owns the data) or Imported (the importer keeps it in step with another RESO Web API; nobody edits it by hand).</summary>
    public ListingOrigin Origin { get; private set; }
    /// <summary>For an imported listing: the import source it came from (a configured source's name, or <c>agency:slug</c> for a portal agency); null for a local one. The public page says "Listed by" with it, and the search can be narrowed by it.</summary>
    public string? SourceName { get; private set; }
    public const int SourceNameLength = 64;
    public const int HiddenNoteLength = 200;

    /// <summary>
    /// When the portal's staff hid this imported listing (for example as a duplicate of another agency's). A portal-side flag only: the source is not touched and
    /// the importer never changes it. A hidden listing is off every public page, feed, widget and the RESO endpoint, but staff still see it and can show it again.
    /// </summary>
    public DateTimeOffset? PortalHiddenAt { get; private set; }
    public string? PortalHiddenNote { get; private set; }
    public string Title { get; private set; } = "";
    public ListingPurpose Purpose { get; private set; }
    public string PropertyType { get; private set; } = "";
    public string? PropertySubType { get; private set; }

    public decimal? ListPrice { get; private set; }
    public decimal? OriginalListPrice { get; private set; }
    public decimal? ClosePrice { get; private set; }
    /// <summary>ISO 4217 code of every price of this listing (EGP, SAR, AED, USD...).</summary>
    public string Currency { get; private set; } = "EGP";

    public int? BedroomsTotal { get; private set; }
    public int? BathroomsTotalInteger { get; private set; }
    /// <summary>Square metres.</summary>
    public decimal? LivingArea { get; private set; }
    public int? YearBuilt { get; private set; }
    public bool? Furnished { get; private set; }

    /// <summary>ISO 3166-1 alpha-2.</summary>
    public string? Country { get; private set; }
    public string? StateOrProvince { get; private set; }
    public string? City { get; private set; }
    /// <summary>The most specific place of the tenant's location tree the listing is in (checked by the use cases).</summary>
    public int? LocationId { get; private set; }
    public string? UnparsedAddress { get; private set; }
    public decimal? Latitude { get; private set; }
    public decimal? Longitude { get; private set; }
    public string? PublicRemarks { get; private set; }

    /// <summary>The Content post (its public id) that describes this listing, if one was made.</summary>
    public Guid? PostPublicId { get; private set; }

    /// <summary>The user who owns the listing (RESO <c>ListAgentKey</c>).</summary>
    public string ListAgentKey { get; private set; } = "";
    public DateTimeOffset? OnMarketDate { get; private set; }
    public DateTimeOffset? ExpirationDate { get; private set; }
    /// <summary>
    /// While the listing is on <see cref="ListingStatus.Hold"/> (reserved for a buyer or tenant): when the hold ends and the listing is
    /// Active again, by itself. Null: held until someone releases it.
    /// </summary>
    public DateTimeOffset? HoldUntil { get; private set; }

    /// <summary>Shown first in the public search while true; only while the listing is on the market, and until <see cref="FeaturedUntil"/>.</summary>
    public bool IsFeatured { get; private set; }
    public DateTimeOffset? FeaturedUntil { get; private set; }
    /// <summary>The promotion was paid for: the public page says "Sponsored" instead of "Featured".</summary>
    public bool IsSponsored { get; private set; }

    /// <summary>The Organization unit (an agency branch, a team) the listing belongs to; null for none. Rights granted on the unit cover the listing.</summary>
    public Guid? UnitId { get; private set; }

    /// <summary>The unit's path in the organization tree (<c>/{root}/.../{unit}</c>, 32-digit ids); null without a unit.</summary>
    public string? UnitPath { get; private set; }

    /// <summary>The grant scopes of the listing: <c>unit:{id}</c> for its unit and every ancestor (a grant on a unit covers what is below it).</summary>
    public IReadOnlyList<string> Scopes => UnitPathRules.Scopes(UnitPath);

    public const int RunIdMaxLength = 64;
    public const int ReviewNoteMaxLength = 500;

    /// <summary>
    /// The workflow run (of the domain <c>realestate</c>) that reviews the listing, as the engine named it when the module confirmed
    /// the <c>submitted</c> event. Commands of any other run are refused. It stays after the review ends, until a new submission clears it.
    /// </summary>
    public string? ReviewRunId { get; private set; }

    /// <summary>The reason a reviewer gave when they returned or rejected the listing, or their note on approving it; null when none.</summary>
    public string? ReviewNote { get; private set; }

    /// <summary>The user who last decided the review.</summary>
    public string? ReviewedBy { get; private set; }

    public DateTimeOffset? ReviewedAt { get; private set; }

    /// <summary>True while a review run owns the listing: it is in review and a run was confirmed. Then only the review's commands move it.</summary>
    public bool ReviewLive => ReviewRunId is not null && Status == ListingStatus.InReview;

    /// <summary>Stores the run the engine will use for this submission. The listing must be in review. Bookkeeping: the version stays.</summary>
    public void AttachReviewRun(string runId)
    {
        if (Status != ListingStatus.InReview) throw new DomainException("Only a listing in review has a review run.");
        if (string.IsNullOrWhiteSpace(runId) || runId.Length > RunIdMaxLength) throw new DomainException("A run id is 1 to 64 characters.");
        ReviewRunId = runId;
    }

    /// <summary>
    /// A reviewer's decision, for the review's commands only: <paramref name="to"/> is Active or Coming Soon (approved), Draft (returned)
    /// or Canceled (rejected). It records who decided and why, then moves the listing.
    /// </summary>
    public void Decide(ListingStatus to, string by, string? note, DateTimeOffset now)
    {
        if (Status != ListingStatus.InReview) throw new DomainException($"A {Status} listing is not in review.");
        if (to is not (ListingStatus.Active or ListingStatus.ComingSoon or ListingStatus.Draft or ListingStatus.Canceled))
            throw new DomainException($"A review cannot move a listing to {to}.");
        if (string.IsNullOrWhiteSpace(by) || by.Length > UserIdLength) throw new DomainException("A review decision needs the person who decided.");
        var text = note?.Trim();
        if (text?.Length > ReviewNoteMaxLength) throw new DomainException($"A review note is at most {ReviewNoteMaxLength} characters.");
        ChangeStatus(to, null, now, null, byReview: true);
        ReviewedBy = by;
        ReviewNote = string.IsNullOrEmpty(text) ? null : text;
        ReviewedAt = now;
    }

    /// <summary>
    /// The agent submits a draft for review: it must belong to an agency unit (the reviewers are the unit's, then its parents') and be
    /// complete, as a public listing is. Any earlier run is forgotten; the engine's run is stored when the module confirms the submission.
    /// </summary>
    public void SubmitForReview(DateTimeOffset now)
    {
        EnsureLocal();
        if (Status != ListingStatus.Draft) throw new DomainException($"Only a draft can be submitted for review; this one is {Status}.");
        if (UnitId is null) throw new DomainException("A listing under review needs its agency unit: put it in a unit first.");
        RequireComplete();
        ChangeStatus(ListingStatus.InReview, null, now, null, byReview: true);
        ReviewRunId = null;
    }

    /// <summary>The agent takes a listing back from review (to Draft). The run id stays (a later submission replaces it).</summary>
    public void WithdrawFromReview(DateTimeOffset now)
    {
        if (Status != ListingStatus.InReview) throw new DomainException($"A {Status} listing is not in review.");
        ChangeStatus(ListingStatus.Draft, null, now, null, byReview: true);
    }

    /// <summary>
    /// Follows a moved unit: the stored path after the unit at <paramref name="oldPath"/> moved to <paramref name="newPath"/>. The
    /// version stays (nobody edited the listing), so an editor with the form open is not made to reload. True when it changed.
    /// </summary>
    public bool RebaseUnit(string oldPath, string newPath)
    {
        if (UnitPathRules.Rebase(UnitPath, oldPath, newPath) is not { } rebased) return false;
        UnitPath = rebased;
        return true;
    }

    /// <summary>Puts the listing in a unit (or takes it out with null). Validates the path; closed and canceled listings are final.</summary>
    public void SetUnit(Guid? unitId, string? unitPath, DateTimeOffset now)
    {
        EnsureLocal();
        if (Status is ListingStatus.Closed or ListingStatus.Canceled) throw new DomainException($"A {Status} listing cannot be changed.");
        var path = UnitPathRules.Require(unitId, unitPath);
        if (unitId == UnitId && path == UnitPath) return;
        // The review run is bound to the listing's agency (its area): moving it away would strand the run.
        if (ReviewLive) throw new DomainException("The listing is under review: withdraw it from review before moving it to another unit.");
        UnitId = unitId;
        UnitPath = path;
        Touch(now);
    }

    public const int MaxHoldDays = 90;
    public const int MaxFeaturedDays = 365;

    public DateTimeOffset CreatedAt { get; private set; }
    /// <summary>RESO <c>ModificationTimestamp</c>.</summary>
    public DateTimeOffset ModificationTimestamp { get; private set; }

    /// <summary>Bumped by every change; a concurrency token, so a stale edit fails instead of overwriting.</summary>
    public int Version { get; private set; }

    public IReadOnlyList<PriceChange> PriceHistory => _priceHistory;

    /// <summary>Photos, floor plans, brochures and tours, in order.</summary>
    public IReadOnlyList<ListingMedia> Media => _media;

    public const int MaxPhotos = 40;
    public const int MaxOtherMedia = 5;
    public const int UrlMaxLength = 2000;
    public const int CaptionMaxLength = 200;
    public const int AssetIdMaxLength = 64;

    /// <summary>
    /// A listing mirrored from an import source, in the status the source gave it (a RESO status, never Draft or In Review). It owns the data
    /// of the source: only <see cref="ApplyImport"/> changes it afterwards.
    /// </summary>
    public static Listing Import(string agent, ListingDetails details, ListingStatus status, DateTimeOffset now, IReadOnlyList<MediaInput>? media = null, string? sourceName = null)
    {
        var listing = Create(agent, details, now);
        listing.Origin = ListingOrigin.Imported;
        listing.SourceName = Clean(sourceName);
        listing.ReplaceMedia(media ?? []);
        listing.TakeImportedStatus(status, now);
        return listing;
    }

    /// <summary>The importer's update: the source's details and status replace what is here (a changed price is added to the history).</summary>
    public void ApplyImport(ListingDetails details, ListingStatus status, DateTimeOffset now, IReadOnlyList<MediaInput>? media = null, string? sourceName = null)
    {
        if (Origin != ListingOrigin.Imported) throw new DomainException("Only an imported listing is changed by the importer.");
        if (sourceName is not null) SourceName = Clean(sourceName);
        Apply(details, ListAgentKey, now);
        ReplaceMedia(media ?? []);
        OriginalListPrice ??= ListPrice;
        TakeImportedStatus(status, now);
    }

    /// <summary>
    /// The source no longer serves this listing: it is off the market, so it becomes <see cref="ListingStatus.Expired"/> (never deleted; if the source
    /// serves it again, <see cref="ApplyImport"/> brings it back). Returns false when it was not on the market anyway.
    /// </summary>
    public bool TakeDown(DateTimeOffset now)
    {
        if (Origin != ListingOrigin.Imported) throw new DomainException("Only an imported listing is taken down by the importer.");
        if (!ListingStatuses.IsPublishing(Status) && Status != ListingStatus.Hold) return false;
        Status = ListingStatus.Expired;
        HoldUntil = null;
        ClearFeature();
        Touch(now);
        return true;
    }

    /// <summary>Hides (or shows again) an imported listing on the portal. Returns false when nothing changed.</summary>
    public bool SetPortalHidden(bool hidden, string? note, DateTimeOffset now)
    {
        if (Origin != ListingOrigin.Imported) throw new DomainException("Only an imported listing is hidden by the portal; edit a local one instead.");
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text is { Length: > HiddenNoteLength }) throw new DomainException($"The note is at most {HiddenNoteLength} characters.");
        if (hidden == (PortalHiddenAt is not null) && (!hidden || text == PortalHiddenNote)) return false;
        PortalHiddenAt = hidden ? now : null;
        PortalHiddenNote = hidden ? text : null;
        Touch(now);
        return true;
    }

    private static string? Clean(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : name.Length > SourceNameLength ? throw new DomainException($"A source name is at most {SourceNameLength} characters.") : name.Trim();

    private void TakeImportedStatus(ListingStatus to, DateTimeOffset now)
    {
        if (to is ListingStatus.Draft or ListingStatus.InReview) throw new DomainException($"A source cannot give a listing the status {to}.");
        if (ListingStatuses.IsPublishing(to)) RequireComplete();
        if (to == ListingStatus.Active) OnMarketDate ??= now;
        Status = to;
        HoldUntil = null;
        if (!ListingStatuses.IsPublishing(to) && to != ListingStatus.Hold) ClearFeature();
        Touch(now);
    }

    /// <summary>An imported listing belongs to its source: hand edits would be overwritten by the next run, so they are refused.</summary>
    private void EnsureLocal()
    {
        if (Origin == ListingOrigin.Imported) throw new DomainException("This listing is imported from another system: its source owns the data.");
    }

    public static Listing Create(string agent, ListingDetails details, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(agent) || agent.Length > UserIdLength) throw new DomainException("A listing needs its agent.");
        var listing = new Listing
        {
            ListingKey = Guid.NewGuid(),
            Status = ListingStatus.Draft,
            ListAgentKey = agent,
            CreatedAt = now,
            ModificationTimestamp = now
        };
        listing.Apply(details, agent, now);
        listing.OriginalListPrice = listing.ListPrice;
        return listing;
    }

    /// <summary>Changes the details; a changed price is added to the history. Closed and canceled listings are final.</summary>
    public void Edit(ListingDetails details, string agent, DateTimeOffset now)
    {
        EnsureLocal();
        if (Status is ListingStatus.Closed or ListingStatus.Canceled)
            throw new DomainException($"A {Status} listing cannot be changed.");
        Apply(details, agent, now);
        if (OriginalListPrice is null) OriginalListPrice = ListPrice;
        if (Status is ListingStatus.Active or ListingStatus.ComingSoon) RequireComplete();
        Touch(now);
    }

    /// <summary>
    /// Moves the listing to <paramref name="to"/> if the lifecycle allows it. Going public needs a complete listing;
    /// closing needs the price it closed at.
    /// </summary>
    public void ChangeStatus(ListingStatus to, decimal? closePrice, DateTimeOffset now, DateTimeOffset? holdUntil = null, bool byReview = false)
    {
        EnsureLocal();
        if (ReviewLive && !byReview) throw new DomainException("The listing is under review: its reviewer decides, or withdraw it from review first.");
        if (!ListingStatuses.Next(Status).Contains(to))
            throw new DomainException($"A {Status} listing cannot become {to}.");
        if (ListingStatuses.IsPublishing(to))
        {
            RequireComplete();
            if (ExpirationDate is { } expires && expires <= now) throw new DomainException("The expiration date has passed; change it before putting the listing back on the market.");
        }
        if (holdUntil is not null && to != ListingStatus.Hold) throw new DomainException("Only a hold has an end date.");
        if (holdUntil is { } until && (until <= now || until > now.AddDays(MaxHoldDays)))
            throw new DomainException($"A hold ends within {MaxHoldDays} days from now.");
        if (to == ListingStatus.Closed)
        {
            if (closePrice is not > 0) throw new DomainException("Closing a listing needs the price it closed at.");
            ClosePrice = Math.Round(closePrice.Value, 2);
        }
        if (to == ListingStatus.Active) OnMarketDate ??= now;
        Status = to;
        HoldUntil = to == ListingStatus.Hold ? holdUntil : null;
        if (!ListingStatuses.IsPublishing(to) && to != ListingStatus.Hold) ClearFeature(); // only what is on the market is promoted
        Touch(now);
    }

    /// <summary>
    /// Promotes the listing until <paramref name="until"/> (at most <see cref="MaxFeaturedDays"/> from now); it must be on the market.
    /// <paramref name="sponsored"/> marks a paid promotion, which the public page labels as such.
    /// </summary>
    public void Feature(DateTimeOffset until, bool sponsored, DateTimeOffset now)
    {
        EnsureLocal();
        if (!ListingStatuses.IsPublishing(Status)) throw new DomainException("Only a listing on the market can be featured.");
        if (until <= now || until > now.AddDays(MaxFeaturedDays)) throw new DomainException($"A promotion ends within {MaxFeaturedDays} days from now.");
        IsFeatured = true;
        FeaturedUntil = until;
        IsSponsored = sponsored;
        Touch(now);
    }

    public void Unfeature(DateTimeOffset now)
    {
        if (!IsFeatured) return;
        ClearFeature();
        Touch(now);
    }

    /// <summary>
    /// What time does to the listing, for the lifecycle job: a hold that ended makes it Active again, an Active one past its
    /// <see cref="ExpirationDate"/> becomes Expired, and a promotion that ended is switched off. Nothing due: nothing changes.
    /// </summary>
    public LifecycleChange Sweep(DateTimeOffset now)
    {
        var released = Status == ListingStatus.Hold && HoldUntil is { } hold && hold <= now;
        if (released)
        {
            Status = ListingStatus.Active;
            HoldUntil = null;
        }
        var expired = Status == ListingStatus.Active && ExpirationDate is { } expires && expires <= now;
        if (expired)
        {
            Status = ListingStatus.Expired;
            ClearFeature();
        }
        var unfeatured = IsFeatured && FeaturedUntil is { } until && until <= now;
        if (unfeatured) ClearFeature();
        if (released || expired || unfeatured) Touch(now);
        return new LifecycleChange(released, expired, unfeatured);
    }

    private void ClearFeature()
    {
        IsFeatured = false;
        FeaturedUntil = null;
        IsSponsored = false;
    }

    /// <summary>
    /// Replaces the listing's media with <paramref name="items"/>, in the order given. Every address is https or the site's own
    /// (starting with one slash); at most <see cref="MaxPhotos"/> photos and <see cref="MaxOtherMedia"/> of each other kind.
    /// Closed and canceled listings are final.
    /// </summary>
    public void SetMedia(IReadOnlyList<MediaInput> items, DateTimeOffset now)
    {
        EnsureLocal();
        if (Status is ListingStatus.Closed or ListingStatus.Canceled)
            throw new DomainException($"A {Status} listing cannot be changed.");
        ReplaceMedia(items);
        Touch(now);
    }

    private readonly List<string> _orphanedCopies = [];

    /// <summary>
    /// The Storage files of copies this listing no longer has (the source dropped or changed the picture), once: the caller deletes them when no other
    /// listing uses them. Only copies the portal made are named here, never a file a person picked.
    /// </summary>
    public IReadOnlyList<string> TakeOrphanedCopies()
    {
        var taken = _orphanedCopies.ToArray();
        _orphanedCopies.Clear();
        return taken;
    }

    /// <summary>The photos still hotlinked that a copy run may take, in order.</summary>
    public IEnumerable<ListingMedia> PicturesToCopy => _media.Where(m => m.NeedsCopy);

    /// <summary>The picture is now a copy in Storage.</summary>
    public void PictureCopied(ListingMedia picture, string publicUrl, string assetId, string hash, DateTimeOffset now)
    {
        if (!_media.Contains(picture)) throw new DomainException("That picture is not part of this listing.");
        picture.BecameCopy(publicUrl, assetId, hash);
        Touch(now);
    }

    public void PictureCopyFailed(ListingMedia picture, bool final = false)
    {
        if (!_media.Contains(picture)) throw new DomainException("That picture is not part of this listing.");
        picture.CopyFailed(final);
    }

    /// <summary>Every copy goes back to the agency's address; returns the Storage files that were held (no longer by this listing).</summary>
    public IReadOnlyList<string> WithdrawCopies(DateTimeOffset now)
    {
        var assets = new List<string>();
        foreach (var picture in _media.Where(m => m.IsCopy))
        {
            if (picture.AssetId is { } asset) assets.Add(asset);
            picture.BackToHotlink();
        }
        if (assets.Count > 0) Touch(now);
        return assets;
    }

    private void ReplaceMedia(IReadOnlyList<MediaInput> items)
    {
        var next = new List<ListingMedia>();
        var before = _media.ToList();
        foreach (var item in items)
        {
            if (!Enum.IsDefined(item.Kind)) throw new DomainException("Choose a kind of media.");
            var url = (item.Url ?? "").Trim();
            if (!IsPublicAddress(url)) throw new DomainException("A media address is an https address, or one of the site's own starting with one slash.");
            var asset = Bounded(item.AssetId, AssetIdMaxLength, "file id");
            var caption = Bounded(item.Caption, CaptionMaxLength, "caption");
            // The same source picture as before keeps its copy (or its failed tries): an unchanged entry of an updated record is not copied again.
            var same = asset is null ? before.FirstOrDefault(m => m.Kind == item.Kind && (m.SourceUrl ?? m.Url) == url) : null;
            if (same is not null) before.Remove(same);
            next.Add(same is null ? new ListingMedia(item.Kind, url, asset, caption, next.Count) : same.Carried(caption, next.Count));
        }
        _orphanedCopies.AddRange(before.Where(m => m.IsCopy && m.AssetId is not null).Select(m => m.AssetId!));
        if (next.Count(m => m.Kind == MediaKind.Photo) > MaxPhotos) throw new DomainException($"A listing has at most {MaxPhotos} photos.");
        foreach (var kind in new[] { MediaKind.FloorPlan, MediaKind.Brochure, MediaKind.Tour360 })
            if (next.Count(m => m.Kind == kind) > MaxOtherMedia) throw new DomainException($"A listing has at most {MaxOtherMedia} files of kind {kind}.");
        _media.Clear();
        _media.AddRange(next);
    }

    /// <summary>
    /// True for an <c>https://</c> address, or an address of the site itself (one slash, then a path): no other scheme
    /// (<c>javascript:</c>, <c>data:</c>, <c>http:</c>), no <c>//host</c>, no space, control character, quote or angle bracket.
    /// </summary>
    public static bool IsPublicAddress(string url)
    {
        if (url.Length is 0 or > UrlMaxLength || url.Any(c => c <= ' ' || c is '"' or '<' or '>' or '\\' or '\x7f')) return false;
        if (url[0] == '/') return url.Length > 1 && url[1] != '/';
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0 && string.IsNullOrEmpty(uri.UserInfo);
    }

    /// <summary>A draft listing can be deleted; any other one is withdrawn or canceled instead, to keep its history.</summary>
    public void EnsureDeletable()
    {
        if (Status != ListingStatus.Draft) throw new DomainException("Only a draft listing can be deleted; withdraw or cancel the others.");
    }

    private void Touch(DateTimeOffset now)
    {
        ModificationTimestamp = now;
        Version++;
    }

    private void RequireComplete()
    {
        var missing = new List<string>();
        if (ListPrice is not > 0) missing.Add("price");
        if (string.IsNullOrWhiteSpace(Country)) missing.Add("country");
        if (string.IsNullOrWhiteSpace(City)) missing.Add("city");
        if (missing.Count > 0) throw new DomainException($"A public listing needs its {string.Join(", ", missing)}.");
    }

    private void Apply(ListingDetails d, string agent, DateTimeOffset now)
    {
        var title = (d.Title ?? "").Trim();
        if (title.Length is 0 or > TitleMaxLength) throw new DomainException($"A listing needs a title (at most {TitleMaxLength} characters).");
        if (!Enum.IsDefined(d.Purpose)) throw new DomainException("Choose for sale or for rent.");
        var type = Bounded(d.PropertyType, TypeMaxLength, "property type") ?? throw new DomainException("A listing needs its property type.");
        var currency = (d.Currency ?? "").Trim().ToUpperInvariant();
        if (!CurrencyCode().IsMatch(currency)) throw new DomainException("The currency is a three-letter ISO 4217 code, such as EGP or SAR.");
        var country = Bounded(d.Country, 2, "country")?.ToUpperInvariant();
        if (country is not null && !CountryCode().IsMatch(country)) throw new DomainException("The country is a two-letter ISO 3166 code, such as EG.");
        if (d.ListPrice is < 0) throw new DomainException("The price cannot be negative.");
        if (d.BedroomsTotal is < 0 or > 100) throw new DomainException("Bedrooms are 0 to 100.");
        if (d.BathroomsTotalInteger is < 0 or > 100) throw new DomainException("Bathrooms are 0 to 100.");
        if (d.LivingArea is <= 0) throw new DomainException("The area must be more than zero.");
        if (d.YearBuilt is < 1000 or > 2200) throw new DomainException("The year built is not a year.");
        if (d.Latitude is < -90 or > 90) throw new DomainException("Latitude is -90 to 90.");
        if (d.Longitude is < -180 or > 180) throw new DomainException("Longitude is -180 to 180.");
        if ((d.Latitude is null) != (d.Longitude is null)) throw new DomainException("Give both latitude and longitude, or neither.");

        var newPrice = d.ListPrice is { } p ? Math.Round(p, 2) : (decimal?)null;
        if (newPrice is { } price && (newPrice != ListPrice || currency != Currency))
            _priceHistory.Add(new PriceChange(ListPrice, price, currency, agent, now));

        Title = title;
        Purpose = d.Purpose;
        PropertyType = type;
        PropertySubType = Bounded(d.PropertySubType, TypeMaxLength, "property subtype");
        ListPrice = newPrice;
        Currency = currency;
        BedroomsTotal = d.BedroomsTotal;
        BathroomsTotalInteger = d.BathroomsTotalInteger;
        LivingArea = d.LivingArea is { } a ? Math.Round(a, 2) : null;
        YearBuilt = d.YearBuilt;
        Furnished = d.Furnished;
        Country = country;
        StateOrProvince = Bounded(d.StateOrProvince, NameMaxLength, "state or province");
        City = Bounded(d.City, NameMaxLength, "city");
        UnparsedAddress = Bounded(d.UnparsedAddress, AddressMaxLength, "address");
        Latitude = d.Latitude is { } la ? Math.Round(la, 6) : null;
        Longitude = d.Longitude is { } lo ? Math.Round(lo, 6) : null;
        PublicRemarks = Bounded(d.PublicRemarks, RemarksMaxLength, "description");
        ExpirationDate = d.ExpirationDate;
        PostPublicId = d.PostPublicId;
        LocationId = d.LocationId;
    }

    private static string? Bounded(string? text, int max, string what)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        if (trimmed.Length > max) throw new DomainException($"The {what} is at most {max} characters.");
        return trimmed;
    }

    [GeneratedRegex("^[A-Z]{3}$")] private static partial Regex CurrencyCode();
    [GeneratedRegex("^[A-Z]{2}$")] private static partial Regex CountryCode();
}

/// <summary>What <see cref="Listing.Sweep"/> did: a hold released, a listing expired, a promotion ended.</summary>
public readonly record struct LifecycleChange(bool Released, bool Expired, bool Unfeatured)
{
    public bool Any => Released || Expired || Unfeatured;
}
