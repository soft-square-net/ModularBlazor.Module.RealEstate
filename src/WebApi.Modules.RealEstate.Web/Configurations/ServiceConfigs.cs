using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.RealEstate.Infrastructure;
using soft.square.net.WebApi.Modules.RealEstate.UseCases;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Events;

namespace soft.square.net.WebApi.Modules.RealEstate.Web.Configurations;

public static class ServiceConfigs
{
    /// <summary>
    /// Everything the module registers, in the module's own container (never the host's): settings, data access, any
    /// services the use cases share, and the mediator with every handler.
    /// </summary>
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<RealEstateOptions>(settings.GetSection("RealEstate"));
        services.AddInfrastructureServices();

        // Services shared by several use cases go here (AddScoped<...>()); Mediator handlers need no registration.

        // The review workflow: the platform's guards as they are, and the module's side of the contract.
        services.AddSingleton<soft.square.net.WebApi.Modules.RealEstate.Web.Reso.ResoRateLimiter>();
        services.AddScoped<soft.square.net.WebApi.Contracts.Workflows.WorkflowCommandGuard>();
        services.AddScoped<soft.square.net.WebApi.Contracts.Workflows.WorkflowEventGuard>();
        services.AddScoped<soft.square.net.WebApi.Contracts.Workflows.WorkflowApproversGuard>();
        services.AddScoped<soft.square.net.WebApi.Modules.RealEstate.Web.Review.ListingWorkflowRecords>();
        services.AddScoped<soft.square.net.WebApi.Modules.RealEstate.Web.Review.ReviewWorkflowService>();
        services.AddScoped<soft.square.net.WebApi.Modules.RealEstate.UseCases.Review.IReviewAnnouncer, soft.square.net.WebApi.Modules.RealEstate.Web.Review.ReviewAnnouncer>();

        // Integration event handlers, by event type pattern; the same patterns are the manifest's Subscriptions.
        services.AddIntegrationHandler<ListingChangedLiveHandler>(RealEstateEvents.AnyListingEvent);

        // A moved Organization unit: the listings under it follow (their stored unit paths are rebased).
        services.AddIntegrationHandler<soft.square.net.WebApi.Modules.RealEstate.UseCases.Units.OrgUnitMovedHandler>(soft.square.net.WebApi.Modules.RealEstate.UseCases.Units.OrgUnitMovedHandler.Type);

        // The retention job: deletes enquiries past their retention time, for every active tenant (the runtime starts it with the module).
        services.AddHostedService<soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads.LeadRetentionJob>();
        services.AddScoped<soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads.LeadUnitBackfill>();
        services.AddScoped<soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads.LeadMail>();
        services.AddHostedService<soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads.LeadUnitBackfillJob>();

        services.AddHostedService<soft.square.net.WebApi.Modules.RealEstate.UseCases.Listings.Lifecycle.ListingLifecycleJob>();

        // The importer: sources come from the host's configuration (RealEstate:Import), never from a page.
        services.Configure<soft.square.net.WebApi.Modules.RealEstate.UseCases.Import.ImportOptions>(settings.GetSection("RealEstate:Import"));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<soft.square.net.WebApi.Modules.RealEstate.UseCases.Import.IResoSourceFactory, soft.square.net.WebApi.Modules.RealEstate.UseCases.Import.ResoSourceFactory>();
        services.AddSingleton<soft.square.net.WebApi.Modules.RealEstate.UseCases.Import.IPictureFetcher, soft.square.net.WebApi.Modules.RealEstate.UseCases.Import.HttpPictureFetcher>();
        services.AddScoped<soft.square.net.WebApi.Modules.RealEstate.UseCases.Import.PictureCopier>(); // IFileIngest is the host's, and optional
        services.AddScoped<soft.square.net.WebApi.Modules.RealEstate.UseCases.Import.ImportRunner>();
        services.AddHostedService<soft.square.net.WebApi.Modules.RealEstate.UseCases.Import.ImportJob>();
        services.AddSingleton<soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads.ILeadSink, soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads.HttpLeadSink>();
        services.AddScoped<soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads.LeadForwarder>();
        services.AddHostedService<soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads.LeadForwardJob>();

        services.AddMediatorSourceGen();
        return services;
    }
}
