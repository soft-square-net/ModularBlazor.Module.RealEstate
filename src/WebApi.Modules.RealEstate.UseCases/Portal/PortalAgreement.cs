namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Portal;

/// <summary>
/// The agreement the portal's staff confirm for each agency before it can be switched on: the agency has allowed the portal to republish the listings
/// it serves. The module cannot check the licence itself; it records who confirmed it, when, and which text. Counsel should review the wording
/// before a portal goes live (a draft, not legal advice). Change <see cref="Version"/> with any change of the text: agencies are asked again.
/// </summary>
public static class PortalAgreement
{
    public const string Version = "2026-12-1";

    public const string Text =
        "I confirm that this agency has allowed this portal to show the listings the agency serves through its RESO Web API, with the agency's name, " +
        "phone and website, for as long as it is switched on here. Pictures stay on the agency's own servers. The agency can stop this at any time by closing its " +
        "feed or asking us to switch it off, and its listings are then taken down from the portal.";

    public const string TextAr =
        "أقر بأن هذه الوكالة سمحت لهذه البوابة بعرض الإعلانات التي تقدمها الوكالة عبر واجهة RESO Web API الخاصة بها، مع اسم الوكالة وهاتفها وموقعها، " +
        "طالما كانت مفعلة هنا. تبقى الصور على خوادم الوكالة نفسها. يمكن للوكالة إيقاف ذلك في أي وقت بإغلاق خلاصتها أو بطلب إيقافها منا، " +
        "وعندها تُرفع إعلاناتها من البوابة.";

    public static string For(string? language) => string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? TextAr : Text;
}
