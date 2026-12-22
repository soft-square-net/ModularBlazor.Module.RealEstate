using System.Text;

namespace soft.square.net.WebApi.Modules.RealEstate.Core.Measures;

/// <summary>
/// Users in Arabic locales type Arabic-Indic (٠١٢...) or Eastern Arabic-Indic (۰۱۲...) digits and the Arabic decimal
/// and thousands separators. <see cref="Normalize"/> turns them into ASCII digits, so filters, searches and numbers
/// read from text always compare as typed or stored in ASCII.
/// </summary>
public static class ArabicDigits
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
            sb.Append(c switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (c - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (c - '\u06F0')),
                '\u066B' => '.', // Arabic decimal separator
                '\u066C' => ',', // Arabic thousands separator
                _ => c
            });
        return sb.ToString();
    }

    /// <summary>Reads a number typed in any digits (invariant: "." decimal, "," thousands); null when it is not one.</summary>
    public static decimal? ParseDecimal(string? text) =>
        decimal.TryParse(Normalize(text).Replace(",", "").Trim(), System.Globalization.NumberStyles.AllowDecimalPoint | System.Globalization.NumberStyles.AllowLeadingSign,
            System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : null;
}
