using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Reso;

/// <summary>
/// A read-only RESO Web API (an OData v4 subset), under <c>/reso</c>: the service document, <c>$metadata</c>, <c>Property</c> (with
/// <c>$filter $orderby $select $top $skip $count $expand=Media</c>) and <c>Property('key')</c>, and <c>Lookup</c> (the fixed enumerations). Only listings that are on the market, and
/// only the Data Dictionary fields in <see cref="ResoModel.Property"/>: the same facts the public pages show. It is not RESO-certified
/// (see the README for the subset). Anonymous for now; partner sign-in (OAuth 2 client credentials) comes in a later part.
/// </summary>
public static class ResoEndpoints
{
    private const string Json = "application/json;odata.metadata=minimal;charset=utf-8";

    public static void Map(IEndpointRouteBuilder reso)
    {
        reso.MapGet("/", (HttpContext http) =>
            {
                Prepare(http);
                var service = new JsonObject
                {
                    ["@odata.context"] = BaseUrl(http) + "/$metadata",
                    ["value"] = new JsonArray(
                        new JsonObject { ["name"] = "Property", ["kind"] = "EntitySet", ["url"] = "Property" },
                        new JsonObject { ["name"] = "Lookup", ["kind"] = "EntitySet", ["url"] = "Lookup" })
                };
                return TypedResults.Content(service.ToJsonString(), Json);
            })
            .AllowAnonymous().ExcludeFromDescription();

        reso.MapGet("/$metadata", (HttpContext http) =>
            {
                Prepare(http);
                return TypedResults.Content(ResoMetadata.Csdl(), "application/xml;charset=utf-8");
            })
            .AllowAnonymous().ExcludeFromDescription();

        reso.MapGet("/Property", async (HttpContext http, ISender sender, CancellationToken ct) =>
            {
                Prepare(http);
                var q = http.Request.Query;
                int? Number(string name) => int.TryParse(q[name], out var n) ? n : null;
                if (q.ContainsKey("$top") && Number("$top") is null) return Error(400, "$top must be a whole number.");
                if (q.ContainsKey("$skip") && Number("$skip") is null) return Error(400, "$skip must be a whole number.");
                var options = new ResoOptions(q["$filter"], q["$orderby"], q["$select"], q["$expand"], Number("$top"), Number("$skip"), string.Equals(q["$count"], "true", StringComparison.OrdinalIgnoreCase));
                var result = await sender.Send(new GetResoPropertiesQuery(options), ct);
                if (!result.IsSuccess) return Failed(result);

                var page = result.Value;
                var body = new JsonObject { ["@odata.context"] = BaseUrl(http) + "/$metadata#Property" };
                if (page.Count is { } count) body["@odata.count"] = count;
                if (page.NextSkip is { } skip) body["@odata.nextLink"] = NextLink(http, skip);
                body["value"] = new JsonArray([.. page.Items]);
                return TypedResults.Content(body.ToJsonString(), Json);
            })
            .AllowAnonymous().ExcludeFromDescription();

        reso.MapGet("/Lookup", (HttpContext http) =>
            {
                Prepare(http);
                var q = http.Request.Query;
                int? Number(string name) => int.TryParse(q[name], out var n) ? n : null;
                if (q.ContainsKey("$top") && Number("$top") is null) return Error(400, "$top must be a whole number.");
                if (q.ContainsKey("$skip") && Number("$skip") is null) return Error(400, "$skip must be a whole number.");
                var unsupported = q.Keys.FirstOrDefault(k => k.StartsWith('$') && k is not ("$filter" or "$top" or "$skip" or "$count"));
                if (unsupported is not null) return Error(400, $"Lookup does not support {unsupported}.");
                var (page, error) = ResoLookups.Query(q["$filter"], Number("$top"), Number("$skip"), string.Equals(q["$count"], "true", StringComparison.OrdinalIgnoreCase));
                if (page is null) return Error(400, error!);
                var body = new JsonObject { ["@odata.context"] = BaseUrl(http) + "/$metadata#Lookup" };
                if (page.Count is { } count) body["@odata.count"] = count;
                if (page.NextSkip is { } skip) body["@odata.nextLink"] = NextLinkFor(http, "Lookup", skip);
                body["value"] = new JsonArray([.. page.Items]);
                return TypedResults.Content(body.ToJsonString(), Json);
            })
            .AllowAnonymous().ExcludeFromDescription();

        reso.MapGet("/Property({key})", async (HttpContext http, string key, ISender sender, CancellationToken ct) =>
            {
                Prepare(http);
                if (!Guid.TryParse(key.Trim('\''), out var listingKey)) return Error(404, "There is no such Property.");
                var result = await sender.Send(new GetResoPropertyQuery(listingKey, http.Request.Query["$select"], http.Request.Query["$expand"]), ct);
                if (!result.IsSuccess) return Failed(result);
                var record = new JsonObject { ["@odata.context"] = BaseUrl(http) + "/$metadata#Property/$entity" };
                foreach (var (name, value) in result.Value.ToList()) { result.Value.Remove(name); record[name] = value; }
                return TypedResults.Content(record.ToJsonString(), Json);
            })
            .AllowAnonymous().ExcludeFromDescription();
    }

    private static void Prepare(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["OData-Version"] = "4.0";
    }

    /// <summary>The address of the service root (<c>…/api/realestate/reso</c>), as the caller reached it.</summary>
    private static string BaseUrl(HttpContext http)
    {
        var path = http.Request.Path.Value ?? "";
        var at = path.IndexOf("/reso", StringComparison.OrdinalIgnoreCase);
        var root = at >= 0 ? path[..(at + "/reso".Length)] : path;
        return $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}{root}";
    }

    private static string NextLink(HttpContext http, int skip) => NextLinkFor(http, "Property", skip);

    private static string NextLinkFor(HttpContext http, string set, int skip)
    {
        var parts = http.Request.Query.Where(p => p.Key != "$skip").Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value.ToString())}").Append($"$skip={skip}");
        return $"{BaseUrl(http)}/{set}?{string.Join('&', parts)}";
    }

    private static Microsoft.AspNetCore.Http.IResult Error(int status, string message) =>
        TypedResults.Content(new JsonObject { ["error"] = new JsonObject { ["code"] = status.ToString(), ["message"] = message } }.ToJsonString(), Json, statusCode: status);

    private static Microsoft.AspNetCore.Http.IResult Failed(Ardalis.Result.IResult result) =>
        result.Status switch
        {
            Ardalis.Result.ResultStatus.Invalid => Error(400, string.Join("; ", result.ValidationErrors.Select(e => e.ErrorMessage))),
            Ardalis.Result.ResultStatus.NotFound => Error(404, "There is no such Property."),
            _ => Error(500, "The request could not be answered.")
        };
}
