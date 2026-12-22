namespace soft.square.net.WebApi.Modules.RealEstate.UseCases;

/// <summary>Module settings (section <c>RealEstate</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class RealEstateOptions
{
    /// <summary>The largest page a list or search returns.</summary>
    public int MaxPageSize { get; set; } = 100;
}
