using soft.square.net.WebApi.Modules.RealEstate.Core.Measures;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;

public class Measures
{
    [Theory]
    [InlineData(AreaUnit.SquareMeter, 100, 100)]
    [InlineData(AreaUnit.Dunam, 2, 2000)]
    [InlineData(AreaUnit.SquareFoot, 1000, 92.90304)]
    public void ConvertsToSquareMeters(AreaUnit unit, double value, double squareMeters) =>
        AreaUnits.ToSquareMeters((decimal)value, unit).ShouldBe((decimal)squareMeters, 0.0001m);

    [Fact]
    public void AFeddanIs24QiratAnd576Sahm()
    {
        AreaUnits.ToSquareMeters(1, AreaUnit.Feddan).ShouldBe(4200.8333m, 0.0001m);
        AreaUnits.ToSquareMeters(24, AreaUnit.Qirat).ShouldBe(AreaUnits.ToSquareMeters(1, AreaUnit.Feddan), 0.000001m);
        AreaUnits.ToSquareMeters(576, AreaUnit.Sahm).ShouldBe(AreaUnits.ToSquareMeters(1, AreaUnit.Feddan), 0.000001m);
    }

    [Fact]
    public void RoundTrips()
    {
        foreach (var unit in Enum.GetValues<AreaUnit>())
            AreaUnits.FromSquareMeters(AreaUnits.ToSquareMeters(123.45m, unit), unit).ShouldBe(123.45m, 0.0000001m);
    }

    [Theory]
    [InlineData("٠١٢٣٤٥٦٧٨٩", "0123456789")]
    [InlineData("۰۱۲۳۴۵۶۷۸۹", "0123456789")]
    [InlineData("شقة ٣ غرف", "شقة 3 غرف")]
    [InlineData("٢٫٥", "2.5")]
    [InlineData("١٬٢٠٠٬٠٠٠", "1,200,000")]
    [InlineData("abc 123", "abc 123")]
    [InlineData(null, "")]
    public void NormalizesArabicDigits(string? typed, string expected) =>
        ArabicDigits.Normalize(typed).ShouldBe(expected);

    [Theory]
    [InlineData("١٬٢٠٠٬٠٠٠", 1200000)]
    [InlineData("2,500,000.50", 2500000.50)]
    [InlineData("٢٫٥", 2.5)]
    public void ParsesNumbersTypedInAnyDigits(string text, double expected) =>
        ArabicDigits.ParseDecimal(text).ShouldBe((decimal)expected);

    [Fact]
    public void ReturnsNullForNonNumbers()
    {
        ArabicDigits.ParseDecimal("اثنان").ShouldBeNull();
        ArabicDigits.ParseDecimal("").ShouldBeNull();
    }
}
