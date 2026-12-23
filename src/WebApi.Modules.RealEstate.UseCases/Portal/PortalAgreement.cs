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

    /// <summary>
    /// The extra agreement for keeping the portal's own copies of an agency's photos: a stronger use than showing them from the agency's server, so it is
    /// asked for separately (and again whenever this text changes). Counsel should review it before a portal turns copying on.
    /// </summary>
    public const string CopyVersion = "2026-12-copy-1";

    public const string CopyText =
        "I confirm that this agency has allowed this portal to keep its own copy of the photos of the agency's listings, and to show them from the portal's " +
        "own servers, for as long as copying is switched on here. The agency can withdraw this at any time by asking us to switch copying off; the copies " +
        "are then deleted and the listings show the agency's own pictures again.";

    public const string CopyTextAr =
        "أقر بأن هذه الوكالة سمحت لهذه البوابة بالاحتفاظ بنسخة خاصة بها من صور إعلانات الوكالة وعرضها من خوادم البوابة نفسها، طالما كان النسخ مفعلاً هنا. " +
        "يمكن للوكالة سحب هذا الإذن في أي وقت بطلب إيقاف النسخ منا، وعندها تُحذف النسخ وتعرض الإعلانات صور الوكالة نفسها من جديد.";

    public static string ForCopies(string? language) => string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? CopyTextAr : CopyText;

    public static string For(string? language) => string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? TextAr : Text;
}
