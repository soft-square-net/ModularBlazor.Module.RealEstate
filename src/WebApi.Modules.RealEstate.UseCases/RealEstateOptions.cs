namespace soft.square.net.WebApi.Modules.RealEstate.UseCases;

/// <summary>Module settings (section <c>RealEstate</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class RealEstateOptions
{
    /// <summary>The largest page a list or search returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>How long an enquiry (a lead) is kept before the retention job deletes it, in months (1 to 120).</summary>
    public int LeadRetentionMonths { get; set; } = 24;

    /// <summary>The most enquiries the public form accepts per hour for the whole agency; the rest get "try later" (spam guard).</summary>
    public int LeadsPerHour { get; set; } = 60;

    /// <summary>The address of the agency's privacy page, shown with the consent text (empty: none).</summary>
    public string? PrivacyUrl { get; set; }
}
