using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

public static class LeadAssignment
{
    /// <summary>The inbox filter "assigned": null or empty (all), "none", "me" (the caller's id) or a user id.</summary>
    public static Result ResolveFilter(string? assigned, IAccessScopes access, out string? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(assigned)) return Result.Success();
        var text = assigned.Trim();
        if (text.Length > Lead.UserIdLength) return Result.Invalid(new ValidationError("assigned", "That user id is too long."));
        if (string.Equals(text, LeadFilter.None, StringComparison.OrdinalIgnoreCase)) { value = LeadFilter.None; return Result.Success(); }
        if (!string.Equals(text, LeadFilter.Me, StringComparison.OrdinalIgnoreCase)) { value = text; return Result.Success(); }
        if (access.UserId is not { Length: > 0 } me) return Result.Forbidden();
        value = me;
        return Result.Success();
    }
}

/// <summary>
/// Hands a lead to a user of the tenant (<see cref="UserId"/> null: takes it back). Needs <c>realestate.leads.assign</c>. The user must be a member of the tenant (the
/// platform's names directory knows them); the lead is changed at the version the caller read, and the change is published as an event with ids only.
/// </summary>
public sealed record AssignLeadCommand(int Id, int Version, string? UserId) : ICommand<Result<LeadDto>>;

public sealed class AssignLeadHandler(IRepository<Lead> leads, IAccessScopes access, IUserNames names, IIntegrationEvents events, TimeProvider clock, LeadMail mail)
    : ICommandHandler<AssignLeadCommand, Result<LeadDto>>
{
    public async ValueTask<Result<LeadDto>> Handle(AssignLeadCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<LeadDto>.Forbidden();
        var lead = await leads.FirstOrDefaultAsync(new LeadByIdSpec(command.Id), ct);
        if (lead is null) return Result<LeadDto>.NotFound(LeadResults.NotFoundMessage(command.Id));
        if (!await LeadAccess.MayAsync(access, RealEstatePermissions.LeadsAssign, lead, ct)) return Result<LeadDto>.Forbidden(LeadAccess.Refusal(RealEstatePermissions.LeadsAssign));
        if (lead.Version != command.Version) return Result<LeadDto>.Conflict(LeadResults.StaleMessage(command.Id, lead.Version, command.Version));

        var user = string.IsNullOrWhiteSpace(command.UserId) ? null : command.UserId.Trim();
        if (user is not null)
        {
            try
            {
                if (!(await names.ResolveAsync([user], ct)).Any(n => n.UserId == user))
                    return Result<LeadDto>.Invalid(new ValidationError(nameof(command.UserId), "That person is not a member of this agency."));
            }
            catch (UserNamesUnavailableException) { return Result<LeadDto>.Unavailable("The people directory did not answer; try again later."); }
        }
        return await ApplyAsync(lead, user, me, leads, events, clock, ct, mail);
    }

    internal static async ValueTask<Result<LeadDto>> ApplyAsync(Lead lead, string? user, string by, IRepository<Lead> leads, IIntegrationEvents events, TimeProvider clock, CancellationToken ct, LeadMail? mail = null)
    {
        var previous = lead.AssignedUserId;
        try
        {
            if (lead.Assign(user, by, clock.GetUtcNow()))
            {
                events.Publish(RealEstateEvents.LeadAssigned, new LeadAssigned(lead.Id, lead.ListingId, lead.AssignedUserId, previous), RealEstateEvents.LeadSubject(lead.Id));
                if (mail is not null) await mail.LeadAssignedAsync(lead, by, ct); // published before the save, so it commits (or not) with the lead
                await leads.UpdateAsync(lead, ct); // one save: the lead and the event
            }
        }
        catch (DomainException e) { return Result<LeadDto>.Invalid(new ValidationError("lead", e.Message)); }
        return LeadDto.From(lead);
    }
}

/// <summary>Takes an unassigned lead for oneself. Needs only <c>realestate.leads</c>; a lead somebody has already is not taken from them (that is an assignment).</summary>
public sealed record TakeLeadCommand(int Id, int Version) : ICommand<Result<LeadDto>>;

public sealed class TakeLeadHandler(IRepository<Lead> leads, IAccessScopes access, IIntegrationEvents events, TimeProvider clock) : ICommandHandler<TakeLeadCommand, Result<LeadDto>>
{
    public async ValueTask<Result<LeadDto>> Handle(TakeLeadCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<LeadDto>.Forbidden();
        var lead = await leads.FirstOrDefaultAsync(new LeadByIdSpec(command.Id), ct);
        if (lead is null || !await LeadAccess.MayWorkAsync(access, lead, ct)) return Result<LeadDto>.NotFound(LeadResults.NotFoundMessage(command.Id));
        if (lead.Version != command.Version) return Result<LeadDto>.Conflict(LeadResults.StaleMessage(command.Id, lead.Version, command.Version));
        if (lead.AssignedUserId is not null && lead.AssignedUserId != me) return Result<LeadDto>.Conflict("Someone has this lead already; ask a person who may assign leads.");
        return await AssignLeadHandler.ApplyAsync(lead, me, me, leads, events, clock, ct);
    }
}
