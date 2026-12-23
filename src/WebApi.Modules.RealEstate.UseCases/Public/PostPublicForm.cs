using System.Globalization;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate.Specifications;
using soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

/// <summary>
/// A form posted to a public page (Module.Site forwards it when <c>Site:ModulePages:realestate:AcceptForms</c> is on): today only the
/// enquiry form of a listing, at <c>{id}/inquire</c>. The answer is the page to show: a thank-you (200), the form again with what to fix (400),
/// or "try later" (429). Switched off (<see cref="RealEstateOptions.LeadForm"/>), or any other address: NotFound. The listing is named by the
/// key in the form and must be the one in the address.
/// </summary>
public sealed record PostPublicFormCommand(string? Lang, string? Folder, string? Path, IReadOnlyDictionary<string, string>? Fields) : ICommand<Result<PublicPage>>;

public sealed class PostPublicFormHandler(IReadRepository<Listing> listings, IReadRepository<soft.square.net.WebApi.Modules.RealEstate.Core.PortalAgencyAggregate.PortalAgency> agencies, ISender sender, IOptions<RealEstateOptions> options) : ICommandHandler<PostPublicFormCommand, Result<PublicPage>>
{
    public async ValueTask<Result<PublicPage>> Handle(PostPublicFormCommand c, CancellationToken ct)
    {
        var settings = options.Value;
        var parts = (c.Path ?? "").Trim('/').Split('/');
        if (!settings.LeadForm || parts.Length != 2 || parts[1] != PublicHtml.InquirePath
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            return Result.NotFound();
        var lang = PublicHtml.IsArabic(c.Lang) ? "ar" : "en";
        var folder = GetPublicPageHandler.SafeFolder(c.Folder);
        var listing = await listings.FirstOrDefaultAsync(new ListingReadByIdSpec(id), ct);
        if (listing is null || !ListingStatuses.IsPublishing(listing.Status)) return Result.NotFound();

        var fields = c.Fields ?? new Dictionary<string, string>();
        string F(string name) => fields.TryGetValue(name, out var v) ? v.Trim() : "";
        if (!Guid.TryParse(F("listing"), out var key) || key != listing.ListingKey) return Result.NotFound();

        var canonical = "/" + id.ToString(CultureInfo.InvariantCulture);
        var consent = (await LeadRoute.ForAsync(listing, lang, Math.Clamp(settings.LeadRetentionMonths, 1, 120), agencies, ct)).Consent;
        PublicPage Page(string title, string html, int status) =>
            new(title, null, html, canonical, null, null, NoIndex: true, [new PublicLink(listing.Title, canonical)], [], status);
        PublicPage FormAgain(string message, int status) => Page(listing.Title,
            PublicHtml.LeadForm(lang, folder, listing, consent, settings.PrivacyUrl, fields, message), status);

        SubmitLeadCommand command = new(listing.ListingKey, F("name"), F("phone"), F("email"), fields.TryGetValue("message", out var m) ? m.Trim() : null, lang,
            F("consent") == "on", F("website"));
        Result<LeadReceipt> result;
        try { result = await sender.Send(command, ct); }
        catch (DomainException e)
        {
            // The words of a rule are English; an Arabic page says it in Arabic without them.
            return FormAgain(lang == "ar" ? "تحقق من البيانات: اكتب اسمك وهاتفاً أو بريداً إلكترونياً صحيحاً." : e.Message, 400);
        }

        if (result.IsSuccess) return Page(PublicHtml.Text(lang, "تم إرسال استفسارك", "Enquiry sent"), PublicHtml.LeadThanks(lang, folder, listing), 200);
        return result.Status switch
        {
            ResultStatus.Invalid => FormAgain(PublicHtml.Text(lang, "ضع علامة على الموافقة لإرسال استفسارك.", "Tick the consent box to send your enquiry."), 400),
            ResultStatus.Unavailable => Page(PublicHtml.Text(lang, "حاول لاحقاً", "Please try again later"),
                "<article class=\"re-detail\"><p role=\"alert\">" + System.Net.WebUtility.HtmlEncode(PublicHtml.Text(lang, "وصلتنا استفسارات كثيرة الآن. حاول بعد قليل.", "Many enquiries came in just now. Please try again in a little while.")) + "</p></article>", 429),
            _ => Result.NotFound()
        };
    }
}
