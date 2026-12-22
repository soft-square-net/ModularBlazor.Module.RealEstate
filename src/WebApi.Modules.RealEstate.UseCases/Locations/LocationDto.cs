using soft.square.net.WebApi.Modules.RealEstate.Core.LocationAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Locations;

public sealed record LocationDto(int Id, LocationKind Kind, int? ParentId, string Code, string NameAr, string NameEn, int Version)
{
    public static LocationDto From(Location l) => new(l.Id, l.Kind, l.ParentId, l.Code, l.NameAr, l.NameEn, l.Version);
}

public static class LocationResults
{
    public static string NotFoundMessage(int id) => $"Location {id} was not found.";
}

/// <summary>The governorates of Egypt (27), the starting point of an Egyptian tenant's tree: code, Arabic and English name.</summary>
public static class EgyptGovernorates
{
    public static IReadOnlyList<(string Code, string Ar, string En)> All { get; } =
    [
        ("cairo", "القاهرة", "Cairo"), ("giza", "الجيزة", "Giza"), ("alexandria", "الإسكندرية", "Alexandria"),
        ("qalyubia", "القليوبية", "Qalyubia"), ("port-said", "بورسعيد", "Port Said"), ("suez", "السويس", "Suez"),
        ("dakahlia", "الدقهلية", "Dakahlia"), ("sharqia", "الشرقية", "Sharqia"), ("gharbia", "الغربية", "Gharbia"),
        ("monufia", "المنوفية", "Monufia"), ("beheira", "البحيرة", "Beheira"), ("kafr-el-sheikh", "كفر الشيخ", "Kafr El Sheikh"),
        ("damietta", "دمياط", "Damietta"), ("ismailia", "الإسماعيلية", "Ismailia"), ("fayoum", "الفيوم", "Fayoum"),
        ("beni-suef", "بني سويف", "Beni Suef"), ("minya", "المنيا", "Minya"), ("assiut", "أسيوط", "Assiut"),
        ("sohag", "سوهاج", "Sohag"), ("qena", "قنا", "Qena"), ("luxor", "الأقصر", "Luxor"), ("aswan", "أسوان", "Aswan"),
        ("red-sea", "البحر الأحمر", "Red Sea"), ("new-valley", "الوادي الجديد", "New Valley"), ("matrouh", "مطروح", "Matrouh"),
        ("north-sinai", "شمال سيناء", "North Sinai"), ("south-sinai", "جنوب سيناء", "South Sinai")
    ];
}
