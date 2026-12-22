namespace soft.square.net.WebApi.Modules.RealEstate.UseCases;

/// <summary>
/// The module's permissions, named <c>&lt;module&gt;.&lt;action&gt;</c>. Declare every permission the module uses (the
/// manifest lists <see cref="All"/>); activation fails on an undeclared one. Admins grant them per tenant.
/// </summary>
public static class RealEstatePermissions
{
    public const string Read = "realestate.read";
    public const string Write = "realestate.write";
    public const string Publish = "realestate.publish";
    public const string Leads = "realestate.leads";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Read, "Read and search listings."),
        new(Write, "Create, edit and delete listings, and change their status (except publishing)."),
        new(Publish, "Put a listing on the public site: make it Active or Coming Soon."),
        new(Leads, "Read, follow up, export and delete the visitors' enquiries (personal data) of the agency.")
    ];
}
