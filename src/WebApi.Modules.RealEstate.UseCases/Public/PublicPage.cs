namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

/// <summary>An address inside the module's folder on the site (<c>/12</c>).</summary>
public sealed record PublicLink(string Name, string Path);

/// <summary>
/// A page for Module.Site's "module pages" contract (<c>Site:ModulePages:*</c>): the site draws the frame, head and
/// JSON-LD around <see cref="Html"/>. Addresses in it (<see cref="Canonical"/>, <see cref="Previous"/>, <see cref="Next"/>,
/// breadcrumbs) are relative to the module's folder.
/// </summary>
public sealed record PublicPage(string Title, string? Description, string Html, string? Canonical, string? Previous, string? Next, bool NoIndex,
    IReadOnlyList<PublicLink> Breadcrumbs, IReadOnlyList<IReadOnlyDictionary<string, object?>> JsonLd, int Status = 200);
