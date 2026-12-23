using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.Web.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.WorkflowTests;

/// <summary>
/// The partner sign-in over the host's own authentication set-up: JWT bearer as the default scheme, <c>UseAuthentication</c> before authorization and a
/// fallback policy that needs a signed-in caller, as in <c>AddPlatformSecurity</c>. The routes are marked anonymous, so what is tested is that a bearer
/// token still fills in the caller there, with real signed tokens shaped like a client-credentials token (a <c>sub</c>, no <c>tenant</c>).
/// Only the rights check is a stand-in (grants are the host's EF store).
/// </summary>
public sealed class ResoPartnerTokenTests : IAsyncDisposable
{
    // A throw-away key for these tests only; it signs nothing real.
    private static readonly SymmetricSecurityKey Key = new(Encoding.UTF8.GetBytes("test-only-key-for-partner-token-tests-0123456789"));
    private WebApplication? _app;

    private sealed class FakeAccess(IHttpContextAccessor http, HashSet<string> allowed) : IAccessScopes
    {
        public string? UserId => http.HttpContext?.User is { Identity.IsAuthenticated: true } u ? u.FindFirst("sub")?.Value : null;
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(UserId is { } id && allowed.Contains($"{id}:{permission}"));
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => HasPermissionAsync(permission, ct);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(false);
    }

    private async Task<HttpClient> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false; // as the host does: keep "sub" as issued
            o.TokenValidationParameters = new TokenValidationParameters
            {
                IssuerSigningKey = Key, ValidIssuer = "test-identity", ValidAudience = "modular-webapi", ClockSkew = TimeSpan.Zero
            };
        });
        builder.Services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ResoRateLimiter>();
        builder.Services.AddSingleton(Substitute.For<Mediator.ISender>());
        builder.Services.AddSingleton(Options.Create(new RealEstateOptions { ResoRequestsPerMinute = 100, ResoRequireSignIn = true }));
        builder.Services.AddScoped<IAccessScopes>(sp => new FakeAccess(sp.GetRequiredService<IHttpContextAccessor>(), ["partner-1:" + RealEstatePermissions.Reso]));
        _app = builder.Build();
        _app.UseRouting();
        _app.UseAuthentication();
        _app.UseAuthorization();
        ResoEndpoints.Map(_app.MapGroup("/reso"));
        await _app.StartAsync();
        return _app.GetTestClient();
    }

    private static string Token(string sub, TimeSpan? lifetime = null)
    {
        var now = DateTime.UtcNow;
        var jwt = new JwtSecurityToken("test-identity", "modular-webapi", [new Claim("sub", sub), new Claim("client_id", sub)],
            now.AddMinutes(-1), now.Add(lifetime ?? TimeSpan.FromMinutes(5)), new SigningCredentials(Key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    private static HttpRequestMessage Get(string path, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    [Fact]
    public async Task APartnerTokenWithTheRightIsAcceptedOnTheAnonymousMarkedRoutes()
    {
        var client = await StartAsync();

        (await client.SendAsync(Get("/reso/Lookup", Token("partner-1")))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ASignedInClientWithoutTheRightGets403AndNoTokenGets401()
    {
        var client = await StartAsync();

        (await client.SendAsync(Get("/reso/Lookup", Token("partner-2")))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.SendAsync(Get("/reso/Lookup", null))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ABadOrExpiredTokenIsTreatedAsAnonymousNotAsAServerError()
    {
        var client = await StartAsync();
        var expired = Token("partner-1", TimeSpan.FromSeconds(-30));

        (await client.SendAsync(Get("/reso/Lookup", expired))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.SendAsync(Get("/reso/Lookup", "not-a-token"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
    }
}
