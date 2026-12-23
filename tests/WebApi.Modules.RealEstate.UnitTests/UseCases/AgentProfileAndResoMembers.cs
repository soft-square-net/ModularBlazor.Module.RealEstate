using Ardalis.Specification;
using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Modules.RealEstate.Core.AgentAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Agents;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.UseCases;

/// <summary>The agent's opt-in public entry and the RESO Member and Office resources made from it.</summary>
public class AgentProfileAndResoMembers
{
    private readonly IRepository<AgentProfile> _profiles = Substitute.For<IRepository<AgentProfile>>();
    private readonly IAccessScopes _access = Substitute.For<IAccessScopes>();
    private readonly IUserNames _names = Substitute.For<IUserNames>();
    private readonly IUnitMemberships _memberships = Substitute.For<IUnitMemberships>();
    private readonly TestClock _clock = new();
    private static readonly Guid Agency = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AgentProfileAndResoMembers()
    {
        _access.UserId.Returns("user-7");
        _names.ResolveAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([new UserDisplayName("user-7", "Mona Hassan")]);
        _memberships.MemberOfAsync("user-7", Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([new MemberUnit(Agency.ToString("N"), new Dictionary<string, string> { ["en"] = "Nile Homes", ["ar"] = "نايل هومز" })]);
    }

    private PublishAgentProfileHandler Publish() => new(_profiles, _access, _names, _memberships, _clock);

    [Fact]
    public async Task AgreeingStoresTheNameFromTheAccountAndTheAgencyNameFromTheUnitInTheAskedLanguage()
    {
        _profiles.FirstOrDefaultAsync(Arg.Any<ISpecification<AgentProfile>>(), Arg.Any<CancellationToken>()).Returns((AgentProfile?)null);
        AgentProfile? stored = null;
        _profiles.AddAsync(Arg.Do<AgentProfile>(p => stored = p), Arg.Any<CancellationToken>()).Returns(c => c.Arg<AgentProfile>());

        var result = await Publish().Handle(new PublishAgentProfileCommand(Agency, true, "ar"), Ct);

        result.IsSuccess.ShouldBeTrue();
        stored.ShouldNotBeNull();
        stored.UserId.ShouldBe("user-7");
        stored.DisplayName.ShouldBe("Mona Hassan");
        stored.OfficeName.ShouldBe("نايل هومز");
        stored.ConsentText.ShouldBe(AgentConsent.TextAr);
        result.Value.MemberKey.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task WithoutTheTickedBoxNothingIsStored()
    {
        var result = await Publish().Handle(new PublishAgentProfileCommand(null, false, "en"), Ct);

        result.Status.ShouldBe(ResultStatus.Invalid);
        await _profiles.DidNotReceive().AddAsync(Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAgencyTheAgentDoesNotBelongToIsRefused()
    {
        _memberships.MemberOfAsync("user-7", Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([]);

        var result = await Publish().Handle(new PublishAgentProfileCommand(Agency, true, "en"), Ct);

        result.Status.ShouldBe(ResultStatus.Invalid);
        await _profiles.DidNotReceive().AddAsync(Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAccountWithoutADisplayNameCannotBeListed()
    {
        _names.ResolveAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([]);

        (await Publish().Handle(new PublishAgentProfileCommand(null, true, "en"), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task WhenTheIdentityServiceIsDownTheAnswerIsUnavailableNotAnError()
    {
        _names.ResolveAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns<Task<IReadOnlyList<UserDisplayName>>>(_ => throw new UserNamesUnavailableException("down"));

        (await Publish().Handle(new PublishAgentProfileCommand(null, true, "en"), Ct)).Status.ShouldBe(ResultStatus.Unavailable);
    }

    [Fact]
    public async Task AgreeingAgainChangesTheSameEntryAndKeepsItsKey()
    {
        var existing = AgentProfile.Create("user-7", "Old Name", null, null, AgentConsent.Text, _clock.Now);
        _profiles.FirstOrDefaultAsync(Arg.Any<ISpecification<AgentProfile>>(), Arg.Any<CancellationToken>()).Returns(existing);
        var key = existing.MemberKey;

        var result = await Publish().Handle(new PublishAgentProfileCommand(Agency, true, "en"), Ct);

        result.IsSuccess.ShouldBeTrue();
        existing.DisplayName.ShouldBe("Mona Hassan");
        existing.MemberKey.ShouldBe(key);
        await _profiles.Received(1).UpdateAsync(existing, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WithdrawingDeletesTheEntryAndIsQuietWhenThereIsNone()
    {
        var existing = AgentProfile.Create("user-7", "Mona", null, null, AgentConsent.Text, _clock.Now);
        _profiles.FirstOrDefaultAsync(Arg.Any<ISpecification<AgentProfile>>(), Arg.Any<CancellationToken>()).Returns(existing, (AgentProfile?)null);
        var handler = new WithdrawAgentProfileHandler(_profiles, _access);

        (await handler.Handle(new WithdrawAgentProfileCommand(), Ct)).IsSuccess.ShouldBeTrue();
        (await handler.Handle(new WithdrawAgentProfileCommand(), Ct)).IsSuccess.ShouldBeTrue();

        await _profiles.Received(1).DeleteAsync(existing, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AMemberRecordHasTheNameAndAgencyAndNeverTheUserIdOrContactDetails()
    {
        var profile = AgentProfile.Create("user-7", "Mona Hassan", Agency, "Nile Homes", AgentConsent.Text, _clock.Now);

        var json = ResoMembers.Member(profile).ToJsonString();

        json.ShouldContain("Mona Hassan");
        json.ShouldContain(Agency.ToString("N"));
        json.ShouldNotContain("user-7");
        ResoMembers.Member(profile).Select(p => p.Key).ShouldBe(ResoMembers.MemberFields.Select(f => f.Name));
    }

    [Fact]
    public async Task OfficesAreOnePerUnitWithTheLatestNameAndTheNewestTime()
    {
        var older = AgentProfile.Create("a", "A", Agency, "Old Name", AgentConsent.Text, _clock.Now);
        var newer = AgentProfile.Create("b", "B", Agency, "New Name", AgentConsent.Text, _clock.Now.AddDays(1));
        var reader = Substitute.For<IReadRepository<AgentProfile>>();
        reader.ListAsync(Arg.Any<ISpecification<AgentProfile>>(), Arg.Any<CancellationToken>()).Returns([older, newer]);

        var result = await new GetResoOfficesHandler(reader).Handle(new GetResoOfficesQuery(null, null, true), Ct);

        result.Value.Items.Count.ShouldBe(1);
        result.Value.Count.ShouldBe(1);
        result.Value.Items[0]["OfficeName"]!.GetValue<string>().ShouldBe("New Name");
        result.Value.Items[0]["OfficeKey"]!.GetValue<string>().ShouldBe(Agency.ToString("N"));
    }

    [Fact]
    public async Task AnOfficeKeyThatIsNotAUnitIdIsNotFound()
    {
        var reader = Substitute.For<IReadRepository<AgentProfile>>();
        reader.ListAsync(Arg.Any<ISpecification<AgentProfile>>(), Arg.Any<CancellationToken>()).Returns([]);

        (await new GetResoOfficeHandler(reader).Handle(new GetResoOfficeQuery("nope"), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task ATopOverTheLimitIsAnInvalidQuery()
    {
        var reader = Substitute.For<IReadRepository<AgentProfile>>();

        (await new GetResoMembersHandler(reader).Handle(new GetResoMembersQuery(ResoMembers.MaxTop + 1, null, false), Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void TheMetadataDeclaresMemberAndOfficeAsEntitySets()
    {
        var csdl = ResoMetadata.Csdl();

        csdl.ShouldContain("EntitySet Name=\"Member\"");
        csdl.ShouldContain("EntitySet Name=\"Office\"");
        csdl.ShouldContain("MemberFullName");
    }

    [Fact]
    public void AProfileNeedsAUnitWithItsNameAndTheNameStaysWithinItsLimit()
    {
        Should.Throw<DomainException>(() => AgentProfile.Create("u", "N", Agency, null, AgentConsent.Text, _clock.Now));
        Should.Throw<DomainException>(() => AgentProfile.Create("u", "N", null, "Office", AgentConsent.Text, _clock.Now));
        Should.Throw<DomainException>(() => AgentProfile.Create("u", new string('x', AgentProfile.NameMaxLength + 1), null, null, AgentConsent.Text, _clock.Now));
        Should.Throw<DomainException>(() => AgentProfile.Create("u", "N", null, null, "", _clock.Now));
    }
}
