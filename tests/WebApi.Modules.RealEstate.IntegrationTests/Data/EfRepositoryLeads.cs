using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests.Data;

/// <summary>Leads on a real database: the agency's own leads only, the filters, the retention query.</summary>
public sealed class EfRepositoryLeads : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private readonly RealEstateDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private async Task<Lead> AddAsync(string tenant, string name, int listing = 1, int months = 24, DateTimeOffset? at = null)
    {
        await using var context = _database.For(tenant);
        return await new EfRepository<Lead>(context).AddAsync(
            Lead.Create(listing, "agent-1", new LeadInput(name, "01001234567", null, "hello", "consent", "ar"), at ?? Now, months), Ct);
    }

    [Fact]
    public async Task AnAgencySeesItsOwnLeadsOnly()
    {
        var saved = await AddAsync("acme", "Mona");
        await AddAsync("globex", "Omar");

        await using var acme = _database.For("acme");
        var page = await new EfRepository<Lead>(acme).ListAsync(new LeadsPageSpec(new LeadFilter(), 1, 20), Ct);
        page.Select(l => l.Name).ShouldBe(["Mona"]);
        page[0].TenantId.ShouldBe("acme");
        page[0].Id.ShouldBe(saved.Id);
    }

    [Fact]
    public async Task TheInboxFiltersByStatusListingAndText()
    {
        await AddAsync("acme", "Mona", listing: 1);
        await AddAsync("acme", "Omar", listing: 2);
        await using (var context = _database.For("acme"))
        {
            var repo = new EfRepository<Lead>(context);
            var omar = (await repo.ListAsync(new LeadsPageSpec(new LeadFilter(Text: "omar"), 1, 20), Ct)).Single();
            var tracked = (await repo.FirstOrDefaultAsync(new LeadByIdSpec(omar.Id), Ct))!;
            tracked.Follow(LeadStatus.Contacted, null, Now);
            await repo.UpdateAsync(tracked, Ct);
        }

        await using var read = _database.For("acme");
        var leads = new EfRepository<Lead>(read);
        (await leads.ListAsync(new LeadsPageSpec(new LeadFilter(Status: LeadStatus.Contacted), 1, 20), Ct)).Select(l => l.Name).ShouldBe(["Omar"]);
        (await leads.ListAsync(new LeadsPageSpec(new LeadFilter(ListingId: 1), 1, 20), Ct)).Select(l => l.Name).ShouldBe(["Mona"]);
        (await leads.ListAsync(new LeadsPageSpec(new LeadFilter(Text: "01001"), 1, 20), Ct)).Count.ShouldBe(2);
        (await leads.CountAsync(new LeadsPageSpec(new LeadFilter(), 1, 1), Ct)).ShouldBe(2); // the total ignores the paging
    }

    [Fact]
    public async Task OnlyLeadsPastTheirRetentionAreDueAndRecentOnesAreCounted()
    {
        await AddAsync("acme", "Old", months: 12, at: Now.AddMonths(-13));
        await AddAsync("acme", "Fresh", months: 12, at: Now.AddDays(-1));

        // SQLite (this test engine) cannot compare DateTimeOffset in SQL; PostgreSQL, SQL Server, MySQL and Oracle can. So the two time
        // specifications are checked on the stored rows in memory: what is stored (and its tenant filter) is what is under test.
        await using var context = _database.For("acme");
        var stored = await new EfRepository<Lead>(context).ListAsync(new LeadsPageSpec(new LeadFilter(), 1, 20), Ct);
        new ExpiredLeadsSpec(Now, 100).Evaluate(stored).Select(l => l.Name).ShouldBe(["Old"]);
        new RecentLeadsSpec(Now.AddHours(-1)).Evaluate(stored).ShouldBeEmpty();
        new RecentLeadsSpec(Now.AddDays(-2)).Evaluate(stored).Select(l => l.Name).ShouldBe(["Fresh"]);
    }
}
