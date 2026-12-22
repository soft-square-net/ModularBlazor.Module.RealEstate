using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Locations;

/// <summary>The tenant's places in tree order, or the children of one place.</summary>
public sealed record ListLocationsQuery(int? ParentId = null) : IQuery<Result<IReadOnlyList<LocationDto>>>;

public sealed class ListLocationsHandler(IReadRepository<Location> locations) : IQueryHandler<ListLocationsQuery, Result<IReadOnlyList<LocationDto>>>
{
    public async ValueTask<Result<IReadOnlyList<LocationDto>>> Handle(ListLocationsQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<LocationDto>>.Success([.. (await locations.ListAsync(new LocationsSpec(query.ParentId), ct)).Select(LocationDto.From)]);
}

/// <summary>Add a place under its parent (none for a governorate); its code is unique in the tenant.</summary>
public sealed record CreateLocationCommand(LocationKind Kind, int? ParentId, string Code, string NameAr, string NameEn) : ICommand<Result<LocationDto>>;

public sealed class CreateLocationHandler(IRepository<Location> locations) : ICommandHandler<CreateLocationCommand, Result<LocationDto>>
{
    public async ValueTask<Result<LocationDto>> Handle(CreateLocationCommand command, CancellationToken ct)
    {
        Location? parent = null;
        if (command.ParentId is { } parentId)
        {
            parent = await locations.FirstOrDefaultAsync(new LocationByIdSpec(parentId), ct);
            if (parent is null) return Result<LocationDto>.NotFound(LocationResults.NotFoundMessage(parentId));
        }
        var place = Location.Create(command.Kind, parent, command.Code, command.NameAr, command.NameEn);
        if (await locations.AnyAsync(new LocationByCodeSpec(place.Code), ct))
            return Result<LocationDto>.Conflict($"The code {place.Code} is already used.");
        return LocationDto.From(await locations.AddAsync(place, ct));
    }
}

/// <summary>Change a place's names. <paramref name="Version"/> is the version the caller read.</summary>
public sealed record RenameLocationCommand(int Id, int Version, string NameAr, string NameEn) : ICommand<Result<LocationDto>>;

public sealed class RenameLocationHandler(IRepository<Location> locations) : ICommandHandler<RenameLocationCommand, Result<LocationDto>>
{
    public async ValueTask<Result<LocationDto>> Handle(RenameLocationCommand command, CancellationToken ct)
    {
        var place = await locations.FirstOrDefaultAsync(new LocationByIdSpec(command.Id), ct);
        if (place is null) return Result<LocationDto>.NotFound(LocationResults.NotFoundMessage(command.Id));
        if (place.Version != command.Version)
            return Result<LocationDto>.Conflict($"Location {command.Id} is at version {place.Version}, not {command.Version}; reload it and try again.");
        place.Rename(command.NameAr, command.NameEn);
        await locations.UpdateAsync(place, ct);
        return LocationDto.From(place);
    }
}

/// <summary>Delete a place that has no places under it and no listing in it.</summary>
public sealed record DeleteLocationCommand(int Id, int Version) : ICommand<Result>;

public sealed class DeleteLocationHandler(IRepository<Location> locations, IReadRepository<Listing> listings) : ICommandHandler<DeleteLocationCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteLocationCommand command, CancellationToken ct)
    {
        var place = await locations.FirstOrDefaultAsync(new LocationByIdSpec(command.Id), ct);
        if (place is null) return Result.NotFound(LocationResults.NotFoundMessage(command.Id));
        if (place.Version != command.Version) return Result.Conflict($"Location {command.Id} changed; reload it and try again.");
        if (await locations.AnyAsync(new LocationChildrenSpec(command.Id), ct)) return Result.Conflict("Delete the places under it first.");
        if (await listings.AnyAsync(new ListingsPageSpec(new ListingFilter(LocationId: command.Id), 1, 1), ct))
            return Result.Conflict("Listings are in this place; move them first.");
        await locations.DeleteAsync(place, ct);
        return Result.NoContent();
    }
}

/// <summary>Add the 27 governorates of Egypt that the tenant does not have yet (by code), so it can run again safely.</summary>
public sealed record SeedEgyptCommand : ICommand<Result<int>>;

public sealed class SeedEgyptHandler(IRepository<Location> locations) : ICommandHandler<SeedEgyptCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(SeedEgyptCommand command, CancellationToken ct)
    {
        var added = 0;
        foreach (var (code, ar, en) in EgyptGovernorates.All)
        {
            if (await locations.AnyAsync(new LocationByCodeSpec(code), ct)) continue;
            await locations.AddAsync(Location.Create(LocationKind.Governorate, null, code, ar, en), ct);
            added++;
        }
        return added;
    }
}
