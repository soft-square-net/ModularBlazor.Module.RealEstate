using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Reso;

/// <summary>
/// A read-only RESO Web API (an OData v4 subset), under <c>/reso</c>: the service document, <c>$metadata</c>, <c>Property</c> (with
/// <c>$filter $orderby $select $top $skip $count $expand=Media</c>) and <c>Property('key')</c>, and <c>Lookup</c> (the fixed enumerations). Only listings that are on the market, and
/// only the Data Dictionary fields in <see cref="ResoModel.Property"/>: the same facts the public pages show. It is not RESO-certified
/// (see the README for the subset). Anonymous for now; partner sign-in (OAuth 2 client credentials) is optional: with <c>RealEstate:ResoRequireSignIn</c> a caller needs <c>realestate.reso</c>. Every request counts against a per-client
/// allowance (<c>RealEstate:ResoRequestsPerMinute</c>), and <c>POST $batch</c> runs up to ten GET requests in one call (the OData JSON batch format).
/// </summary>
public static class ResoEndpoints
{
    private const string Json = "application/json;odata.metadata=minimal;charset=utf-8";
    private const string Xml = "application/xml;charset=utf-8";

    /// <summary>The most requests one <c>$batch</c> may hold.</summary>
    public const int MaxBatchRequests = 10;

    private const int MaxBatchBytes = 64 * 1024;

    /// <summary>One answer: the status, the content type and the body text (JSON or the CSDL document).</summary>
    public sealed record ResoReply(int Status, string ContentType, string Body);

    public static void Map(IEndpointRouteBuilder reso)
    {
        var group = (reso as RouteGroupBuilder) ?? throw new ArgumentException("The RESO routes are mapped on a route group.", nameof(reso));
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            if (await GateAsync(http, context.HttpContext.RequestAborted) is { } denied) return denied;
            if (Limit(http, 1) is { } refused) return refused;
            return await next(context);
        });

        reso.MapGet("/", (HttpContext http, ISender sender, CancellationToken ct) => ServeAsync(http, "", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/$metadata", (HttpContext http, ISender sender, CancellationToken ct) => ServeAsync(http, "$metadata", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/Property", (HttpContext http, ISender sender, CancellationToken ct) => ServeAsync(http, "Property", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/Lookup", (HttpContext http, ISender sender, CancellationToken ct) => ServeAsync(http, "Lookup", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/Member", (HttpContext http, ISender sender, CancellationToken ct) => ServeAsync(http, "Member", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/Office", (HttpContext http, ISender sender, CancellationToken ct) => ServeAsync(http, "Office", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/Member({key})", (HttpContext http, string key, ISender sender, CancellationToken ct) => ServeAsync(http, $"Member({key})", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/Office({key})", (HttpContext http, string key, ISender sender, CancellationToken ct) => ServeAsync(http, $"Office({key})", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/OpenHouse", (HttpContext http, ISender sender, CancellationToken ct) => ServeAsync(http, "OpenHouse", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/OpenHouse({key})", (HttpContext http, string key, ISender sender, CancellationToken ct) => ServeAsync(http, $"OpenHouse({key})", sender, ct)).AllowAnonymous().ExcludeFromDescription();
        reso.MapGet("/Property({key})", (HttpContext http, string key, ISender sender, CancellationToken ct) => ServeAsync(http, $"Property({key})", sender, ct)).AllowAnonymous().ExcludeFromDescription();

        reso.MapPost("/$batch", async (HttpContext http, ISender sender, CancellationToken ct) =>
            {
                Prepare(http);
                JsonNode? document;
                try
                {
                    if (http.Request.ContentLength > MaxBatchBytes) return Error(413, $"A batch is at most {MaxBatchBytes / 1024} KB.");
                    document = await JsonNode.ParseAsync(http.Request.Body, cancellationToken: ct);
                }
                catch (JsonException) { return Error(400, "The batch is not valid JSON."); }
                if (document?["requests"] is not JsonArray requests || requests.Count == 0)
                    return Error(400, "A batch is {\"requests\": [{\"id\": \"1\", \"method\": \"GET\", \"url\": \"Property?$top=1\"}]}.");
                if (requests.Count > MaxBatchRequests) return Error(400, $"A batch holds at most {MaxBatchRequests} requests.");
                if (Limit(http, requests.Count - 1) is { } refused) return refused; // one was counted on the way in

                var root = BaseUrl(http);
                var responses = new JsonArray();
                foreach (var item in requests)
                {
                    var id = item?["id"]?.GetValue<string>();
                    var reply = await RunOneAsync(item, root, sender, ct);
                    var answer = new JsonObject { ["id"] = id, ["status"] = reply.Status, ["headers"] = new JsonObject { ["Content-Type"] = reply.ContentType } };
                    answer["body"] = reply.ContentType == Json && JsonNode.Parse(reply.Body) is { } parsed ? parsed : JsonValue.Create(reply.Body);
                    responses.Add(answer);
                }
                return TypedResults.Content(new JsonObject { ["responses"] = responses }.ToJsonString(), Json);
            })
            .AllowAnonymous().ExcludeFromDescription();
    }

    private static async Task<Microsoft.AspNetCore.Http.IResult> ServeAsync(HttpContext http, string path, ISender sender, CancellationToken ct)
    {
        Prepare(http);
        var reply = await GetAsync(path, http.Request.Query, BaseUrl(http), sender, ct);
        return TypedResults.Content(reply.Body, reply.ContentType, statusCode: reply.Status);
    }

    private static async Task<ResoReply> RunOneAsync(JsonNode? item, string root, ISender sender, CancellationToken ct)
    {
        var method = item?["method"]?.GetValue<string>();
        var url = item?["url"]?.GetValue<string>();
        if (item?["id"]?.GetValue<string>() is not { Length: > 0 }) return ErrorReply(400, "Every request of a batch has an id.");
        if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)) return ErrorReply(405, "A batch holds GET requests only.");
        if (string.IsNullOrWhiteSpace(url) || url.Contains("://") || url.StartsWith('/') || url.Contains("..")) return ErrorReply(400, "The url of a batch request is relative to the service root, like Property?$top=1.");
        var at = url.IndexOf('?');
        var path = Uri.UnescapeDataString(at < 0 ? url : url[..at]);
        if (path.StartsWith("$batch", StringComparison.OrdinalIgnoreCase)) return ErrorReply(400, "A batch cannot hold a batch.");
        var query = new QueryCollection(QueryHelpers.ParseQuery(at < 0 ? "" : url[(at + 1)..]));
        return await GetAsync(path, query, root, sender, ct);
    }

    /// <summary>Answers one GET of the service: <paramref name="path"/> is relative to the root (empty, <c>$metadata</c>, <c>Property</c>, <c>Lookup</c>, <c>Property('key')</c>).</summary>
    public static async Task<ResoReply> GetAsync(string path, IQueryCollection q, string root, ISender sender, CancellationToken ct)
    {
        int? Number(string name) => int.TryParse(q[name], out var n) ? n : null;
        bool Counted() => string.Equals(q["$count"], "true", StringComparison.OrdinalIgnoreCase);
        ResoReply Ok(JsonObject body) => new(200, Json, body.ToJsonString());

        if (path.Length == 0)
            return Ok(new JsonObject
            {
                ["@odata.context"] = root + "/$metadata",
                ["value"] = new JsonArray(
                    new JsonObject { ["name"] = "Property", ["kind"] = "EntitySet", ["url"] = "Property" },
                    new JsonObject { ["name"] = "Lookup", ["kind"] = "EntitySet", ["url"] = "Lookup" },
                    new JsonObject { ["name"] = "Member", ["kind"] = "EntitySet", ["url"] = "Member" },
                    new JsonObject { ["name"] = "Office", ["kind"] = "EntitySet", ["url"] = "Office" },
                    new JsonObject { ["name"] = "OpenHouse", ["kind"] = "EntitySet", ["url"] = "OpenHouse" })
            });

        if (path == "$metadata") return new(200, Xml, ResoMetadata.Csdl());

        if (path == "Property")
        {
            if (q.ContainsKey("$top") && Number("$top") is null) return ErrorReply(400, "$top must be a whole number.");
            if (q.ContainsKey("$skip") && Number("$skip") is null) return ErrorReply(400, "$skip must be a whole number.");
            var options = new ResoOptions(q["$filter"], q["$orderby"], q["$select"], q["$expand"], Number("$top"), Number("$skip"), Counted());
            var result = await sender.Send(new GetResoPropertiesQuery(options), ct);
            if (!result.IsSuccess) return Failed(result);
            var page = result.Value;
            var body = new JsonObject { ["@odata.context"] = root + "/$metadata#Property" };
            if (page.Count is { } count) body["@odata.count"] = count;
            if (page.NextSkip is { } skip) body["@odata.nextLink"] = NextLink(root, "Property", q, skip);
            body["value"] = new JsonArray([.. page.Items]);
            return Ok(body);
        }

        if (path == "Lookup")
        {
            if (q.ContainsKey("$top") && Number("$top") is null) return ErrorReply(400, "$top must be a whole number.");
            if (q.ContainsKey("$skip") && Number("$skip") is null) return ErrorReply(400, "$skip must be a whole number.");
            var unsupported = q.Keys.FirstOrDefault(k => k.StartsWith('$') && k is not ("$filter" or "$top" or "$skip" or "$count"));
            if (unsupported is not null) return ErrorReply(400, $"Lookup does not support {unsupported}.");
            var (page, error) = ResoLookups.Query(q["$filter"], Number("$top"), Number("$skip"), Counted());
            if (page is null) return ErrorReply(400, error!);
            var body = new JsonObject { ["@odata.context"] = root + "/$metadata#Lookup" };
            if (page.Count is { } count) body["@odata.count"] = count;
            if (page.NextSkip is { } skip) body["@odata.nextLink"] = NextLink(root, "Lookup", q, skip);
            body["value"] = new JsonArray([.. page.Items]);
            return Ok(body);
        }

        if (path is "Member" or "Office" or "OpenHouse")
        {
            if (q.ContainsKey("$top") && Number("$top") is null) return ErrorReply(400, "$top must be a whole number.");
            if (q.ContainsKey("$skip") && Number("$skip") is null) return ErrorReply(400, "$skip must be a whole number.");
            var unsupported = q.Keys.FirstOrDefault(k => k.StartsWith('$') && k is not ("$top" or "$skip" or "$count"));
            if (unsupported is not null) return ErrorReply(400, $"{path} does not support {unsupported}.");
            var result = path switch
            {
                "Member" => await sender.Send(new GetResoMembersQuery(Number("$top"), Number("$skip"), Counted()), ct),
                "Office" => await sender.Send(new GetResoOfficesQuery(Number("$top"), Number("$skip"), Counted()), ct),
                _ => await sender.Send(new GetResoOpenHousesQuery(Number("$top"), Number("$skip"), Counted()), ct)
            };
            if (!result.IsSuccess) return Failed(result);
            var page = result.Value;
            var body = new JsonObject { ["@odata.context"] = $"{root}/$metadata#{path}" };
            if (page.Count is { } count) body["@odata.count"] = count;
            if (page.NextSkip is { } skip) body["@odata.nextLink"] = NextLink(root, path, q, skip);
            body["value"] = new JsonArray([.. page.Items]);
            return Ok(body);
        }

        if ((path.StartsWith("Member(", StringComparison.Ordinal) || path.StartsWith("Office(", StringComparison.Ordinal) || path.StartsWith("OpenHouse(", StringComparison.Ordinal)) && path.EndsWith(')'))
        {
            var set = path[..path.IndexOf('(')];
            var text = path[(set.Length + 1)..^1].Trim('\'');
            Ardalis.Result.Result<JsonObject> result;
            if (q.Keys.Any(k => k.StartsWith('$'))) return ErrorReply(400, $"{set}('key') takes no system query options.");
            if (set == "Member")
            {
                if (!Guid.TryParse(text, out var memberKey)) return ErrorReply(404, "There is no such Member.");
                result = await sender.Send(new GetResoMemberQuery(memberKey), ct);
            }
            else if (set == "OpenHouse")
            {
                if (!Guid.TryParse(text, out var houseKey)) return ErrorReply(404, "There is no such OpenHouse.");
                result = await sender.Send(new GetResoOpenHouseQuery(houseKey), ct);
            }
            else result = await sender.Send(new GetResoOfficeQuery(text), ct);
            if (!result.IsSuccess) return Failed(result);
            var record = new JsonObject { ["@odata.context"] = $"{root}/$metadata#{set}/$entity" };
            foreach (var (name, value) in result.Value.ToList()) { result.Value.Remove(name); record[name] = value; }
            return Ok(record);
        }

        if (path.StartsWith("Property(", StringComparison.Ordinal) && path.EndsWith(')'))
        {
            if (!Guid.TryParse(path["Property(".Length..^1].Trim('\''), out var listingKey)) return ErrorReply(404, "There is no such Property.");
            var result = await sender.Send(new GetResoPropertyQuery(listingKey, q["$select"], q["$expand"]), ct);
            if (!result.IsSuccess) return Failed(result);
            var record = new JsonObject { ["@odata.context"] = root + "/$metadata#Property/$entity" };
            foreach (var (name, value) in result.Value.ToList()) { result.Value.Remove(name); record[name] = value; }
            return Ok(record);
        }

        return ErrorReply(404, "There is no such resource.");
    }

    /// <summary>
    /// With <c>RealEstate:ResoRequireSignIn</c> on: 401 (with <c>WWW-Authenticate: Bearer</c>) for an anonymous caller and 403 for one without
    /// <see cref="RealEstatePermissions.Reso"/>; a caller who passes is counted by their own id, not their address. Null when the request may go on.
    /// </summary>
    private static async Task<Microsoft.AspNetCore.Http.IResult?> GateAsync(HttpContext http, CancellationToken ct)
    {
        if (http.RequestServices.GetService<IOptions<RealEstateOptions>>()?.Value.ResoRequireSignIn != true) return null;
        Prepare(http);
        var access = http.RequestServices.GetService<IAccessScopes>();
        if (access?.UserId is not { Length: > 0 } caller)
        {
            http.Response.Headers.WWWAuthenticate = "Bearer";
            return Error(401, "Sign in with a partner client (OAuth 2 client credentials) to read this feed.");
        }
        if (!await access.HasPermissionAsync(RealEstatePermissions.Reso, ct)) return Error(403, "This client may not read the feed.");
        http.Items["reso.client"] = "client:" + caller;
        return null;
    }

    /// <summary>Takes <paramref name="cost"/> from the caller's allowance; a 429 answer when it is used up, else null.</summary>
    private static Microsoft.AspNetCore.Http.IResult? Limit(HttpContext http, int cost)
    {
        if (cost <= 0) return null;
        var limiter = http.RequestServices.GetService<ResoRateLimiter>();
        var limit = http.RequestServices.GetService<IOptions<RealEstateOptions>>()?.Value.ResoRequestsPerMinute ?? 0;
        if (limiter is null) return null;
        var client = http.Items["reso.client"] as string ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (limiter.TryTake(client, cost, limit, out var wait)) return null;
        http.Response.Headers.RetryAfter = wait.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Prepare(http);
        return Error(429, $"Too many requests: at most {limit} a minute. Try again in {wait} seconds.");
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

    private static string NextLink(string root, string set, IQueryCollection query, int skip)
    {
        var parts = query.Where(p => p.Key != "$skip").Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value.ToString())}").Append($"$skip={skip}");
        return $"{root}/{set}?{string.Join('&', parts)}";
    }

    private static ResoReply ErrorReply(int status, string message) =>
        new(status, Json, new JsonObject { ["error"] = new JsonObject { ["code"] = status.ToString(), ["message"] = message } }.ToJsonString());

    private static Microsoft.AspNetCore.Http.IResult Error(int status, string message)
    {
        var reply = ErrorReply(status, message);
        return TypedResults.Content(reply.Body, reply.ContentType, statusCode: status);
    }

    private static ResoReply Failed(Ardalis.Result.IResult result) =>
        result.Status switch
        {
            Ardalis.Result.ResultStatus.Invalid => ErrorReply(400, string.Join("; ", result.ValidationErrors.Select(e => e.ErrorMessage))),
            Ardalis.Result.ResultStatus.NotFound => ErrorReply(404, "There is no such record."),
            _ => ErrorReply(500, "The request could not be answered.")
        };
}
