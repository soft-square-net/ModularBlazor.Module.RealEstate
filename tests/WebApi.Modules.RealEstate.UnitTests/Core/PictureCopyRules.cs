using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;

/// <summary>The picture copy (phase P5) in the model: what a copy remembers, what an updated record keeps or drops, and when an agency may copy.</summary>
public sealed class PictureCopyRules
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static ListingDetails Details() => new("Apartment - Cairo", ListingPurpose.ForSale, "Residential", "Apartment", 1_000_000m, "EGP", Country: "EG", City: "Cairo");

    private static IReadOnlyList<MediaInput> Photos(params string[] urls) => [.. urls.Select(u => new MediaInput(MediaKind.Photo, u))];

    private static Listing Imported(params string[] urls) => Listing.Import("svc", Details(), ListingStatus.Active, Now, Photos(urls), "agency:cairo-homes");

    [Fact]
    public void AHotlinkedHttpsPhotoIsToBeCopiedAndACopyIsNot()
    {
        var listing = Imported("https://a.example/1.jpg", "https://a.example/2.jpg");
        listing.PicturesToCopy.Count().ShouldBe(2);

        listing.PictureCopied(listing.Media[0], "/api/storage/public/acme/1/x.jpg", "1", new string('a', 64), Now);

        listing.Media[0].IsCopy.ShouldBeTrue();
        listing.Media[0].SourceUrl.ShouldBe("https://a.example/1.jpg");
        listing.Media[0].Url.ShouldBe("/api/storage/public/acme/1/x.jpg");
        listing.Media[0].AssetId.ShouldBe("1");
        listing.PicturesToCopy.Select(m => m.Url).ShouldBe(["https://a.example/2.jpg"]);
    }

    [Fact]
    public void ThreeFailedTriesLeaveAPhotoAHotlinkAndAFinalFailureStopsAtOnce()
    {
        var listing = Imported("https://a.example/1.jpg", "https://a.example/2.jpg");

        for (var i = 0; i < ListingMedia.MaxCopyTries; i++) listing.PictureCopyFailed(listing.Media[0]);
        listing.PictureCopyFailed(listing.Media[1], final: true);

        listing.PicturesToCopy.ShouldBeEmpty();
        listing.Media.ShouldAllBe(m => !m.IsCopy && m.Url.StartsWith("https://a.example"));
    }

    [Fact]
    public void AnUpdatedRecordKeepsTheCopyOfAnUnchangedPhotoAndDropsTheOthers()
    {
        var listing = Imported("https://a.example/1.jpg", "https://a.example/2.jpg", "https://a.example/3.jpg");
        listing.PictureCopied(listing.Media[0], "/p/1.jpg", "asset-1", new string('a', 64), Now);
        listing.PictureCopied(listing.Media[1], "/p/2.jpg", "asset-2", new string('b', 64), Now);
        listing.PictureCopyFailed(listing.Media[2]);

        // The record now serves the first photo again, a new one, and the third (which failed once).
        listing.ApplyImport(Details(), ListingStatus.Active, Now.AddHours(1), Photos("https://a.example/1.jpg", "https://a.example/4.jpg", "https://a.example/3.jpg"), "agency:cairo-homes");

        listing.Media[0].IsCopy.ShouldBeTrue();
        listing.Media[0].AssetId.ShouldBe("asset-1");
        listing.Media[1].Url.ShouldBe("https://a.example/4.jpg");
        listing.Media[1].CopyTries.ShouldBe(0);
        listing.Media[2].CopyTries.ShouldBe(1); // a failed try is not forgotten when the record comes again
        listing.TakeOrphanedCopies().ShouldBe(["asset-2"]);
        listing.TakeOrphanedCopies().ShouldBeEmpty();
    }

    [Fact]
    public void AFileAPersonPickedIsNeverOrphanedOrCopied()
    {
        var listing = Listing.Import("svc", Details(), ListingStatus.Active, Now, [new MediaInput(MediaKind.Photo, "/api/storage/public/acme/9/own.jpg", "9")], "agency:cairo-homes");

        listing.PicturesToCopy.ShouldBeEmpty();
        listing.ApplyImport(Details(), ListingStatus.Active, Now, [], "agency:cairo-homes");
        listing.TakeOrphanedCopies().ShouldBeEmpty();
    }

    [Fact]
    public void WithdrawingGivesTheAgencysAddressBackAndNamesTheFiles()
    {
        var listing = Imported("https://a.example/1.jpg", "https://a.example/2.jpg");
        listing.PictureCopied(listing.Media[0], "/p/1.jpg", "asset-1", new string('a', 64), Now);
        listing.PictureCopied(listing.Media[1], "/p/2.jpg", "asset-1", new string('a', 64), Now); // the same picture twice: one file

        var files = listing.WithdrawCopies(Now.AddDays(1));

        files.ShouldBe(["asset-1", "asset-1"]);
        listing.Media.ShouldAllBe(m => !m.IsCopy && m.AssetId == null && m.ContentHash == null);
        listing.Media.Select(m => m.Url).ShouldBe(["https://a.example/1.jpg", "https://a.example/2.jpg"]);
        listing.PicturesToCopy.Count().ShouldBe(2); // copyable again if copying is switched on again
    }

    private static PortalAgency Agency(bool enabled = false)
    {
        var agency = PortalAgency.Create(PortalAgencyRulesTests.Details(), Now);
        agency.AcceptAgreement("v", "staff-1", Now);
        if (enabled) agency.Enable(Now);
        return agency;
    }

    [Fact]
    public void CopyingNeedsTheAgreementAndAnAgencyThatIsSwitchedOff()
    {
        var agency = Agency();
        Should.Throw<DomainException>(() => agency.SetCopyPictures(true, null, "staff-1", Now));
        Should.Throw<DomainException>(() => agency.SetCopyPictures(true, "copy-1", null, Now));

        agency.SetCopyPictures(true, "copy-1", "staff-1", Now);
        agency.CopyPictures.ShouldBeTrue();
        agency.CopyAgreementVersion.ShouldBe("copy-1");
        agency.CopyAgreementBy.ShouldBe("staff-1");
        agency.CopyCleanupPending.ShouldBeFalse();

        agency.Enable(Now);
        Should.Throw<DomainException>(() => agency.SetCopyPictures(false, null, null, Now)).Message.ShouldContain("Switch the agency off");
    }

    [Fact]
    public void TurningCopyingOffSwitchingOffAndDeletingAllMarkTheCopiesForDeletion()
    {
        var off = Agency();
        off.SetCopyPictures(true, "copy-1", "staff-1", Now);
        off.SetCopyPictures(false, null, null, Now);
        off.CopyPictures.ShouldBeFalse();
        off.CopyCleanupPending.ShouldBeTrue();
        off.CopyCleanupFinished(Now);
        off.CopyCleanupPending.ShouldBeFalse();

        var switched = Agency();
        switched.SetCopyPictures(true, "copy-1", "staff-1", Now);
        switched.Enable(Now);
        switched.Disable(Now);
        switched.CopyCleanupPending.ShouldBeTrue();
        switched.Enable(Now);
        switched.CopyCleanupPending.ShouldBeFalse(); // copying goes on: the copies stay

        var deleted = Agency();
        deleted.SetCopyPictures(true, "copy-1", "staff-1", Now);
        deleted.Delete(Now);
        deleted.CopyCleanupPending.ShouldBeTrue();

        var never = Agency();
        never.Delete(Now);
        never.CopyCleanupPending.ShouldBeFalse();
    }
}
