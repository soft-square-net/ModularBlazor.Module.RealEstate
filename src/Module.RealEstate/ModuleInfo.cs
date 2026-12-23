using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// Open to every signed-in user: what each one may do is decided by the API (realestate.* permissions in the user's
// tenant), and the page shows its answer. The API is tenant-bound, so sign in to a tenant to use it.
[assembly: ClientModule(Name = "RealEstate", Layout = "default", RoutePrefixes = new[] { "realestate" },
    Dependencies = new[] { "WebApi.Modules.RealEstate.Client" }, Styles = new[] { "realestate.css" })]

// Its entry in the main menu, with an icon (a Lucide name the shell's sprite carries). The title is English; i18n/ar.json
// translates it.
[assembly: MenuLink("realestate", "RealEstate", "realestate", Icon = "notebook-pen", Order = 50)]
[assembly: MenuLink("realestate-locations", "Locations", "realestate/locations", Icon = "map-pin", Order = 51)]
[assembly: MenuLink("realestate-leads", "Leads", "realestate/leads", Icon = "inbox", Order = 52)]
[assembly: MenuLink("realestate-my-leads", "My leads", "realestate/my-leads", Icon = "user-check", Order = 52)]
[assembly: MenuLink("realestate-import", "Import sources", "realestate/import", Icon = "download", Order = 54)]
[assembly: MenuLink("realestate-portal", "Portal agencies", "realestate/portal", Icon = "store", Order = 55)]
[assembly: MenuLink("realestate-duplicates", "Possible duplicates", "realestate/portal/duplicates", Icon = "copy", Order = 56)]
[assembly: MenuLink("realestate-agent", "My public profile", "realestate/agent", Icon = "user-check", Order = 53)]

// A pane in the Content Designer's studio, beside the open post's design (as Module.Search's "Related" and Module.Ai's
// assistant): it reads the studio's session through IStudioHandles and acts on the design through it, without
// referencing Module.ContentDesigner. The studio lists it from the catalog (for users with realestate.read) before this
// module is downloaded. Remove it, and Panels/StudioPanel.razor, if the module has nothing to add to the studio.
[assembly: DockPanel("studio", "RealEstate", typeof(soft.square.net.Module.RealEstate.Panels.StudioPanel), ForStudio = "contentdesigner",
    ForContext = new[] { "content.post" }, Area = "right", Icon = "notebook-pen", Order = 90, Permissions = new[] { "realestate.read" })]
