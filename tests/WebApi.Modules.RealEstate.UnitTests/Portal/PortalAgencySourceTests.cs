using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Portal;

/// <summary>A protector that ties a value to its scope, as the real one does (so a copied ciphertext is useless elsewhere).</summary>
internal sealed class FakeSecretProtector : ISecretProtector
{
    public string Protect(SecretScope scope, string secret) => $"enc[{scope.Purpose}|{scope.TenantId}|{scope.Subject}]:{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(secret))}";

    public string Unprotect(SecretScope scope, string protectedValue) =>
        TryUnprotect(scope, protectedValue, out var secret) ? secret! : throw new System.Security.Cryptography.CryptographicException("wrong scope");

    public bool TryUnprotect(SecretScope scope, string protectedValue, out string? secret)
    {
        var prefix = $"enc[{scope.Purpose}|{scope.TenantId}|{scope.Subject}]:";
        if (protectedValue.StartsWith(prefix, StringComparison.Ordinal))
        {
            secret = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(protectedValue[prefix.Length..]));
            return true;
        }
        secret = null;
        return false;
    }
}

/// <summary>From a registry agency to the importer's settings: the allow-list, the secret and what is wrong are all decided here.</summary>
public sealed class PortalAgencySourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly string[] Allowed = ["feed.agency.example", "id.agency.example"];
    private readonly FakeSecretProtector _protector = new();

    private PortalAgency Agency(string tenant = "portal", string secret = "s3cret", string? baseUrl = null, string? token = "https://id.agency.example/token")
    {
        var agency = PortalAgency.Create(PortalAgencyRulesTests.Details(token: token) with { BaseUrl = baseUrl ?? "https://feed.agency.example/reso" }, Now);
        if (token is not null) agency.SetProtectedSecret(_protector.Protect(PortalAgencySource.ScopeOf(tenant, agency.Slug), secret), Now);
        return agency;
    }

    [Fact]
    public void AnAllowedAgencyBuildsSettingsWithItsSecretAndNeverAPrivateAddressOverride()
    {
        var options = PortalAgencySource.TryBuild(Agency(), "portal", _protector, Allowed, out var problem);

        problem.ShouldBeNull();
        options.ShouldNotBeNull();
        (options.ClientSecret, options.Tenant, options.ListAgentUserId, options.AllowPrivateAddresses).ShouldBe(("s3cret", "portal", "svc-portal", false));
        options.Interval.ShouldBe(TimeSpan.FromMinutes(60));
    }

    [Fact]
    public void AnAddressOffTheAllowListIsRefusedEvenWhenTheRestIsFine()
    {
        var options = PortalAgencySource.TryBuild(Agency(baseUrl: "https://elsewhere.example/reso"), "portal", _protector, Allowed, out var problem);

        options.ShouldBeNull();
        problem.ShouldContain("allowed hosts");
    }

    [Fact]
    public void ASignInAddressOffTheAllowListIsRefusedToo()
    {
        var options = PortalAgencySource.TryBuild(Agency(token: "https://login.elsewhere.example/token"), "portal", _protector, Allowed, out var problem);

        options.ShouldBeNull();
        problem.ShouldContain("sign-in address");
    }

    [Fact]
    public void ANoListMeansNoAgencyIsRead() =>
        PortalAgencySource.TryBuild(Agency(), "portal", _protector, [], out _).ShouldBeNull();

    [Fact]
    public void ASecretProtectedForAnotherTenantCannotBeRead()
    {
        var options = PortalAgencySource.TryBuild(Agency(tenant: "another-tenant"), "portal", _protector, Allowed, out var problem);

        options.ShouldBeNull();
        problem.ShouldContain("cannot be read");
    }

    [Fact]
    public void AnOpenFeedNeedsNoSecret()
    {
        var options = PortalAgencySource.TryBuild(Agency(token: null), "portal", _protector, Allowed, out var problem);

        problem.ShouldBeNull();
        options!.TokenUrl.ShouldBeNull();
    }

    [Fact]
    public void ASignInAddressWithoutASecretIsAProblem()
    {
        var agency = PortalAgency.Create(PortalAgencyRulesTests.Details(), Now);

        PortalAgencySource.ProblemOf(PortalAgencySource.ToOptions(agency, "portal", null), Allowed).ShouldContain("ClientSecret");
    }
}
