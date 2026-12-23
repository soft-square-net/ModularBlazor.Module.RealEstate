using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Review;
using soft.square.net.WebApi.Modules.RealEstate.Web.Configurations;

namespace soft.square.net.WebApi.Modules.RealEstate.Web;

/// <summary>
/// The module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// This is the composition root (the Ardalis template's Program.cs): the runtime creates it, reads the manifest and
/// calls <see cref="ConfigureServices"/> on the module's own container; the endpoints are in
/// <see cref="RealEstateRoutes"/>, mapped under <c>/api/realestate</c>. Tenant data, schema "realestate".
/// </summary>
public sealed class RealEstateModule : IRuntimeModule
{
    public const string Id = "realestate";

    /// <summary>The manifest, also read by the workflow guards (<see cref="Review.ReviewWorkflowService"/>).</summary>
    public static ModuleManifest Declared { get; } = new(Id, "RealEstate", "0.1.0", Id)
    {
        Description = "Real estate listings for sale and rent, with price history and a lifecycle, aligned with the RESO Data Dictionary.",
        DefaultSettings = new Dictionary<string, string?> { ["RealEstate:MaxPageSize"] = "100", ["RealEstate:LeadRetentionMonths"] = "24", ["RealEstate:LeadsPerHour"] = "60", ["RealEstate:LeadForm"] = "false", ["RealEstate:LifecycleIntervalMinutes"] = "15", ["RealEstate:LeadPurgeIntervalHours"] = "6", ["RealEstate:ReviewRequired"] = "false", ["RealEstate:ResoRequestsPerMinute"] = "120", ["RealEstate:ResoRequireSignIn"] = "false" },
        Permissions = RealEstatePermissions.All,
        // Integration event patterns this module handles: the host binds the module's queue to them at install.
        Subscriptions = RealEstateEvents.Subscriptions,
        // Live topic kinds (realestate:listing:{id}) and the permission a browser needs to subscribe to one.
        LiveTopics = RealEstateEvents.LiveTopicKinds,
        // The domain "realestate": the review of a listing runs in a workflow (Elsa decides, the listing keeps its state).
        Workflows = ReviewWorkflow.Declaration
    };

    public ModuleManifest Manifest => Declared;

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
