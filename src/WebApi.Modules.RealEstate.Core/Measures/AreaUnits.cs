namespace soft.square.net.WebApi.Modules.RealEstate.Core.Measures;

/// <summary>The area units a listing can be shown in. The listing itself always stores square metres.</summary>
public enum AreaUnit
{
    SquareMeter,
    SquareFoot,
    /// <summary>Egyptian feddan (24 qirat), 4200.833 m².</summary>
    Feddan,
    /// <summary>Egyptian qirat (24 sahm), a 24th of a feddan.</summary>
    Qirat,
    /// <summary>Egyptian sahm, a 24th of a qirat.</summary>
    Sahm,
    /// <summary>Metric dunam, 1000 m². Dunams differ by country (the Ottoman dunam is about 919 m²): a tenant that uses another one sets its own.</summary>
    Dunam
}

/// <summary>Conversion between square metres and the units of <see cref="AreaUnit"/>, in <see cref="decimal"/>.</summary>
public static class AreaUnits
{
    private const decimal FeddanM2 = 4200.833333333333333333333333m; // 1 feddan = 24 qirat = 24 x 24 sahm = 4200 5/6 m2

    public static decimal SquareMetersPer(AreaUnit unit) => unit switch
    {
        AreaUnit.SquareMeter => 1m,
        AreaUnit.SquareFoot => 0.09290304m,
        AreaUnit.Feddan => FeddanM2,
        AreaUnit.Qirat => FeddanM2 / 24m,
        AreaUnit.Sahm => FeddanM2 / 576m,
        AreaUnit.Dunam => 1000m,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static decimal ToSquareMeters(decimal value, AreaUnit unit) => value * SquareMetersPer(unit);

    public static decimal FromSquareMeters(decimal squareMeters, AreaUnit unit) => squareMeters / SquareMetersPer(unit);
}
