namespace soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

/// <summary>One entry of a listing's price history: the first price (no old price) or a change.</summary>
public sealed class PriceChange
{
    private PriceChange() { } // EF Core

    internal PriceChange(decimal? oldPrice, decimal newPrice, string currency, string changedBy, DateTimeOffset changedAt)
    {
        OldPrice = oldPrice;
        NewPrice = newPrice;
        Currency = currency;
        ChangedBy = changedBy;
        ChangedAt = changedAt;
    }

    public int Id { get; private set; }
    public int ListingId { get; private set; }
    public decimal? OldPrice { get; private set; }
    public decimal NewPrice { get; private set; }
    public string Currency { get; private set; } = "";
    public string ChangedBy { get; private set; } = "";
    public DateTimeOffset ChangedAt { get; private set; }
}
