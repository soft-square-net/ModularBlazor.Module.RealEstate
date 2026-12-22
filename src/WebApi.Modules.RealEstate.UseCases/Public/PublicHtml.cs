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

    public static string Describe(string lang, Listing l)
    {
        var parts = new List<string> { PurposeName(lang, l.Purpose), l.PropertyType };
        if (l.BedroomsTotal is { } beds) parts.Add(Text(lang, $"{Number(lang, beds)} غرف", $"{beds} bedrooms"));
        if (l.LivingArea is { } area) parts.Add($"{Number(lang, area)} {Text(lang, "م²", "m²")}");
        if (l.City is not null) parts.Add(l.City);
        parts.Add(Price(lang, l));
        return string.Join(" · ", parts);
    }

    public static string Search(string lang, string folder, SearchForm form, IReadOnlyList<Listing> items, int total, int page, int pageSize)
    {
        var html = new StringBuilder("<form method=\"get\" action=\"").Append(E(folder)).Append("\" class=\"re-search\">");
        html.Append("<label>").Append(E(Text(lang, "الغرض", "Purpose"))).Append(" <select name=\"purpose\">")
            .Append(Option("", Text(lang, "الكل", "Any"), form.Purpose is null))
            .Append(Option("sale", PurposeName(lang, ListingPurpose.ForSale), form.Purpose == ListingPurpose.ForSale))
            .Append(Option("rent", PurposeName(lang, ListingPurpose.ForRent), form.Purpose == ListingPurpose.ForRent)).Append("</select></label>");
        html.Append(Input(Text(lang, "المدينة", "City"), "city", form.City, "text"))
            .Append(Input(Text(lang, "النوع", "Type"), "type", form.PropertyType, "text"))
            .Append(Input(Text(lang, "السعر من", "Price from"), "min", form.MinPrice is { } mn ? mn.ToString(CultureInfo.InvariantCulture) : null, "text"))
            .Append(Input(Text(lang, "السعر إلى", "Price to"), "max", form.MaxPrice is { } mx ? mx.ToString(CultureInfo.InvariantCulture) : null, "text"))
            .Append(Input(Text(lang, "غرف النوم (على الأقل)", "Bedrooms (at least)"), "beds", form.MinBedrooms?.ToString(CultureInfo.InvariantCulture), "text"))
            .Append(Input(Text(lang, "بحث", "Search"), "q", form.Text, "search"))
            .Append("<button type=\"submit\">").Append(E(Text(lang, "ابحث", "Search"))).Append("</button></form>");
        html.Append("<p class=\"re-count meta\">").Append(E(Text(lang, $"{Number(lang, total)} نتيجة", $"{total} results"))).Append("</p>");
        if (items.Count == 0) return html.Append("<p class=\"re-empty\">").Append(E(Text(lang, "لا توجد عقارات مطابقة.", "No matching properties."))).Append("</p>").ToString();
        html.Append("<ul class=\"re-list\">");
        foreach (var l in items)
        {
            html.Append("<li class=\"re-card\">");
            if (l.Media.Where(m => m.Kind == MediaKind.Photo).OrderBy(m => m.SortOrder).FirstOrDefault() is { } cover)
                html.Append("<a href=\"").Append(E($"{folder}/{l.Id}")).Append("\" tabindex=\"-1\"><img class=\"re-cover\" loading=\"lazy\" width=\"320\" height=\"200\" src=\"")
                    .Append(E(cover.Url)).Append("\" alt=\"").Append(E(cover.Caption ?? l.Title)).Append("\"></a>");
            html.Append("<h2><a href=\"").Append(E($"{folder}/{l.Id}")).Append("\">").Append(E(l.Title)).Append("</a></h2><p class=\"meta\">")
                .Append(E(Describe(lang, l))).Append("</p></li>");
        }
        return html.Append("</ul>").ToString();
    }

    public static string Detail(string lang, string folder, Listing l)
    {
        var html = new StringBuilder("<article class=\"re-detail\"><p class=\"re-price\"><strong>").Append(E(Price(lang, l))).Append("</strong> <span class=\"meta\">")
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
        html.Append("<p><a href=\"").Append(E(folder)).Append("\">").Append(E(Text(lang, "العودة إلى البحث", "Back to search"))).Append("</a></p></article>");
        return html.ToString();
    }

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
    public static IReadOnlyDictionary<string, object?> JsonLd(string lang, string folder, Listing l)
    {
        var offer = new Dictionary<string, object?> { ["@type"] = "Offer", ["priceCurrency"] = l.Currency };
        if (l.ListPrice is { } price) offer["price"] = price;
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
