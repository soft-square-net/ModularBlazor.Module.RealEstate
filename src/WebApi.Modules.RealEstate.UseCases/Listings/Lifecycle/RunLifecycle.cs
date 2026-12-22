using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Lifecycle;

/// <summary>How many listings one run changed.</summary>
public sealed record LifecycleResult(int Released, int Expired, int Unfeatured)
{
    public int Total => Released + Expired + Unfeatured;
}

/// <summary>
/// What time does to listings, for the current tenant: holds that ended put the listing back on the market, Active listings past their
/// expiration date become Expired, and ended promotions are switched off. Does up to <see cref="Max"/> listings a call; the job calls again
/// while a call was full. Status changes publish the same event as a manual change.
/// </summary>
public sealed record RunListingLifecycleCommand : ICommand<Result<LifecycleResult>>
{
    public const int Max = 500;
}

public sealed class RunListingLifecycleHandler(IRepository<Listing> listings, IIntegrationEvents events, TimeProvider clock)
    : ICommandHandler<RunListingLifecycleCommand, Result<LifecycleResult>>
{
    public async ValueTask<Result<LifecycleResult>> Handle(RunListingLifecycleCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var due = await listings.ListAsync(new DueListingsSpec(now, RunListingLifecycleCommand.Max), ct);
        int released = 0, expired = 0, unfeatured = 0;
        foreach (var listing in due)
        {
            var from = listing.Status;
            var change = listing.Sweep(now);
            if (!change.Any) continue;
            if (change.Released) released++;
            if (change.Expired) expired++;
            if (change.Unfeatured) unfeatured++;
            if (listing.Status != from)
                events.Publish(RealEstateEvents.ListingStatusChanged, new ListingStatusChanged(listing.Id, listing.Version, from.ToString(), listing.Status.ToString()),
                    RealEstateEvents.ListingSubject(listing.Id));
            await listings.UpdateAsync(listing, ct);
        }
        return new LifecycleResult(released, expired, unfeatured);
    }
}
