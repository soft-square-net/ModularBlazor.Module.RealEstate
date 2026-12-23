namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Leads;

/// <summary>
/// The consent texts. The server owns them (the form shows what <c>GET /public/lead-consent</c> returns and a lead stores that same text), so
/// a client cannot claim consent to something else. Arabic and English; any other language gets English. Written for Egypt's personal data law
/// (Law 151 of 2020): purpose, who receives it, retention, rights. To be checked by the agency's counsel before use.
/// </summary>
public static class LeadConsent
{
    public static string For(string? language, int retentionMonths) =>
        language?.StartsWith("ar", StringComparison.OrdinalIgnoreCase) == true
            ? $"أوافق على أن تحتفظ الوكالة بالاسم ووسيلة التواصل والرسالة التي أرسلتها، وأن تستخدمها فقط للرد على استفساري عن هذا العقار. تُحفظ البيانات {retentionMonths.ToString(System.Globalization.CultureInfo.InvariantCulture)} شهراً ثم تُحذف، ويحق لي طلب الاطلاع عليها أو حذفها في أي وقت."
            : $"I agree that the agency keeps the name, contact details and message I send and uses them only to answer my enquiry about this property. The data is kept for {retentionMonths.ToString(System.Globalization.CultureInfo.InvariantCulture)} months and then deleted. I can ask to see or delete it at any time.";

    /// <summary>The longest agency name the portal's text carries (the whole text must fit a lead's consent field).</summary>
    public const int AgencyNameMax = 60;

    /// <summary>
    /// The text for an enquiry about an agency's listing on a portal: two parties, so it says who receives the data and who keeps it. A DRAFT for
    /// counsel (Egypt, Law 151 of 2020), like <see cref="For"/>: it promises that the portal deletes its copy once the agency has it.
    /// </summary>
    public static string ForAgency(string? language, int retentionMonths, string agencyName)
    {
        var agency = agencyName.Trim();
        if (agency.Length > AgencyNameMax) agency = agency[..AgencyNameMax];
        var months = retentionMonths.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return language?.StartsWith("ar", StringComparison.OrdinalIgnoreCase) == true
            ? $"أوافق على أن يرسل هذا الموقع اسمي ووسيلة التواصل ورسالتي إلى {agency}، الوكالة التي تعرض هذا العقار، لترد على استفساري، وأن تحتفظ بها الوكالة وفق سياستها للخصوصية. يحذف هذا الموقع نسخته بمجرد استلام الوكالة لها، وفي كل الأحوال بعد {months} شهراً. ويحق لي طلب الاطلاع على بياناتي أو حذفها في أي وقت."
            : $"I agree that this site sends my name, contact details and message to {agency}, the agency that lists this property, so that it can answer my enquiry, and that the agency keeps them under its own privacy policy. This site deletes its copy once the agency has received it, and in any case after {months} months. I can ask to see or delete my data at any time.";
    }

    public static string LanguageOf(string? language) => language?.StartsWith("ar", StringComparison.OrdinalIgnoreCase) == true ? "ar" : "en";
}
