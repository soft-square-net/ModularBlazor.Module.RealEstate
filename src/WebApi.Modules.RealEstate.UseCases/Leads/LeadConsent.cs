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

    public static string LanguageOf(string? language) => language?.StartsWith("ar", StringComparison.OrdinalIgnoreCase) == true ? "ar" : "en";
}
