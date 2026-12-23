using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>Lead assignment against a real database (SQLite): it is stored, and the inbox and the CSV can be narrowed by it.</summary>
public sealed class LeadAssignmentOnDatabase : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly RealEstateDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private async Task SeedAsync()
    {
        await using var context = _database.For("acme");
        var repo = new EfRepository<Lead>(context);
        foreach (var (name, assignee) in new[] { ("Mona", "user-1"), ("Omar", "user-2"), ("Salma", (string?)null), ("Hady", "user-1") })
        {
            var lead = Lead.Create(7, "agent-9", new LeadInput(name, "01001234567", null, null, "I agree", "en"), Now, 24);
            if (assignee is not null) lead.Assign(assignee, "boss-1", Now);
            await repo.AddAsync(lead, Ct);
        }
    }

    private async Task<string[]> NamesAsync(string? assigned, string? caller = "user-1")
    {
        await using var context = _database.For("acme");
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns(caller);
        access.ScopesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([AccessScope.Tenant]); // a tenant-wide grant: every lead
        var handler = new ListLeadsHandler(new EfRepository<Lead>(context), Options.Create(new RealEstateOptions()), access);
        var page = await handler.Handle(new ListLeadsQuery(new LeadFilter(Assigned: assigned)), Ct);
        page.IsSuccess.ShouldBeTrue();
        return [.. page.Value.Items.Select(l => l.Name).Order()];
    }

    [Fact]
    public async Task TheAssignmentIsStoredAndTheInboxCanBeNarrowedByIt()
    {
        await SeedAsync();

        (await NamesAsync(null)).ShouldBe(["Hady", "Mona", "Omar", "Salma"]);
        (await NamesAsync("me")).ShouldBe(["Hady", "Mona"]);
        (await NamesAsync("me", caller: "user-2")).ShouldBe(["Omar"]);
        (await NamesAsync("none")).ShouldBe(["Salma"]);
        (await NamesAsync("user-2")).ShouldBe(["Omar"]);
        (await NamesAsync("nobody-knows")).ShouldBeEmpty();
    }

    [Fact]
    public async Task TheCsvCarriesTheAssigneesIdAndTheSameFilter()
    {
        await SeedAsync();
        await using var context = _database.For("acme");
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns("user-1");
        access.ScopesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([AccessScope.Tenant]);

        var csv = await new ExportLeadsHandler(new EfRepository<Lead>(context), access).Handle(new ExportLeadsQuery(new LeadFilter(Assigned: "me")), Ct);

        csv.IsSuccess.ShouldBeTrue();
        csv.Value.ShouldContain(",note,assigned_user_id\r\n");
        csv.Value.ShouldContain("\"user-1\"");
        csv.Value.ShouldNotContain("Omar");
        csv.Value.ShouldNotContain("Salma");
    }

    [Fact]
    public async Task AnAssignmentSurvivesAReloadAndATakeBackClearsIt()
    {
        await SeedAsync();
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Lead>(context);
            var mona = (await repo.ListAsync(Ct)).Single(l => l.Name == "Mona");
            mona.AssignedUserId.ShouldBe("user-1");
            (mona.AssignedBy, mona.AssignedAt).ShouldBe(("boss-1", Now));
            mona.Assign(null, "boss-2", Now.AddDays(1));
            await repo.UpdateAsync(mona, Ct);
        }

        await using var again = _database.For("acme");
        var reloaded = (await new EfRepository<Lead>(again).ListAsync(Ct)).Single(l => l.Name == "Mona");
        reloaded.AssignedUserId.ShouldBeNull();
        reloaded.AssignedBy.ShouldBe("boss-2");
    }
}
