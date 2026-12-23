using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Units;

/// <summary>
/// <c>org.unit-moved.v1</c> as Organization publishes it: the unit and its whole subtree now live under <see cref="NewPath"/>.
/// Copied here with only the fields used, never referenced: no type is shared between modules.
/// </summary>
public sealed record UnitMoved(Guid UnitId, string OldPath, string NewPath);

/// <summary>
/// Follows a moved Organization unit: the stored unit paths of the listings at or below it are rebased, so the rights granted
/// on the unit and its ancestors follow the tree. It never saves: handlers run in the platform's inbox transaction, which
/// commits the changes with the inbox row, and a second delivery is dropped.
/// </summary>
public sealed class OrgUnitMovedHandler(IRepository<Listing> listings, IRepository<Lead> leads, ILogger<OrgUnitMovedHandler> log) : IIntegrationEventHandler
{
    public const string Type = "org.unit-moved.v1";

    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var moved = envelope.DataAs<UnitMoved>();
        if (string.IsNullOrEmpty(moved.OldPath) || string.IsNullOrEmpty(moved.NewPath) || moved.OldPath == moved.NewPath) return;
        var count = 0;
        foreach (var listing in await listings.ListAsync(new ListingsInUnitTreeSpec(moved.OldPath), ct))
            if (listing.RebaseUnit(moved.OldPath, moved.NewPath)) count++;
        var movedLeads = 0;
        foreach (var lead in await leads.ListAsync(new LeadsInUnitTreeSpec(moved.OldPath), ct))
            if (lead.RebaseUnit(moved.OldPath, moved.NewPath)) movedLeads++;
        if (count > 0 || movedLeads > 0) log.LogInformation("Unit {Unit} moved: {Count} listings and {Leads} leads rebased", moved.UnitId, count, movedLeads);
    }
}
