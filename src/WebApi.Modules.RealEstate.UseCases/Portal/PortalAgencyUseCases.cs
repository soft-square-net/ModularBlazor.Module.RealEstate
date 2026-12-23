using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ImportAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

/// <summary>An agency of the portal registry as the page sees it. The client secret is never in it (<see cref="HasSecret"/> only).</summary>
public sealed record PortalAgencyDto(int Id, string Slug, string NameAr, string NameEn, string? Phone, string? Website, string BaseUrl, string? RemoteTenant,
    string? TokenUrl, string? ClientId, bool HasSecret, string? Scope, string ListAgentUserId, string DefaultCurrency, int IntervalMinutes, bool Enabled, bool TakeDownPending,
    string? AgreementVersion, string? AgreementBy, DateTimeOffset? AgreementAt, bool AgreementCurrent, string? Problem, bool Deleted,
    DateTimeOffset? LastRunAt, int Created, int Updated, int Skipped, int Expired, string? LastError, DateTimeOffset? BackoffUntil, int Listings, int TakenDown, int Version,
    bool CopyPictures, bool CopyAgreementCurrent, bool CopyCleanupPending, DateTimeOffset? PicturesAt, int PicturesCopied, int PicturesFailed, int PicturesSkipped);

/// <summary>What a page sends to create or change an agency. <see cref="ClientSecret"/> empty keeps the saved one; a value replaces it.</summary>
public sealed record PortalAgencyInput(string Slug, string NameAr, string NameEn, string? Phone, string? Website, string BaseUrl, string? RemoteTenant, string? TokenUrl,
    string? ClientId, string? ClientSecret, string? Scope, string ListAgentUserId, string? DefaultCurrency, int? IntervalMinutes);

/// <summary>What the test of an agency found. The message is safe to show: no body, no secret.</summary>
public sealed record PortalAgencyTestResult(bool Ok, string Message, string? SampleKey);

internal static class PortalAgencyMapper
{
    public static async Task<PortalAgencyDto> ToDtoAsync(PortalAgency a, IReadRepository<ImportState> states, IReadRepository<ImportedListing> imported,
        string tenantId, IReadOnlyCollection<string> allowedHosts, DateTimeOffset now, CancellationToken ct)
    {
        var state = await states.FirstOrDefaultAsync(new ImportStateBySourceSpec(a.SourceName), ct);
        var rows = await imported.ListAsync(new ImportedBySourceSpec(a.SourceName), ct);
        // The problem the importer would meet; the secret is checked for presence only (a placeholder), the real one is read when the agency is read.
        var problem = PortalAgencySource.ProblemOf(PortalAgencySource.ToOptions(a, tenantId, a.HasSecret ? "x" : null), allowedHosts);
        return new PortalAgencyDto(a.Id, a.Slug, a.NameAr, a.NameEn, a.Phone, a.Website, a.BaseUrl, a.RemoteTenant, a.TokenUrl, a.ClientId, a.HasSecret, a.Scope,
            a.ListAgentUserId, a.DefaultCurrency, a.IntervalMinutes, a.Enabled, a.TakeDownPending, a.AgreementVersion, a.AgreementBy, a.AgreementAt,
            a.AgreementVersion == PortalAgreement.Version, problem, a.IsDeleted,
            state?.LastRunAt, state?.LastCreated ?? 0, state?.LastUpdated ?? 0, state?.LastSkipped ?? 0, state?.LastExpired ?? 0, state?.LastError,
            state is { } s && s.IsBackingOff(now) ? s.BackoffUntil : null, rows.Count, rows.Count(r => r.TakenDownAt is not null), a.Version,
            a.CopyPictures, a.CopyAgreementVersion == PortalAgreement.CopyVersion, a.CopyCleanupPending, state?.PicturesAt, state?.PicturesCopied ?? 0, state?.PicturesFailed ?? 0, state?.PicturesSkipped ?? 0);
    }
}

/// <summary>The agencies of the portal registry (the live ones, or the deleted ones), with how each is doing.</summary>
public sealed record ListPortalAgenciesQuery(bool Deleted) : IQuery<Result<IReadOnlyList<PortalAgencyDto>>>;

public sealed class ListPortalAgenciesHandler(IReadRepository<PortalAgency> agencies, IReadRepository<ImportState> states, IReadRepository<ImportedListing> imported,
    ITenantContext tenant, IOptionsMonitor<ImportOptions> options, TimeProvider clock) : IQueryHandler<ListPortalAgenciesQuery, Result<IReadOnlyList<PortalAgencyDto>>>
{
    public async ValueTask<Result<IReadOnlyList<PortalAgencyDto>>> Handle(ListPortalAgenciesQuery query, CancellationToken ct)
    {
        var tenantId = tenant.Tenant?.Id ?? "";
        var allowed = options.CurrentValue.AllowedHosts;
        var now = clock.GetUtcNow();
        var list = new List<PortalAgencyDto>();
        foreach (var agency in await agencies.ListAsync(new PortalAgenciesSpec(query.Deleted), ct))
            list.Add(await PortalAgencyMapper.ToDtoAsync(agency, states, imported, tenantId, allowed, now, ct));
        return list;
    }
}

public sealed record GetPortalAgencyQuery(int Id) : IQuery<Result<PortalAgencyDto>>;

public sealed class GetPortalAgencyHandler(IReadRepository<PortalAgency> agencies, IReadRepository<ImportState> states, IReadRepository<ImportedListing> imported,
    ITenantContext tenant, IOptionsMonitor<ImportOptions> options, TimeProvider clock) : IQueryHandler<GetPortalAgencyQuery, Result<PortalAgencyDto>>
{
    public async ValueTask<Result<PortalAgencyDto>> Handle(GetPortalAgencyQuery query, CancellationToken ct) =>
        await agencies.FirstOrDefaultAsync(new PortalAgencyByIdSpec(query.Id), ct) is { } agency
            ? await PortalAgencyMapper.ToDtoAsync(agency, states, imported, tenant.Tenant?.Id ?? "", options.CurrentValue.AllowedHosts, clock.GetUtcNow(), ct)
            : Result<PortalAgencyDto>.NotFound($"Agency {query.Id} was not found.");
}

/// <summary>Adds an agency, switched off. It is read only after the agreement is accepted and it is switched on.</summary>
public sealed record CreatePortalAgencyCommand(PortalAgencyInput Input) : ICommand<Result<PortalAgencyDto>>;

public sealed class CreatePortalAgencyHandler(IRepository<PortalAgency> agencies, IReadRepository<ImportState> states, IReadRepository<ImportedListing> imported,
    ISecretProtector secrets, ITenantContext tenant, IOptionsMonitor<ImportOptions> options, TimeProvider clock) : ICommandHandler<CreatePortalAgencyCommand, Result<PortalAgencyDto>>
{
    public const int MaxAgencies = 500;

    public async ValueTask<Result<PortalAgencyDto>> Handle(CreatePortalAgencyCommand command, CancellationToken ct)
    {
        var tenantId = tenant.Tenant?.Id;
        if (string.IsNullOrEmpty(tenantId)) return Result<PortalAgencyDto>.Forbidden();
        var input = command.Input;
        var details = PortalAgencyInputs.Details(input);
        var now = clock.GetUtcNow();

        if (await agencies.AnyAsync(new PortalAgencyBySlugSpec((input.Slug ?? "").Trim()), ct)) return Result<PortalAgencyDto>.Conflict($"The short name '{input.Slug}' is already used (deleted agencies keep theirs).");
        if (await agencies.CountAsync(new PortalAgenciesSpec(false), ct) >= MaxAgencies) return Result<PortalAgencyDto>.Conflict($"At most {MaxAgencies} agencies.");

        var agency = PortalAgency.Create(details, now);
        if (PortalAgencyInputs.Problem(agency, input.ClientSecret, tenantId, options.CurrentValue.AllowedHosts) is { } problem)
            return Result<PortalAgencyDto>.Invalid(new ValidationError("agency", problem));
        if (agency.TokenUrl is not null && !string.IsNullOrWhiteSpace(input.ClientSecret))
            agency.SetProtectedSecret(secrets.Protect(PortalAgencySource.ScopeOf(tenantId, agency.Slug), input.ClientSecret.Trim()), now);
        await agencies.AddAsync(agency, ct);
        return await PortalAgencyMapper.ToDtoAsync(agency, states, imported, tenantId, options.CurrentValue.AllowedHosts, now, ct);
    }
}

/// <summary>Changes an agency. <paramref name="Version"/> is the version the caller read. The connection can change only while the agency is switched off.</summary>
public sealed record UpdatePortalAgencyCommand(int Id, int Version, PortalAgencyInput Input) : ICommand<Result<PortalAgencyDto>>;

public sealed class UpdatePortalAgencyHandler(IRepository<PortalAgency> agencies, IReadRepository<ImportState> states, IReadRepository<ImportedListing> imported,
    ISecretProtector secrets, ITenantContext tenant, IOptionsMonitor<ImportOptions> options, TimeProvider clock) : ICommandHandler<UpdatePortalAgencyCommand, Result<PortalAgencyDto>>
{
    public async ValueTask<Result<PortalAgencyDto>> Handle(UpdatePortalAgencyCommand command, CancellationToken ct)
    {
        var tenantId = tenant.Tenant?.Id;
        if (string.IsNullOrEmpty(tenantId)) return Result<PortalAgencyDto>.Forbidden();
        var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyByIdSpec(command.Id), ct);
        if (agency is null) return Result<PortalAgencyDto>.NotFound($"Agency {command.Id} was not found.");
        if (agency.Version != command.Version) return Result<PortalAgencyDto>.Conflict($"Agency {command.Id} changed; reload it and try again.");
        if (agency.Enabled && PortalAgencyInputs.ChangesConnection(agency, command.Input))
            return Result<PortalAgencyDto>.Conflict("Switch the agency off before changing how it is reached.");

        var now = clock.GetUtcNow();
        agency.Update(PortalAgencyInputs.Details(command.Input), now);
        var replaces = agency.TokenUrl is not null && !string.IsNullOrWhiteSpace(command.Input.ClientSecret);
        if (PortalAgencyInputs.Problem(agency, replaces ? command.Input.ClientSecret : agency.HasSecret ? "x" : null, tenantId, options.CurrentValue.AllowedHosts) is { } problem)
            return Result<PortalAgencyDto>.Invalid(new ValidationError("agency", problem));
        if (replaces) agency.SetProtectedSecret(secrets.Protect(PortalAgencySource.ScopeOf(tenantId, agency.Slug), command.Input.ClientSecret!.Trim()), now);
        await agencies.UpdateAsync(agency, ct);
        return await PortalAgencyMapper.ToDtoAsync(agency, states, imported, tenantId, options.CurrentValue.AllowedHosts, now, ct);
    }
}

internal static class PortalAgencyInputs
{
    public static PortalAgencyDetails Details(PortalAgencyInput i) => new((i.Slug ?? "").Trim(), i.NameAr, i.NameEn, i.Phone, i.Website, i.BaseUrl, i.RemoteTenant, i.TokenUrl,
        i.ClientId, i.Scope, i.ListAgentUserId, string.IsNullOrWhiteSpace(i.DefaultCurrency) ? "EGP" : i.DefaultCurrency, i.IntervalMinutes ?? PortalAgency.DefaultIntervalMinutes);

    public static bool ChangesConnection(PortalAgency a, PortalAgencyInput i)
    {
        static string? B(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
        return B(i.BaseUrl) != a.BaseUrl || B(i.RemoteTenant) != a.RemoteTenant || B(i.TokenUrl) != a.TokenUrl || B(i.ClientId) != a.ClientId || B(i.Scope) != a.Scope
            || B(i.ListAgentUserId) != a.ListAgentUserId || (B(i.DefaultCurrency) ?? "EGP").ToUpperInvariant() != a.DefaultCurrency;
    }

    /// <summary>What the importer would object to; a secret that is given (or already saved, passed as a placeholder) only has to exist.</summary>
    public static string? Problem(PortalAgency agency, string? secret, string tenantId, IEnumerable<string> allowedHosts) =>
        PortalAgencySource.ProblemOf(PortalAgencySource.ToOptions(agency, tenantId, string.IsNullOrWhiteSpace(secret) ? null : "x"), allowedHosts);
}

/// <summary>
/// Switches an agency on or off. On: the agreement must be accepted (this version), the settings usable, and the agency is read again from the start, so
/// listings taken down earlier come back. Off: it is no longer read and its listings are taken down at once (a first batch now, the job finishes the rest).
/// </summary>
public sealed record SetPortalAgencyEnabledCommand(int Id, int Version, bool Enabled, bool AcceptAgreement) : ICommand<Result<PortalAgencyDto>>;

public sealed class SetPortalAgencyEnabledHandler(IRepository<PortalAgency> agencies, IRepository<ImportState> states, IReadRepository<ImportedListing> imported, ImportRunner runner,
    IAccessScopes access, ITenantContext tenant, IOptionsMonitor<ImportOptions> options, TimeProvider clock) : ICommandHandler<SetPortalAgencyEnabledCommand, Result<PortalAgencyDto>>
{
    public const int FirstBatch = 200;

    public async ValueTask<Result<PortalAgencyDto>> Handle(SetPortalAgencyEnabledCommand command, CancellationToken ct)
    {
        var tenantId = tenant.Tenant?.Id;
        if (string.IsNullOrEmpty(tenantId)) return Result<PortalAgencyDto>.Forbidden();
        var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyByIdSpec(command.Id), ct);
        if (agency is null) return Result<PortalAgencyDto>.NotFound($"Agency {command.Id} was not found.");
        if (agency.Version != command.Version) return Result<PortalAgencyDto>.Conflict($"Agency {command.Id} changed; reload it and try again.");
        var allowed = options.CurrentValue.AllowedHosts;
        var now = clock.GetUtcNow();

        if (command.Enabled)
        {
            if (agency.IsDeleted) return Result<PortalAgencyDto>.Conflict("The agency is deleted; restore it first.");
            if (agency.Enabled) return await Dto(agency, tenantId, allowed, now, ct);
            if (PortalAgencyInputs.Problem(agency, agency.HasSecret ? "x" : null, tenantId, allowed) is { } problem)
                return Result<PortalAgencyDto>.Invalid(new ValidationError("agency", problem));
            if (agency.AgreementVersion != PortalAgreement.Version)
            {
                if (!command.AcceptAgreement) return Result<PortalAgencyDto>.Invalid(new ValidationError(nameof(command.AcceptAgreement), "Accept the republishing agreement first."));
                if (access.UserId is not { Length: > 0 } me) return Result<PortalAgencyDto>.Forbidden();
                agency.AcceptAgreement(PortalAgreement.Version, me, now);
            }
            agency.Enable(now);
            if (await states.FirstOrDefaultAsync(new ImportStateBySourceSpec(agency.SourceName), ct) is { } state)
            {
                state.Reset();
                await states.UpdateAsync(state, ct);
            }
            await agencies.UpdateAsync(agency, ct);
            return await Dto(agency, tenantId, allowed, now, ct);
        }

        if (!agency.Enabled && !agency.TakeDownPending) return await Dto(agency, tenantId, allowed, now, ct);
        agency.Disable(now);
        await agencies.UpdateAsync(agency, ct);
        if (!await runner.TakeDownSourceAsync(agency.SourceName, FirstBatch, ct))
        {
            agency.TakeDownFinished(clock.GetUtcNow());
            await agencies.UpdateAsync(agency, ct);
        }
        return await Dto(agency, tenantId, allowed, now, ct);
    }

    private async Task<PortalAgencyDto> Dto(PortalAgency agency, string tenantId, IReadOnlyCollection<string> allowed, DateTimeOffset now, CancellationToken ct) =>
        await PortalAgencyMapper.ToDtoAsync(agency, (IReadRepository<ImportState>)states, imported, tenantId, allowed, now, ct);
}

/// <summary>
/// Turns the copying of an agency's photos on or off (phase P5). Only while the agency is switched off. On needs the copy agreement of this version (accepted
/// now or before); off deletes the copies, and the listings show the agency's own pictures again.
/// </summary>
public sealed record SetPortalAgencyCopyPicturesCommand(int Id, int Version, bool CopyPictures, bool AcceptCopyAgreement) : ICommand<Result<PortalAgencyDto>>;

public sealed class SetPortalAgencyCopyPicturesHandler(IRepository<PortalAgency> agencies, IReadRepository<ImportState> states, IReadRepository<ImportedListing> imported,
    IAccessScopes access, ITenantContext tenant, IOptionsMonitor<ImportOptions> options, TimeProvider clock) : ICommandHandler<SetPortalAgencyCopyPicturesCommand, Result<PortalAgencyDto>>
{
    public async ValueTask<Result<PortalAgencyDto>> Handle(SetPortalAgencyCopyPicturesCommand command, CancellationToken ct)
    {
        var tenantId = tenant.Tenant?.Id;
        if (string.IsNullOrEmpty(tenantId)) return Result<PortalAgencyDto>.Forbidden();
        var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyByIdSpec(command.Id), ct);
        if (agency is null) return Result<PortalAgencyDto>.NotFound($"Agency {command.Id} was not found.");
        if (agency.Version != command.Version) return Result<PortalAgencyDto>.Conflict($"Agency {command.Id} changed; reload it and try again.");
        var now = clock.GetUtcNow();

        string? by = null;
        if (command.CopyPictures && !agency.CopyPictures && agency.CopyAgreementVersion != PortalAgreement.CopyVersion)
        {
            if (!command.AcceptCopyAgreement) return Result<PortalAgencyDto>.Invalid(new ValidationError(nameof(command.AcceptCopyAgreement), "Accept the copy agreement first."));
            if (access.UserId is not { Length: > 0 } me) return Result<PortalAgencyDto>.Forbidden();
            by = me;
        }
        else if (command.CopyPictures && !agency.CopyPictures) by = agency.CopyAgreementBy ?? access.UserId;
        try { agency.SetCopyPictures(command.CopyPictures, PortalAgreement.CopyVersion, by, now); }
        catch (DomainException e) { return Result<PortalAgencyDto>.Conflict(e.Message); }
        await agencies.UpdateAsync(agency, ct);
        return await PortalAgencyMapper.ToDtoAsync(agency, states, imported, tenantId, options.CurrentValue.AllowedHosts, now, ct);
    }
}

/// <summary>Deletes an agency that is switched off: it is hidden and never read; its listings stay taken down. It can be restored.</summary>
public sealed record DeletePortalAgencyCommand(int Id, int Version) : ICommand<Result>;

public sealed class DeletePortalAgencyHandler(IRepository<PortalAgency> agencies, TimeProvider clock) : ICommandHandler<DeletePortalAgencyCommand, Result>
{
    public async ValueTask<Result> Handle(DeletePortalAgencyCommand command, CancellationToken ct)
    {
        var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyByIdSpec(command.Id), ct);
        if (agency is null) return Result.NotFound($"Agency {command.Id} was not found.");
        if (agency.Version != command.Version) return Result.Conflict($"Agency {command.Id} changed; reload it and try again.");
        if (agency.Enabled) return Result.Conflict("Switch the agency off before deleting it.");
        agency.Delete(clock.GetUtcNow());
        await agencies.UpdateAsync(agency, ct);
        return Result.Success();
    }
}

public sealed record RestorePortalAgencyCommand(int Id, int Version) : ICommand<Result<PortalAgencyDto>>;

public sealed class RestorePortalAgencyHandler(IRepository<PortalAgency> agencies, IReadRepository<ImportState> states, IReadRepository<ImportedListing> imported,
    ITenantContext tenant, IOptionsMonitor<ImportOptions> options, TimeProvider clock) : ICommandHandler<RestorePortalAgencyCommand, Result<PortalAgencyDto>>
{
    public async ValueTask<Result<PortalAgencyDto>> Handle(RestorePortalAgencyCommand command, CancellationToken ct)
    {
        var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyByIdSpec(command.Id), ct);
        if (agency is null) return Result<PortalAgencyDto>.NotFound($"Agency {command.Id} was not found.");
        if (agency.Version != command.Version) return Result<PortalAgencyDto>.Conflict($"Agency {command.Id} changed; reload it and try again.");
        var now = clock.GetUtcNow();
        agency.Restore(now); // comes back switched off
        await agencies.UpdateAsync(agency, ct);
        return await PortalAgencyMapper.ToDtoAsync(agency, states, imported, tenant.Tenant?.Id ?? "", options.CurrentValue.AllowedHosts, now, ct);
    }
}

/// <summary>
/// Tries the agency without writing anything: signs in, reads the first page and maps its first record. Says in words what is wrong (not allowed, the
/// sign-in is refused, not a RESO feed, no listings, a record that cannot be read).
/// </summary>
public sealed record TestPortalAgencyCommand(int Id) : ICommand<Result<PortalAgencyTestResult>>;

public sealed class TestPortalAgencyHandler(IReadRepository<PortalAgency> agencies, ISecretProtector secrets, IResoSourceFactory sources, ITenantContext tenant,
    IOptionsMonitor<ImportOptions> options) : ICommandHandler<TestPortalAgencyCommand, Result<PortalAgencyTestResult>>
{
    public async ValueTask<Result<PortalAgencyTestResult>> Handle(TestPortalAgencyCommand command, CancellationToken ct)
    {
        var tenantId = tenant.Tenant?.Id;
        if (string.IsNullOrEmpty(tenantId)) return Result<PortalAgencyTestResult>.Forbidden();
        var agency = await agencies.FirstOrDefaultAsync(new PortalAgencyByIdSpec(command.Id), ct);
        if (agency is null) return Result<PortalAgencyTestResult>.NotFound($"Agency {command.Id} was not found.");

        var built = PortalAgencySource.TryBuild(agency, tenantId, secrets, options.CurrentValue.AllowedHosts, out var problem);
        if (built is null) return new PortalAgencyTestResult(false, problem ?? "The settings cannot be used.", null);
        try
        {
            using var feed = sources.Create(agency.SourceName, built);
            await foreach (var record in feed.PullAsync(null, ct))
            {
                var outcome = ResoImportMapper.Map(record, built.DefaultCurrency, new Uri(built.BaseUrl.TrimEnd('/') + "/"));
                return outcome.Record is null
                    ? new PortalAgencyTestResult(false, "Signed in and read a record, but it cannot be imported: " + (outcome.Skipped ?? "not importable"), null)
                    : new PortalAgencyTestResult(true, "Signed in, read a listing and it can be imported.", outcome.Record.Key);
            }
            return new PortalAgencyTestResult(false, "The feed answered but serves no listings.", null);
        }
        catch (ImportSourceException e) { return new PortalAgencyTestResult(false, e.Message, null); }
    }
}
