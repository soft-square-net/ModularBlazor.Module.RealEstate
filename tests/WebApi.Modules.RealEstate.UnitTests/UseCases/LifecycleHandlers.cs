using Ardalis.Result;
using Ardalis.Specification;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Lifecycle;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>The lifecycle run, the promotion commands, the job around them and how a promotion shows on the public page.</summary>
public class LifecycleHandlers
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IRepository<Listing> _listings = Substitute.For<IRepository<Listing>>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly TestClock _clock = new();

    public LifecycleHandlers() => ListingHandlers.GrantEverywhere(_access);

    private Listing OnMarket(DateTimeOffset? expires = null)
    {
        var listing = Listing.Create("agent-1", ListingRules.Details() with { ExpirationDate = expires }, _clock.Now);
        listing.ChangeStatus(ListingStatus.Active, null, _clock.Now);
        return listing;
    }

    [Fact]
    public async Task TheRunAppliesTimeToEveryDueListingAndPublishesAStatusEventOnlyForStatusChanges()
    {
        var held = OnMarket(); held.ChangeStatus(ListingStatus.Hold, null, _clock.Now, _clock.Now.AddDays(1));
        var expiring = OnMarket(_clock.Now.AddDays(2));
        var promoted = OnMarket(); promoted.Feature(_clock.Now.AddDays(3), false, _clock.Now);
        _listings.ListAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns([held, expiring, promoted]);
        _clock.Advance(TimeSpan.FromDays(10));

        var result = await new RunListingLifecycleHandler(_listings, _events, _clock).Handle(new RunListingLifecycleCommand(), Ct);

        result.Value.ShouldBe(new LifecycleResult(1, 1, 1));
        held.Status.ShouldBe(ListingStatus.Active);
        expiring.Status.ShouldBe(ListingStatus.Expired);
        promoted.IsFeatured.ShouldBeFalse();
        _events.ReceivedWithAnyArgs(2).Publish(default!, default!, default!); // released and expired; the promotion's end is no status change
        await _listings.ReceivedWithAnyArgs(3).UpdateAsync(default!, Ct);
    }

    [Fact]
    public async Task FeaturingNeedsTheCurrentVersionAndAnUnknownListingIsNotFound()
    {
        var listing = OnMarket();
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);
        var handler = new FeatureListingHandler(_listings, _access, _clock);

        (await handler.Handle(new FeatureListingCommand(1, listing.Version + 5, _clock.Now.AddDays(3), false), Ct)).Status.ShouldBe(ResultStatus.Conflict);
        var ok = await handler.Handle(new FeatureListingCommand(1, listing.Version, _clock.Now.AddDays(3), true), Ct);
        ok.Value.IsFeatured.ShouldBeTrue();
        ok.Value.IsSponsored.ShouldBeTrue();

        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns((Listing?)null);
        (await handler.Handle(new FeatureListingCommand(9, 1, _clock.Now.AddDays(3), false), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task UnfeaturingEndsThePromotion()
    {
        var listing = OnMarket();
        listing.Feature(_clock.Now.AddDays(3), true, _clock.Now);
        _listings.FirstOrDefaultAsync(Arg.Any<ISpecification<Listing>>(), Arg.Any<CancellationToken>()).Returns(listing);

        var result = await new UnfeatureListingHandler(_listings, _access, _clock).Handle(new UnfeatureListingCommand(1, listing.Version), Ct);

        result.Value.IsFeatured.ShouldBeFalse();
    }

    [Fact]
    public void ACardCarriesAFeaturedOrSponsoredBadgeAndAPaidOneIsAlwaysLabelled()
    {
        var plain = OnMarket();
        var featured = OnMarket(); featured.Feature(_clock.Now.AddDays(3), false, _clock.Now);
        var sponsored = OnMarket(); sponsored.Feature(_clock.Now.AddDays(3), true, _clock.Now);

        PublicHtml.Badge("en", plain).ShouldBe("");
        PublicHtml.Badge("en", featured).ShouldContain("Featured");
        PublicHtml.Badge("en", sponsored).ShouldContain("Sponsored");
        PublicHtml.Badge("ar", sponsored).ShouldContain("إعلان ممول");
        PublicHtml.Detail("en", "/en/properties", sponsored).ShouldContain("re-sponsored");
        PublicHtml.Detail("en", "/en/properties", plain).ShouldNotContain("re-badge");
    }

    private static TenantInfo Tenant(string id, TenantStatus status = TenantStatus.Active) => new(id, id, status, [], "", "");

    private (ListingLifecycleJob Job, ISender Sender) Job(RealEstateOptions? settings = null, params TenantInfo[] tenants)
    {
        var sender = Substitute.For<ISender>();
        var directory = Substitute.For<ITenantDirectory>();
        directory.All.Returns(tenants);
        var services = new ServiceCollection().AddSingleton(Substitute.For<ITenantScopeInitializer>()).AddSingleton(sender).BuildServiceProvider();
        return (new ListingLifecycleJob(directory, services, Options.Create(settings ?? new RealEstateOptions()), NullLogger<ListingLifecycleJob>.Instance), sender);
    }

    [Fact]
    public async Task TheJobRunsEveryActiveTenantAndAddsUpWhatChanged()
    {
        var (job, sender) = Job(null, Tenant("a"), Tenant("b", TenantStatus.Suspended), Tenant("c"));
        sender.Send(Arg.Any<RunListingLifecycleCommand>(), Arg.Any<CancellationToken>()).Returns(new ValueTask<Result<LifecycleResult>>(new LifecycleResult(1, 2, 3)));

        (await job.RunOnceAsync(Ct)).ShouldBe(new LifecycleResult(2, 4, 6));
        await sender.ReceivedWithAnyArgs(2).Send(default(RunListingLifecycleCommand)!, Ct);
    }

    [Fact]
    public async Task AFullRoundIsFollowedByAnotherAndAFailingTenantDoesNotStopTheOthers()
    {
        var (job, sender) = Job(null, Tenant("a"), Tenant("b"));
        var calls = 0;
        sender.Send(Arg.Any<RunListingLifecycleCommand>(), Arg.Any<CancellationToken>()).Returns(_ =>
            ++calls switch
            {
                1 => new ValueTask<Result<LifecycleResult>>(new LifecycleResult(RunListingLifecycleCommand.Max, 0, 0)),
                2 => throw new InvalidOperationException("database is down"), // second round of tenant a
                _ => new ValueTask<Result<LifecycleResult>>(new LifecycleResult(0, 4, 0))
            });

        var result = await job.RunOnceAsync(Ct);

        result.Expired.ShouldBe(4); // tenant b still ran
        result.Released.ShouldBe(RunListingLifecycleCommand.Max); // what tenant a did before it failed counts
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-5, null)]
    [InlineData(15, 15)]
    [InlineData(99999, 1440)]
    public void TheIntervalIsClampedAndZeroSwitchesTheJobOff(int minutes, int? expected)
    {
        var interval = ListingLifecycleJob.Interval(new RealEstateOptions { LifecycleIntervalMinutes = minutes });
        if (expected is null) interval.ShouldBeNull();
        else interval!.Value.TotalMinutes.ShouldBe(expected.Value);
    }
}
