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

    /// <summary>Hand a lead to another user (or take it back). Following up and taking an unassigned lead need only <see cref="Leads"/>.</summary>
    public const string LeadsAssign = "realestate.leads.assign";

    /// <summary>See the RESO import sources of the tenant and how their last runs went (no secrets, no data of the listings).</summary>
    public const string Import = "realestate.import";

    /// <summary>Manage the agencies the portal reads listings from: add, test, switch on and off, delete. For the portal's staff.</summary>
    public const string Portal = "realestate.portal";

    /// <summary>Read the RESO Web API when <c>RealEstate:ResoRequireSignIn</c> is on. For a partner's service client; it reads only what the public pages show.</summary>
    public const string Reso = "realestate.reso";

    /// <summary>Decide the review of a listing of the unit (approve, return, reject). Granted per Organization unit.</summary>
    public const string Review = "realestate.listing.review";

    /// <summary>For the workflow identity of the domain <c>realestate</c> only: confirm this module's events and send it commands.</summary>
    public const string WorkflowCommand = "realestate.workflow.command";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Read, "Read and search listings."),
        new(Write, "Create, edit and delete listings, and change their status (except publishing)."),
        new(Publish, "Put a listing on the public site: make it Active or Coming Soon."),
        new(Leads, "Read, follow up, export and delete the visitors' enquiries (personal data) of the agency."),
        new(LeadsAssign, "Assign a visitor's enquiry to another user of the agency, or take it back."),
        new(Import, "See the import sources (RESO feeds the tenant reads) and how their last runs went."),
        new(Portal, "Manage the agencies of the portal: add, test, switch on and off (taking their listings down), and delete them."),
        new(Reso, "Read the RESO feed (Property, Member, Office, OpenHouse, Lookup) when the tenant requires partners to sign in. Give it to a partner's service client."),
        new(Review, "Decide the review of listings: approve, return or reject. Grant it on the agency's unit."),
        new(WorkflowCommand, "For the real estate workflow identity only: confirm listing events and send workflow commands.") { BlockedWhileActing = true }
    ];
}
