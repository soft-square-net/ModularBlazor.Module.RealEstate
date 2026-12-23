using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Agents;

/// <summary>What an agent sees of their own public profile.</summary>
public sealed record AgentProfileDto(Guid MemberKey, string DisplayName, Guid? OfficeUnitId, string? OfficeName, string ConsentText, DateTimeOffset ConsentAt, int Version)
{
    public static AgentProfileDto From(AgentProfile p) => new(p.MemberKey, p.DisplayName, p.OfficeUnitId, p.OfficeName, p.ConsentText, p.ConsentAt, p.Version);
}

/// <summary>The text an agent accepts before their name and agency go into the public property feed.</summary>
public static class AgentConsent
{
    public const string Text =
        "I agree that my name and my agency's name are shown publicly in this site's property data feed (RESO Member and Office). " +
        "My phone number and email address are not shown. I can withdraw at any time and the entry is deleted.";

    public const string TextAr =
        "أوافق على ظهور اسمي واسم الشركة التي أتبعها علنًا في خلاصة بيانات العقارات لهذا الموقع (RESO Member وOffice). " +
        "لا يظهر رقم هاتفي ولا بريدي الإلكتروني. يمكنني سحب موافقتي في أي وقت فيُحذف ما نُشر.";

    public static string For(string? language) => string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? TextAr : Text;
}

/// <summary>The caller's own public profile; NotFound when they have not agreed.</summary>
public sealed record GetMyAgentProfileQuery : IQuery<Result<AgentProfileDto>>;

public sealed class GetMyAgentProfileHandler(IReadRepository<AgentProfile> profiles, IAccessScopes access) : IQueryHandler<GetMyAgentProfileQuery, Result<AgentProfileDto>>
{
    public async ValueTask<Result<AgentProfileDto>> Handle(GetMyAgentProfileQuery query, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<AgentProfileDto>.Forbidden();
        var profile = await profiles.FirstOrDefaultAsync(new AgentProfileByUserSpec(me), ct);
        return profile is null ? Result<AgentProfileDto>.NotFound("You have not agreed to be listed.") : AgentProfileDto.From(profile);
    }
}

/// <summary>
/// The caller agrees to show their name (from the identity service, never typed) and, when they give one, their agency in the public feed.
/// The agency must be a unit they are a current member of; its name is the unit's title in <paramref name="Language"/> (else any).
/// <paramref name="Consent"/> must be true.
/// </summary>
public sealed record PublishAgentProfileCommand(Guid? OfficeUnitId, bool Consent, string? Language) : ICommand<Result<AgentProfileDto>>;

public sealed class PublishAgentProfileHandler(IRepository<AgentProfile> profiles, IAccessScopes access, IUserNames names, IUnitMemberships memberships, TimeProvider clock)
    : ICommandHandler<PublishAgentProfileCommand, Result<AgentProfileDto>>
{
    public async ValueTask<Result<AgentProfileDto>> Handle(PublishAgentProfileCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<AgentProfileDto>.Forbidden();
        if (!command.Consent) return Result<AgentProfileDto>.Invalid(new ValidationError(nameof(command.Consent), "Accept the consent text to be listed."));

        string displayName;
        try
        {
            displayName = (await names.ResolveAsync([me], ct)).FirstOrDefault(n => n.UserId == me)?.DisplayName ?? "";
        }
        catch (UserNamesUnavailableException) { return Result<AgentProfileDto>.Unavailable("Your name could not be read just now; try again later."); }
        if (string.IsNullOrWhiteSpace(displayName)) return Result<AgentProfileDto>.Invalid(new ValidationError("name", "Your account has no display name to show; set one first."));

        string? officeName = null;
        if (command.OfficeUnitId is { } unit)
        {
            var asked = unit.ToString("N");
            var mine = (await memberships.MemberOfAsync(me, [asked], ct)).FirstOrDefault(m => string.Equals(m.UnitId, asked, StringComparison.OrdinalIgnoreCase));
            if (mine is null) return Result<AgentProfileDto>.Invalid(new ValidationError(nameof(command.OfficeUnitId), "You can show only an agency you belong to."));
            officeName = TitleOf(mine, command.Language);
            if (officeName is null) return Result<AgentProfileDto>.Invalid(new ValidationError(nameof(command.OfficeUnitId), "That agency has no name to show."));
        }

        var now = clock.GetUtcNow();
        var consent = AgentConsent.For(command.Language);
        var profile = await profiles.FirstOrDefaultAsync(new AgentProfileByUserSpec(me), ct);
        if (profile is null)
        {
            profile = AgentProfile.Create(me, displayName, command.OfficeUnitId, officeName, consent, now);
            await profiles.AddAsync(profile, ct);
        }
        else
        {
            profile.Set(displayName, command.OfficeUnitId, officeName, consent, now);
            await profiles.UpdateAsync(profile, ct);
        }
        return AgentProfileDto.From(profile);
    }

    private static string? TitleOf(MemberUnit unit, string? language)
    {
        var titles = unit.Titles;
        if (titles is null || titles.Count == 0) return null;
        if (language is { Length: > 0 } && titles.TryGetValue(language, out var wanted) && !string.IsNullOrWhiteSpace(wanted)) return wanted;
        return titles.Values.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
    }
}

/// <summary>The caller withdraws: their entry is deleted at once (the feed stops showing it). NoContent whether or not there was one.</summary>
public sealed record WithdrawAgentProfileCommand : ICommand<Result>;

public sealed class WithdrawAgentProfileHandler(IRepository<AgentProfile> profiles, IAccessScopes access) : ICommandHandler<WithdrawAgentProfileCommand, Result>
{
    public async ValueTask<Result> Handle(WithdrawAgentProfileCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result.Forbidden();
        if (await profiles.FirstOrDefaultAsync(new AgentProfileByUserSpec(me), ct) is { } profile) await profiles.DeleteAsync(profile, ct);
        return Result.Success();
    }
}
