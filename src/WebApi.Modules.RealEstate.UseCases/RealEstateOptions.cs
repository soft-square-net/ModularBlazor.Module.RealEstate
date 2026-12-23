namespace soft.square.net.WebApi.Modules.RealEstate.UseCases;

/// <summary>Module settings (section <c>RealEstate</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class RealEstateOptions
{
    /// <summary>Email notices to agents (<c>RealEstate:Notify</c>).</summary>
    public NotifyOptions Notify { get; set; } = new();

    /// <summary>The largest page a list or search returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>How long an enquiry (a lead) is kept before the retention job deletes it, in months (1 to 120).</summary>
    public int LeadRetentionMonths { get; set; } = 24;

    /// <summary>The most enquiries the public form accepts per hour for the whole agency; the rest get "try later" (spam guard).</summary>
    public int LeadsPerHour { get; set; } = 60;

    /// <summary>
    /// Show the enquiry form on a listing's public page. Turn it on together with <c>Site:ModulePages:realestate:AcceptForms=true</c>:
    /// Site refuses a page that holds a post form while it does not accept forms.
    /// </summary>
    public bool LeadForm { get; set; }

    /// <summary>How often the job that deletes enquiries past their retention looks for them, in hours (1 to 168). 0 switches the job off; the Leads page still has "Delete expired".</summary>
    public int LeadPurgeIntervalHours { get; set; } = 6;

    /// <summary>How often the job that releases ended holds, expires listings past their expiration date and ends promotions runs, in minutes (1 to 1440). 0 switches the job off.</summary>
    public int LifecycleIntervalMinutes { get; set; } = 15;

    /// <summary>
    /// A listing cannot be put on the market by hand from Draft or In Review: it must be submitted and approved by its review workflow.
    /// Off by default. Turn it on only after the domain's workflow is set up on the host, or listings wait for a review nobody runs.
    /// </summary>
    public bool ReviewRequired { get; set; }

    /// <summary>The most requests one client address may make to the RESO routes a minute (a batch counts each request in it); over it the answer is 429 with Retry-After. 0 turns the limit off.</summary>
    public int ResoRequestsPerMinute { get; set; } = 120;

    /// <summary>
    /// When true the RESO routes need a signed-in caller who holds <c>realestate.reso</c> (a partner's service client, granted in this tenant); the
    /// allowance is then counted per caller, not per address. Off (anonymous) by default, as the public pages are.
    /// </summary>
    public bool ResoRequireSignIn { get; set; }

    /// <summary>The address of the agency's privacy page, shown with the consent text (empty: none).</summary>
    public string? PrivacyUrl { get; set; }
}

/// <summary>What the module emails to agents, through the platform's mail module (members choose in their own mail preferences). Messages never hold a visitor's data.</summary>
public sealed class NotifyOptions
{
    /// <summary>Which leads' events send mail: <c>Off</c>, <c>Assigned</c> (a lead is handed to a user; the default) or <c>AssignedAndNew</c>.</summary>
    public LeadMailMode Leads { get; set; } = LeadMailMode.Assigned;

    /// <summary>The address of the client app (for example <c>https://crm.example.com</c>): with it a message has a button to "My leads". Empty or not an absolute http(s) address: no button.</summary>
    public string? AppBaseUrl { get; set; }
}

public enum LeadMailMode { Off, Assigned, AssignedAndNew }
