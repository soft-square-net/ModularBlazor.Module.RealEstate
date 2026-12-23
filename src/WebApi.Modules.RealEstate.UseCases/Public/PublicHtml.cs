using System.Globalization;
using System.Net;
using System.Text;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Public;

/// <summary>
/// The fragments of the public pages. Every value is HTML-encoded, there is no script, and no style attribute: the classes
/// (<c>re-*</c>) are the module's own and the site's page supplies a neutral base. Logical CSS only, so Arabic mirrors.
/// Arabic pages show Arabic-Indic digits for prices, counts and areas.
/// </summary>
public static class PublicHtml
{
    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");

    public static bool IsArabic(string? lang) => lang is not null && lang.StartsWith("ar", StringComparison.OrdinalIgnoreCase);

    public static string Text(string lang, string ar, string en) => lang == "ar" ? ar : en;

    /// <summary>A whole number with thousands separators; Arabic-Indic digits on Arabic pages.</summary>
    public static string Number(string lang, decimal value)
    {
        var text = value.ToString(value == decimal.Truncate(value) ? "#,##0" : "#,##0.##", CultureInfo.InvariantCulture);
        return lang != "ar" ? text : string.Create(text.Length, text, (span, t) =>
        {
            for (var i = 0; i < t.Length; i++)
                span[i] = t[i] switch { >= '0' and <= '9' => (char)('\u0660' + (t[i] - '0')), ',' => '\u066C', '.' => '\u066B', var c => c };
        });
    }

    public static string Price(string lang, Listing l) =>
        l.ListPrice is null ? Text(lang, "السعر عند الطلب", "Price on request")
        : $"{Number(lang, l.ListPrice.Value)} {Currency(lang, l.Currency)}{(l.Purpose == ListingPurpose.ForRent ? Text(lang, " / شهريًا", " / month") : "")}";

    private static string Currency(string lang, string code) => lang == "ar" && code == "EGP" ? "جنيه" : code;

    private static string PurposeName(string lang, ListingPurpose p) =>
        p == ListingPurpose.ForSale ? Text(lang, "للبيع", "For sale") : Text(lang, "للإيجار", "For rent");

    public static string Describe(string lang, Listing l, bool showPrice = true)
    {
        var parts = new List<string> { PurposeName(lang, l.Purpose), l.PropertyType };
        if (l.BedroomsTotal is { } beds) parts.Add(Text(lang, $"{Number(lang, beds)} غرف", $"{beds} bedrooms"));
        if (l.LivingArea is { } area) parts.Add($"{Number(lang, area)} {Text(lang, "م²", "m²")}");
        if (l.City is not null) parts.Add(l.City);
        if (showPrice) parts.Add(Price(lang, l));
        return string.Join(" · ", parts);
    }

    public static string Search(string lang, string folder, SearchForm form, IReadOnlyList<Listing> items, int total, int page, int pageSize,
        IReadOnlyDictionary<string, PublicAgency>? agencies = null, string? formAction = null)
    {
        var html = new StringBuilder("<form method=\"get\" action=\"").Append(E(formAction ?? folder)).Append("\" class=\"re-search\">");
        html.Append("<label>").Append(E(Text(lang, "الغرض", "Purpose"))).Append(" <select name=\"purpose\">")
            .Append(Option("", Text(lang, "الكل", "Any"), form.Purpose is null))
            .Append(Option("sale", PurposeName(lang, ListingPurpose.ForSale), form.Purpose == ListingPurpose.ForSale))
            .Append(Option("rent", PurposeName(lang, ListingPurpose.ForRent), form.Purpose == ListingPurpose.ForRent)).Append("</select></label>");
        if (form.Agency is not null) html.Append("<input type=\"hidden\" name=\"agency\" value=\"").Append(E(form.Agency)).Append("\">");
        html.Append(Input(Text(lang, "المدينة", "City"), "city", form.City, "text"))
            .Append(Input(Text(lang, "النوع", "Type"), "type", form.PropertyType, "text"))
            .Append(Input(Text(lang, "السعر من", "Price from"), "min", form.MinPrice is { } mn ? mn.ToString(CultureInfo.InvariantCulture) : null, "text"))
            .Append(Input(Text(lang, "السعر إلى", "Price to"), "max", form.MaxPrice is { } mx ? mx.ToString(CultureInfo.InvariantCulture) : null, "text"))
            .Append(Input(Text(lang, "غرف النوم (على الأقل)", "Bedrooms (at least)"), "beds", form.MinBedrooms?.ToString(CultureInfo.InvariantCulture), "text"))
            .Append(Input(Text(lang, "بحث", "Search"), "q", form.Text, "search"))
            .Append("<button type=\"submit\">").Append(E(Text(lang, "ابحث", "Search"))).Append("</button></form>");
        html.Append("<p class=\"re-count meta\">").Append(E(Text(lang, $"{Number(lang, total)} نتيجة", $"{total} results"))).Append("</p>");
        if (items.Count == 0) return html.Append("<p class=\"re-empty\">").Append(E(Text(lang, "لا توجد عقارات مطابقة.", "No matching properties."))).Append("</p>").ToString();
        return html.Append(Cards(lang, folder, items, agencies)).ToString();
    }

    /// <summary>The result cards (cover, badge, title, one line), shared by the search page and the widgets.</summary>
    public static string Cards(string lang, string folder, IReadOnlyList<Listing> items, IReadOnlyDictionary<string, PublicAgency>? agencies = null, string heading = "h2", bool showPrice = true)
    {
        var html = new StringBuilder();
        html.Append("<ul class=\"re-list\">");
        foreach (var l in items)
        {
            html.Append("<li class=\"re-card\">");
            if (l.Media.Where(m => m.Kind == MediaKind.Photo).OrderBy(m => m.SortOrder).FirstOrDefault() is { } cover)
                html.Append("<a href=\"").Append(E($"{folder}/{l.Id}")).Append("\" tabindex=\"-1\"><img class=\"re-cover\" loading=\"lazy\" width=\"320\" height=\"200\" src=\"")
                    .Append(E(cover.Url)).Append("\" alt=\"").Append(E(cover.Caption ?? l.Title)).Append("\"></a>");
            html.Append(Badge(lang, l));
            html.Append('<').Append(heading).Append("><a href=\"").Append(E($"{folder}/{l.Id}")).Append("\">").Append(E(l.Title)).Append("</a></").Append(heading).Append("><p class=\"meta\">")
                .Append(E(Describe(lang, l, showPrice))).Append("</p>").Append(ListedBy(lang, folder, l, agencies)).Append("</li>");
        }
        return html.Append("</ul>").ToString();
    }

    /// <summary>"Listed by &lt;agency&gt;" with a link to the agency's page, for a listing a portal agency published; empty for any other. The agency owns the listing, so the portal says so.</summary>
    public static string ListedBy(string lang, string folder, Listing l, IReadOnlyDictionary<string, PublicAgency>? agencies) =>
        l.SourceName is { } s && agencies is not null && agencies.TryGetValue(s, out var a)
            ? "<p class=\"re-listed-by meta\">" + E(Text(lang, "معروض من ", "Listed by ")) + "<a href=\"" + E($"{folder}/{AgenciesPath}/{a.Slug}") + "\">" + E(a.Name) + "</a></p>"
            : "";

    /// <summary>The address after the module's folder where the agencies are listed (<c>agencies</c>) and one agency (<c>agencies/{slug}</c>).</summary>
    public const string AgenciesPath = "agencies";

    /// <summary>The agencies page: each switched-on agency with its public business details and a link to its listings.</summary>
    public static string AgenciesList(string lang, string folder, IReadOnlyList<PublicAgency> agencies)
    {
        if (agencies.Count == 0) return "<p class=\"re-empty\">" + E(Text(lang, "لا توجد وكالات حالياً.", "No agencies yet.")) + "</p>";
        var html = new StringBuilder("<ul class=\"re-agencies\">");
        foreach (var a in agencies)
            html.Append("<li class=\"re-agency\"><h2><a href=\"").Append(E($"{folder}/{AgenciesPath}/{a.Slug}")).Append("\">").Append(E(a.Name)).Append("</a></h2>").Append(AgencyContact(lang, a)).Append("</li>");
        return html.Append("</ul>").ToString();
    }

    /// <summary>An agency's public phone and website (an https address only, opened without the portal's name or page as referrer).</summary>
    public static string AgencyContact(string lang, PublicAgency a)
    {
        var html = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(a.Phone)) html.Append("<p class=\"meta re-agency-phone\">").Append(E(Text(lang, "الهاتف: ", "Phone: "))).Append("<bdi>").Append(E(a.Phone)).Append("</bdi></p>");
        if (a.SafeWebsite is { } w) html.Append("<p class=\"meta re-agency-site\"><a href=\"").Append(E(w)).Append("\" rel=\"noopener noreferrer nofollow\">").Append(E(Text(lang, "موقع الوكالة", "Agency website"))).Append("</a></p>");
        return html.ToString();
    }

    /// <summary>"Sponsored" (a paid promotion) or "Featured" while the listing is promoted; empty otherwise. A paid promotion is always labelled.</summary>
    public static string Badge(string lang, Listing l) =>
        !l.IsFeatured ? "" : l.IsSponsored
            ? "<p class=\"re-badge re-sponsored\">" + E(Text(lang, "إعلان ممول", "Sponsored")) + "</p>"
            : "<p class=\"re-badge\">" + E(Text(lang, "مميز", "Featured")) + "</p>";

    public static string Detail(string lang, string folder, Listing l, string? leadForm = null, PublicAgency? agency = null)
    {
        var html = new StringBuilder("<article class=\"re-detail\">").Append(Badge(lang, l)).Append("<p class=\"re-price\"><strong>").Append(E(Price(lang, l))).Append("</strong> <span class=\"meta\">")
            .Append(E(PurposeName(lang, l.Purpose))).Append("</span></p><dl class=\"re-facts\">");
        void Fact(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) html.Append("<dt>").Append(E(label)).Append("</dt><dd>").Append(E(value)).Append("</dd>");
        }
        Fact(Text(lang, "النوع", "Type"), string.Join(" · ", new[] { l.PropertyType, l.PropertySubType }.Where(x => !string.IsNullOrWhiteSpace(x))));
        Fact(Text(lang, "غرف النوم", "Bedrooms"), l.BedroomsTotal is { } b ? Number(lang, b) : null);
        Fact(Text(lang, "الحمامات", "Bathrooms"), l.BathroomsTotalInteger is { } ba ? Number(lang, ba) : null);
        Fact(Text(lang, "المساحة", "Area"), l.LivingArea is { } a ? $"{Number(lang, a)} {Text(lang, "م²", "m²")}" : null);
        Fact(Text(lang, "سنة البناء", "Year built"), l.YearBuilt is { } y ? y.ToString(CultureInfo.InvariantCulture) is var ys && lang == "ar" ? Number(lang, y).Replace("٬", "") : ys : null);
        Fact(Text(lang, "مفروش", "Furnished"), l.Furnished is { } f ? (f ? Text(lang, "نعم", "Yes") : Text(lang, "لا", "No")) : null);
        Fact(Text(lang, "المدينة", "City"), l.City);
        Fact(Text(lang, "العنوان", "Address"), l.UnparsedAddress);
        html.Append("</dl>");
        Gallery(html, lang, l);
        if (agency is not null)
            html.Append("<p class=\"re-listed-by\">").Append(E(Text(lang, "معروض من ", "Listed by "))).Append("<a href=\"").Append(E($"{folder}/{AgenciesPath}/{agency.Slug}")).Append("\">").Append(E(agency.Name)).Append("</a></p>")
                .Append(AgencyContact(lang, agency));
        if (!string.IsNullOrWhiteSpace(l.PublicRemarks)) html.Append("<p class=\"re-remarks\">").Append(E(l.PublicRemarks).Replace("\n", "<br>")).Append("</p>");
        if (MapLink(l) is { } map)
            html.Append("<p class=\"re-map\"><a href=\"").Append(E(map)).Append("\" rel=\"noopener noreferrer nofollow\">").Append(E(Text(lang, "عرض على الخريطة (OpenStreetMap)", "View on the map (OpenStreetMap)"))).Append("</a></p>");
        var downloads = l.Media.Where(m => m.Kind is MediaKind.Brochure or MediaKind.Tour360).OrderBy(m => m.SortOrder).ToList();
        if (downloads.Count > 0)
        {
            html.Append("<ul class=\"re-files\">");
            foreach (var m in downloads)
                html.Append("<li><a href=\"").Append(E(m.Url)).Append("\" rel=\"noopener noreferrer\">")
                    .Append(E(m.Caption ?? (m.Kind == MediaKind.Brochure ? Text(lang, "كتيّب", "Brochure") : Text(lang, "جولة 360°", "360° tour")))).Append("</a></li>");
            html.Append("</ul>");
        }
        if (leadForm is not null) html.Append(leadForm);
        html.Append("<p><a href=\"").Append(E(folder)).Append("\">").Append(E(Text(lang, "العودة إلى البحث", "Back to search"))).Append("</a></p></article>");
        return html.ToString();
    }

    /// <summary>The names of the enquiry form's fields; the form posts to <c>{folder}/{id}/inquire</c>.</summary>
    public const string InquirePath = "inquire";

    /// <summary>
    /// The enquiry form of a listing: name, phone, email, message, the consent box (never ticked) with the server's consent text and the
    /// privacy link, and a hidden honeypot field. <paramref name="values"/> are what the visitor typed (shown again after a mistake),
    /// <paramref name="error"/> what to fix. The listing is named by its public key, never by a guessable number alone.
    /// </summary>
    public static string LeadForm(string lang, string folder, Listing l, string consent, string? privacyUrl, IReadOnlyDictionary<string, string>? values, string? error)
    {
        string V(string name) => values is not null && values.TryGetValue(name, out var v) ? v : "";
        var html = new StringBuilder("<form method=\"post\" action=\"").Append(E(folder)).Append('/').Append(l.Id.ToString(CultureInfo.InvariantCulture)).Append('/').Append(InquirePath)
            .Append("\" class=\"re-lead\" id=\"inquire\"><h2>").Append(E(Text(lang, "استفسر عن هذا العقار", "Ask about this property"))).Append("</h2>");
        if (error is not null) html.Append("<p class=\"re-error\" role=\"alert\">").Append(E(error)).Append("</p>");
        html.Append("<input type=\"hidden\" name=\"listing\" value=\"").Append(l.ListingKey).Append("\">")
            .Append("<label>").Append(E(Text(lang, "الاسم", "Name"))).Append(" <input name=\"name\" maxlength=\"120\" required value=\"").Append(E(V("name"))).Append("\"></label>")
            .Append("<label>").Append(E(Text(lang, "الهاتف", "Phone"))).Append(" <input name=\"phone\" type=\"tel\" maxlength=\"40\" value=\"").Append(E(V("phone"))).Append("\"></label>")
            .Append("<label>").Append(E(Text(lang, "البريد الإلكتروني", "Email"))).Append(" <input name=\"email\" type=\"email\" maxlength=\"200\" value=\"").Append(E(V("email"))).Append("\"></label>")
            .Append("<label>").Append(E(Text(lang, "الرسالة", "Message"))).Append(" <textarea name=\"message\" rows=\"4\" maxlength=\"2000\">").Append(E(V("message"))).Append("</textarea></label>")
            .Append("<div hidden aria-hidden=\"true\"><label>Website <input name=\"website\" tabindex=\"-1\" autocomplete=\"off\"></label></div>")
            .Append("<label class=\"re-consent\"><input type=\"checkbox\" name=\"consent\" value=\"on\" required> ").Append(E(consent)).Append("</label>");
        if (!string.IsNullOrWhiteSpace(privacyUrl) && IsSafeLink(privacyUrl))
            html.Append("<p class=\"re-privacy\"><a href=\"").Append(E(privacyUrl)).Append("\" rel=\"noopener noreferrer\">").Append(E(Text(lang, "سياسة الخصوصية", "Privacy policy"))).Append("</a></p>");
        return html.Append("<button type=\"submit\">").Append(E(Text(lang, "إرسال", "Send"))).Append("</button></form>").ToString();
    }

    /// <summary>The page after an enquiry was received.</summary>
    public static string LeadThanks(string lang, string folder, Listing l) =>
        "<article class=\"re-detail\"><p class=\"re-thanks\" role=\"status\">" + E(Text(lang, "شكراً، وصلنا استفسارك وسيرد عليك الوكيل قريباً.", "Thank you. Your enquiry was sent and the agent will answer you soon."))
        + "</p><p><a href=\"" + E(folder) + "/" + l.Id.ToString(CultureInfo.InvariantCulture) + "\">" + E(l.Title) + "</a></p></article>";

    /// <summary>A privacy address is the site's own (<c>/privacy</c>) or https; nothing else is linked.</summary>
    public static bool IsSafeLink(string url) =>
        url.Length <= 500 && url.All(c => c > ' ' && c is not ('"' or '<' or '>' or '\\'))
        && ((url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal)) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    /// <summary>Photos, then floor plans, as figures with their captions. Addresses were checked when saved (https or the site's own).</summary>
    private static void Gallery(StringBuilder html, string lang, Listing l)
    {
        void Figures(MediaKind kind, string cssClass, string heading)
        {
            var items = l.Media.Where(m => m.Kind == kind).OrderBy(m => m.SortOrder).ToList();
            if (items.Count == 0) return;
            html.Append("<section class=\"").Append(cssClass).Append("\"><h2>").Append(E(heading)).Append("</h2>");
            foreach (var m in items)
            {
                html.Append("<figure><img loading=\"lazy\" src=\"").Append(E(m.Url)).Append("\" alt=\"").Append(E(m.Caption ?? l.Title)).Append("\">");
                if (!string.IsNullOrWhiteSpace(m.Caption)) html.Append("<figcaption>").Append(E(m.Caption)).Append("</figcaption>");
                html.Append("</figure>");
            }
            html.Append("</section>");
        }
        Figures(MediaKind.Photo, "re-gallery", Text(lang, "الصور", "Photos"));
        Figures(MediaKind.FloorPlan, "re-plans", Text(lang, "المخطط", "Floor plan"));
    }

    /// <summary>An OpenStreetMap link for the listing's coordinates (no script, no key, no tiles loaded by us), or null without coordinates.</summary>
    public static string? MapLink(Listing l)
    {
        if (l.Latitude is not { } lat || l.Longitude is not { } lon) return null;
        var la = lat.ToString("0.######", CultureInfo.InvariantCulture);
        var lo = lon.ToString("0.######", CultureInfo.InvariantCulture);
        return $"https://www.openstreetmap.org/?mlat={la}&mlon={lo}#map=17/{la}/{lo}";
    }

    /// <summary>A schema.org <c>RealEstateListing</c> with its offer.</summary>
    public static IReadOnlyDictionary<string, object?> JsonLd(string lang, string folder, Listing l, PublicAgency? agency = null)
    {
        var offer = new Dictionary<string, object?> { ["@type"] = "Offer", ["priceCurrency"] = l.Currency };
        if (l.ListPrice is { } price) offer["price"] = price;
        // The seller of an agency's listing is the agency, not the portal.
        if (agency is not null)
        {
            var seller = new Dictionary<string, object?> { ["@type"] = "RealEstateAgent", ["name"] = agency.Name, ["url"] = $"{folder}/{AgenciesPath}/{agency.Slug}" };
            if (!string.IsNullOrWhiteSpace(agency.Phone)) seller["telephone"] = agency.Phone;
            offer["seller"] = seller;
        }
        var ld = new Dictionary<string, object?>
        {
            ["@context"] = "https://schema.org", ["@type"] = "RealEstateListing", ["name"] = l.Title, ["inLanguage"] = lang,
            ["url"] = $"{folder}/{l.Id}", ["description"] = Describe(lang, l), ["offers"] = offer,
        };
        var photos = l.Media.Where(m => m.Kind == MediaKind.Photo).OrderBy(m => m.SortOrder).Select(m => m.Url).ToList();
        if (photos.Count > 0) ld["image"] = photos;
        if (l.Latitude is { } glat && l.Longitude is { } glon)
        {
            ld["geo"] = new Dictionary<string, object?> { ["@type"] = "GeoCoordinates", ["latitude"] = glat, ["longitude"] = glon };
            ld["hasMap"] = MapLink(l);
        }
        if (l.OnMarketDate is { } posted) ld["datePosted"] = posted.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (l.City is not null || l.Country is not null)
            ld["contentLocation"] = new Dictionary<string, object?> { ["@type"] = "Place", ["address"] = new Dictionary<string, object?>
                { ["@type"] = "PostalAddress", ["addressLocality"] = l.City, ["addressCountry"] = l.Country, ["streetAddress"] = l.UnparsedAddress } };
        return ld;
    }

    private static string Option(string value, string label, bool selected) =>
        $"<option value=\"{E(value)}\"{(selected ? " selected" : "")}>{E(label)}</option>";

    private static string Input(string label, string name, string? value, string type) =>
        $"<label>{E(label)} <input type=\"{type}\" name=\"{name}\" maxlength=\"{SearchForm.MaxText}\" value=\"{E(value)}\"></label>";
}
