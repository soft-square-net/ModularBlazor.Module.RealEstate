using soft.square.net.WebApi.Modules.RealEstate.UseCases.Import;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Portal;

/// <summary>The host allow-list: the only thing that stops a page from pointing the importer at any address.</summary>
public sealed class HostAllowListTests
{
    [Theory]
    [InlineData("https://feed.agency.example/reso", "feed.agency.example", true)]
    [InlineData("https://FEED.Agency.Example:8443/reso", "feed.agency.example", true)]   // case and port do not matter
    [InlineData("https://a.agency.example/reso", "*.agency.example", true)]
    [InlineData("https://a.b.agency.example/reso", "*.agency.example", true)]
    [InlineData("https://agency.example/reso", "*.agency.example", false)]             // a wildcard is subdomains, not the bare domain
    [InlineData("https://evilagency.example/reso", "*.agency.example", false)]         // a lookalike that only ends in the same letters
    [InlineData("https://agency.example.evil.test/reso", "agency.example", false)]
    [InlineData("https://feed.agency.example/reso", "agency.example", false)]          // an exact pattern is not a wildcard
    [InlineData("https://10.0.0.5/reso", "agency.example", false)]
    [InlineData("not a url", "agency.example", false)]
    [InlineData("/relative/path", "agency.example", false)]
    [InlineData("", "agency.example", false)]
    public void ItMatchesExactHostsAndSubdomainsOnly(string address, string pattern, bool allowed) =>
        HostAllowList.Allows(address, [pattern]).ShouldBe(allowed);

    [Fact]
    public void AnEmptyListAllowsNothing() => HostAllowList.Allows("https://feed.agency.example/reso", []).ShouldBeFalse();

    [Fact]
    public void BlankPatternsAndTheBareWildcardAllowNothing() =>
        HostAllowList.Allows("https://feed.agency.example/reso", ["", "  ", "*.", "*"]).ShouldBeFalse();

    [Fact]
    public void AnyOfSeveralPatternsIsEnough() =>
        HostAllowList.Allows("https://feed.two.example/reso", ["feed.one.example", "*.two.example"]).ShouldBeTrue();
}
