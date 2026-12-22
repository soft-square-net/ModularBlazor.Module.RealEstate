using System.Text.Json;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Contracts.Messaging;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Events;

/// <summary>
/// When a listing was edited or changed status (on any replica, in any pool), tell the browsers that watch it, on the
/// live topic <c>realestate:listing:{id}</c>. The event arrives only after the change was committed, so the browsers
/// re-read data that is already there.
/// <para>Handlers run in a tenant scope of this module's container, once per event (the module's inbox drops a second
/// delivery). Do not call SaveChanges here. When a handler throws, the event is retried, then dead-lettered.</para>
/// </summary>
public sealed class ListingChangedLiveHandler(ILiveNotifier live) : IIntegrationEventHandler
{
    /// <summary>The live message type browsers receive.</summary>
    public const string MessageType = "listing-changed";

    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Type != RealEstateEvents.ListingChanged && envelope.Type != RealEstateEvents.ListingStatusChanged)
            return Task.CompletedTask;

        var change = envelope.DataAs<ListingRef>(); // both events carry the id and the version
        return live.PublishAsync(RealEstateEvents.ListingTopic(change.Id), MessageType,
            JsonSerializer.SerializeToElement(new { change.Id, change.Version }, JsonSerializerOptions.Web), sequence: change.Version, ct);
    }
}

/// <summary>The two fields every listing event carries.</summary>
public sealed record ListingRef(int Id, int Version);
