using Carter;
using Listings = soft.square.net.WebApi.Modules.RealEstate.Web.Listings;
using Public = soft.square.net.WebApi.Modules.RealEstate.Web.Public;
using Leads = soft.square.net.WebApi.Modules.RealEstate.Web.Leads;
using Locations = soft.square.net.WebApi.Modules.RealEstate.Web.Locations;
using Agents = soft.square.net.WebApi.Modules.RealEstate.Web.Agents;
using Import = soft.square.net.WebApi.Modules.RealEstate.Web.Import;
using Portal = soft.square.net.WebApi.Modules.RealEstate.Web.Portal;

namespace soft.square.net.WebApi.Modules.RealEstate.Web;

/// <summary>
/// The module's route table, and its only Carter module (the runtime maps the Carter modules of the entry assembly,
/// under <c>/api/realestate</c>). Every endpoint is listed here once, in the order of the OpenAPI document. A new
/// endpoint: add its file under the resource folder, then one line here.
/// </summary>
public sealed class RealEstateRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Problem details for domain rules and lost races, on the module's own group (module code, unloads with it).
        var listings = app.MapGroup("/listings").WithTags("Listings").AddEndpointFilter<RealEstateProblemsFilter>();

        Listings.List.Map(listings);
        Listings.GetById.Map(listings);
        Listings.Create.Map(listings);
        Listings.Edit.Map(listings);
        Listings.SetMedia.Map(listings);
        Listings.ChangeStatus.Map(listings);
        Listings.Publish.Map(listings);
        Listings.SubmitForReview.Map(listings);
        Listings.WithdrawFromReview.Map(listings);
        Listings.Promotion.Map(listings);
        Listings.SetUnit.Map(listings);
        Listings.ListOpenHouses.Map(listings);
        Listings.AddOpenHouse.Map(listings);
        Listings.DeleteOpenHouse.Map(listings);
        Listings.Delete.Map(listings);

        var leads = app.MapGroup("/leads").WithTags("Leads").AddEndpointFilter<RealEstateProblemsFilter>();

        Leads.List.Map(leads);
        Leads.Export.Map(leads);
        Leads.Mine.Map(leads);
        Leads.GetById.Map(leads);
        Leads.Follow.Map(leads);
        Leads.Assign.Map(leads);
        Leads.Take.Map(leads);
        Leads.RetryForward.Map(leads);
        Leads.Delete.Map(leads);
        Leads.Purge.Map(leads);

        var import = app.MapGroup("/import").WithTags("Import").AddEndpointFilter<RealEstateProblemsFilter>();

        Import.Sources.Map(import);

        var portal = app.MapGroup("/portal").WithTags("Portal").AddEndpointFilter<RealEstateProblemsFilter>();

        Portal.GetAgreement.Map(portal);
        Portal.GetCopyAgreement.Map(portal);
        Portal.ListAgencies.Map(portal);
        Portal.GetAgency.Map(portal);
        Portal.CreateAgency.Map(portal);
        Portal.UpdateAgency.Map(portal);
        Portal.SetAgencyEnabled.Map(portal);
        Portal.SetAgencyCopyPictures.Map(portal);
        Portal.TestAgency.Map(portal);
        Portal.DeleteAgency.Map(portal);
        Portal.RestoreAgency.Map(portal);
        Portal.ListDuplicates.Map(portal);
        Portal.SetListingHidden.Map(portal);

        var locations = app.MapGroup("/locations").WithTags("Locations").AddEndpointFilter<RealEstateProblemsFilter>();

        Locations.List.Map(locations);
        Locations.Create.Map(locations);
        Locations.Rename.Map(locations);
        Locations.Delete.Map(locations);
        Locations.SeedEgypt.Map(locations);

        var agents = app.MapGroup("/agent-profile").WithTags("Agent profile").AddEndpointFilter<RealEstateProblemsFilter>();

        Agents.GetMine.Map(agents);
        Agents.Consent.Map(agents);
        Agents.Publish.Map(agents);
        Agents.Withdraw.Map(agents);

        Public.PublicEndpoints.Map(app.MapGroup("/public").WithTags("Public").AddEndpointFilter<RealEstateProblemsFilter>());
        Review.ReviewEndpoints.Map(app.MapGroup("/workflow/listings"), app);
        Reso.ResoEndpoints.Map(app.MapGroup("/reso").WithTags("RESO Web API"));
    }
}
