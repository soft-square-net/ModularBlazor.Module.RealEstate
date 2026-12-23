using System.Text;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.Measures;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// One page of the leads the caller may see, newest first, narrowed by status, listing, assignee or text (name, email, phone). A tenant-wide grant of
/// <c>realestate.leads</c> sees every lead; a grant on a unit, the leads of that unit and below; and everyone their own (see <see cref="LeadAccess"/>).
/// </summary>
public sealed record ListLeadsQuery(LeadFilter Filter, int Page = 1, int PageSize = 20) : IQuery<Result<LeadPage>>;

/// <summary>One page of the caller's own leads: assigned to them, or assigned to nobody and about a listing of theirs. Needs no grant, only a signed-in user.</summary>
public sealed record ListMyLeadsQuery(LeadFilter Filter, int Page = 1, int PageSize = 20) : IQuery<Result<LeadPage>>;

public sealed class ListLeadsHandler(IReadRepository<Lead> leads, IOptions<RealEstateOptions> options, IAccessScopes access) : IQueryHandler<ListLeadsQuery, Result<LeadPage>>
{
    public async ValueTask<Result<LeadPage>> Handle(ListLeadsQuery query, CancellationToken ct)
    {
        var paging = ListingResults.CheckPage(query.Page, query.PageSize, options.Value.MaxPageSize);
        if (!paging.IsSuccess) return paging.As<LeadPage>();
        var assigned = LeadAssignment.ResolveFilter(query.Filter.Assigned, access, out var assignedTo);
        if (!assigned.IsSuccess) return assigned.As<LeadPage>();
        var filter = query.Filter with { Text = query.Filter.Text is null ? null : ArabicDigits.Normalize(query.Filter.Text), Assigned = assignedTo };
        var spec = new LeadsPageSpec(filter, query.Page, query.PageSize, await LeadAccess.VisibilityAsync(access, ct));
        var items = await leads.ListAsync(spec, ct);
        var total = await leads.CountAsync(spec, ct);
        return new LeadPage([.. items.Select(LeadDto.From)], query.Page, query.PageSize, total);
    }
}

public sealed class ListMyLeadsHandler(IReadRepository<Lead> leads, IOptions<RealEstateOptions> options, IAccessScopes access) : IQueryHandler<ListMyLeadsQuery, Result<LeadPage>>
{
    public async ValueTask<Result<LeadPage>> Handle(ListMyLeadsQuery query, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result<LeadPage>.Forbidden();
        var paging = ListingResults.CheckPage(query.Page, query.PageSize, options.Value.MaxPageSize);
        if (!paging.IsSuccess) return paging.As<LeadPage>();
        var filter = query.Filter with { Text = query.Filter.Text is null ? null : ArabicDigits.Normalize(query.Filter.Text), Assigned = null };
        var spec = new LeadsPageSpec(filter, query.Page, query.PageSize, LeadAccess.OwnOnly(access));
        var items = await leads.ListAsync(spec, ct);
        var total = await leads.CountAsync(spec, ct);
        return new LeadPage([.. items.Select(LeadDto.From)], query.Page, query.PageSize, total);
    }
}

/// <summary>One lead: also what the visitor gets when they ask to see their data.</summary>
public sealed record GetLeadQuery(int Id) : IQuery<Result<LeadDto>>;

public sealed class GetLeadHandler(IReadRepository<Lead> leads, IAccessScopes access) : IQueryHandler<GetLeadQuery, Result<LeadDto>>
{
    public async ValueTask<Result<LeadDto>> Handle(GetLeadQuery query, CancellationToken ct) =>
        await leads.FirstOrDefaultAsync(new LeadReadByIdSpec(query.Id), ct) is { } lead && await LeadAccess.MayWorkAsync(access, lead, ct)
            ? LeadDto.From(lead)
            : Result<LeadDto>.NotFound(LeadResults.NotFoundMessage(query.Id)); // a lead the caller may not see is "not found"
}

/// <summary>Follow-up: set the status and the private note, at the version the caller read.</summary>
public sealed record FollowLeadCommand(int Id, int Version, LeadStatus Status, string? Note) : ICommand<Result<LeadDto>>;

public sealed class FollowLeadHandler(IRepository<Lead> leads, TimeProvider clock, IAccessScopes access) : ICommandHandler<FollowLeadCommand, Result<LeadDto>>
{
    public async ValueTask<Result<LeadDto>> Handle(FollowLeadCommand command, CancellationToken ct)
    {
        var lead = await leads.FirstOrDefaultAsync(new LeadByIdSpec(command.Id), ct);
        if (lead is null || !await LeadAccess.MayWorkAsync(access, lead, ct)) return Result<LeadDto>.NotFound(LeadResults.NotFoundMessage(command.Id));
        if (lead.Version != command.Version) return Result<LeadDto>.Conflict(LeadResults.StaleMessage(command.Id, lead.Version, command.Version));
        lead.Follow(command.Status, command.Note, clock.GetUtcNow());
        await leads.UpdateAsync(lead, ct);
        return LeadDto.From(lead);
    }
}

/// <summary>Try to pass a lead on to its agency again (one that was not delivered), at the version the caller read.</summary>
public sealed record RetryLeadForwardCommand(int Id, int Version) : ICommand<Result<LeadDto>>;

public sealed class RetryLeadForwardHandler(IRepository<Lead> leads, TimeProvider clock, IAccessScopes access) : ICommandHandler<RetryLeadForwardCommand, Result<LeadDto>>
{
    public async ValueTask<Result<LeadDto>> Handle(RetryLeadForwardCommand command, CancellationToken ct)
    {
        var lead = await leads.FirstOrDefaultAsync(new LeadByIdSpec(command.Id), ct);
        if (lead is null) return Result<LeadDto>.NotFound(LeadResults.NotFoundMessage(command.Id));
        if (!await LeadAccess.MayAsync(access, RealEstatePermissions.Leads, lead, ct)) return Result<LeadDto>.Forbidden(LeadAccess.Refusal(RealEstatePermissions.Leads));
        if (lead.Version != command.Version) return Result<LeadDto>.Conflict(LeadResults.StaleMessage(command.Id, lead.Version, command.Version));
        lead.RetryForward(clock.GetUtcNow());
        await leads.UpdateAsync(lead, ct);
        return LeadDto.From(lead);
    }
}

/// <summary>Delete a lead (a visitor's request to erase their data): gone for good.</summary>
public sealed record DeleteLeadCommand(int Id, int Version) : ICommand<Result>;

public sealed class DeleteLeadHandler(IRepository<Lead> leads, IAccessScopes access) : ICommandHandler<DeleteLeadCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteLeadCommand command, CancellationToken ct)
    {
        var lead = await leads.FirstOrDefaultAsync(new LeadByIdSpec(command.Id), ct);
        if (lead is null) return Result.NotFound(LeadResults.NotFoundMessage(command.Id));
        if (!await LeadAccess.MayAsync(access, RealEstatePermissions.Leads, lead, ct)) return Result.Forbidden(LeadAccess.Refusal(RealEstatePermissions.Leads));
        if (lead.Version != command.Version) return Result.Conflict(LeadResults.StaleMessage(command.Id, lead.Version, command.Version));
        await leads.DeleteAsync(lead, ct);
        return Result.NoContent();
    }
}

/// <summary>The retention job: delete every lead past its retention time (up to <see cref="Max"/> at a time; run again for more).</summary>
public sealed record PurgeExpiredLeadsCommand : ICommand<Result<PurgeResult>>
{
    public const int Max = 1000;
}

public sealed class PurgeExpiredLeadsHandler(IRepository<Lead> leads, TimeProvider clock) : ICommandHandler<PurgeExpiredLeadsCommand, Result<PurgeResult>>
{
    public async ValueTask<Result<PurgeResult>> Handle(PurgeExpiredLeadsCommand command, CancellationToken ct)
    {
        var expired = await leads.ListAsync(new ExpiredLeadsSpec(clock.GetUtcNow(), PurgeExpiredLeadsCommand.Max), ct);
        if (expired.Count > 0) await leads.DeleteRangeAsync(expired, ct);
        return new PurgeResult(expired.Count);
    }
}

/// <summary>The leads of a filter as CSV (UTF-8 with a byte order mark so Excel reads Arabic), up to <see cref="Max"/> rows. Cells that could run as a formula are neutralised.</summary>
public sealed record ExportLeadsQuery(LeadFilter Filter) : IQuery<Result<string>>
{
    public const int Max = 5000;
}

public sealed class ExportLeadsHandler(IReadRepository<Lead> leads, IAccessScopes access) : IQueryHandler<ExportLeadsQuery, Result<string>>
{
    public async ValueTask<Result<string>> Handle(ExportLeadsQuery query, CancellationToken ct)
    {
        var assigned = LeadAssignment.ResolveFilter(query.Filter.Assigned, access, out var assignedTo);
        if (!assigned.IsSuccess) return assigned.As<string>();
        var rows = await leads.ListAsync(new LeadsExportSpec(query.Filter with { Assigned = assignedTo }, ExportLeadsQuery.Max, await LeadAccess.VisibilityAsync(access, ct)), ct);
        var sb = new StringBuilder("\uFEFFid,listing,status,name,phone,email,message,language,consent_at,created_at,expires_at,note,assigned_user_id\r\n");
        foreach (var l in rows)
            sb.Append(string.Join(',', [
                l.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), l.ListingId.ToString(System.Globalization.CultureInfo.InvariantCulture), l.Status.ToString(),
                Cell(l.Name), Cell(l.Phone), Cell(l.Email), Cell(l.Message), l.Language, l.ConsentAt.ToString("O"), l.CreatedAt.ToString("O"), l.ExpiresAt.ToString("O"), Cell(l.Note), Cell(l.AssignedUserId)])).Append("\r\n");
        return sb.ToString();
    }

    /// <summary>A CSV cell: quoted, quotes doubled; a leading = + - @ or tab gets an apostrophe so a spreadsheet does not run it as a formula.</summary>
    public static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var safe = value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }
}
