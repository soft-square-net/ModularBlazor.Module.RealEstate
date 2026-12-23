using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using soft.square.net.WebApi.Modules.RealEstate.Web.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.IntegrationTests;

/// <summary>The OData addresses (<c>$metadata</c>, <c>Property('key')</c>) really bind to the endpoints ASP.NET routing builds.</summary>
public sealed class ResoRoutesTests
{
    private static List<RouteEndpoint> Endpoints()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(Substitute.For<Mediator.ISender>()); // the real host registers it; the route only needs it to be a service
        var app = builder.Build();
        ResoEndpoints.Map(app.MapGroup("/reso"));
        return [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()];
    }

    private static RouteValueDictionary? Match(IEnumerable<RouteEndpoint> endpoints, string path)
    {
        foreach (var e in endpoints)
        {
            var values = new RouteValueDictionary();
            if (new TemplateMatcher(TemplateParser.Parse(e.RoutePattern.RawText!), new RouteValueDictionary()).TryMatch(path, values)) return values;
        }
        return null;
    }

    [Fact]
    public void TheServiceMetadataCollectionAndOneRecordAreAddressedTheODataWay()
    {
        var endpoints = Endpoints();
        var key = Guid.NewGuid();

        Match(endpoints, "/reso").ShouldNotBeNull();
        Match(endpoints, "/reso/$metadata").ShouldNotBeNull();
        Match(endpoints, "/reso/Property").ShouldNotBeNull();
        Match(endpoints, $"/reso/Property('{key}')")!["key"].ShouldBe($"'{key}'");
        Match(endpoints, "/reso/Lookup").ShouldNotBeNull();
        Match(endpoints, "/reso/Owner").ShouldBeNull();
        Match(endpoints, "/reso/Member").ShouldNotBeNull();
        Match(endpoints, "/reso/Office").ShouldNotBeNull();
        Match(endpoints, "/reso/Office('0123')").ShouldNotBeNull();
        Match(endpoints, "/reso/Agent").ShouldBeNull();
        Match(endpoints, "/reso/$batch").ShouldNotBeNull();
        endpoints.Count.ShouldBe(10);
        endpoints.ShouldAllBe(e => e.Metadata.Any(m => m is Microsoft.AspNetCore.Authorization.IAllowAnonymous));
    }
}
