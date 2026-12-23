using System.Xml.Linq;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

/// <summary>The OData service document and the <c>$metadata</c> (CSDL 4.0) of the read-only RESO Web API.</summary>
public static class ResoMetadata
{
    private static readonly XNamespace Edmx = "http://docs.oasis-open.org/odata/ns/edmx";
    private static readonly XNamespace Edm = "http://docs.oasis-open.org/odata/ns/edm";

    private static string Type(EdmKind k) => k switch
    {
        EdmKind.Int32 => "Edm.Int32",
        EdmKind.Decimal => "Edm.Decimal",
        EdmKind.Double => "Edm.Double",
        EdmKind.Boolean => "Edm.Boolean",
        EdmKind.DateTimeOffset => "Edm.DateTimeOffset",
        _ => "Edm.String"
    };

    private static XElement Prop(string name, string type, bool nullable = true) =>
        new(Edm + "Property", new XAttribute("Name", name), new XAttribute("Type", type), new XAttribute("Nullable", nullable ? "true" : "false"),
            type == "Edm.Decimal" ? new XAttribute("Scale", "Variable") : null);

    public static string Csdl()
    {
        var property = new XElement(Edm + "EntityType", new XAttribute("Name", "Property"),
            new XElement(Edm + "Key", new XElement(Edm + "PropertyRef", new XAttribute("Name", "ListingKey"))),
            ResoModel.Property.Select(f => Prop(f.Name, Type(f.Kind), f.Name != "ListingKey")),
            new XElement(Edm + "NavigationProperty", new XAttribute("Name", "Media"), new XAttribute("Type", $"Collection({ResoModel.Namespace}.Media)"),
                new XAttribute("ContainsTarget", "true")));
        var media = new XElement(Edm + "EntityType", new XAttribute("Name", "Media"),
            new XElement(Edm + "Key", new XElement(Edm + "PropertyRef", new XAttribute("Name", "MediaKey"))),
            Prop("MediaKey", "Edm.String", false), Prop("ResourceName", "Edm.String"), Prop("ResourceRecordKey", "Edm.String"),
            Prop("MediaURL", "Edm.String"), Prop("MediaCategory", "Edm.String"), Prop("Order", "Edm.Int32"),
            Prop("ShortDescription", "Edm.String"), Prop("ModificationTimestamp", "Edm.DateTimeOffset"));
        var lookup = new XElement(Edm + "EntityType", new XAttribute("Name", "Lookup"),
            new XElement(Edm + "Key", new XElement(Edm + "PropertyRef", new XAttribute("Name", "LookupKey"))),
            Prop("LookupKey", "Edm.String", false), Prop("LookupName", "Edm.String"), Prop("LookupValue", "Edm.String"), Prop("StandardLookupValue", "Edm.String"));
        XElement Entity(string name, string key, IReadOnlyList<(string Name, EdmKind Kind)> fields) =>
            new(Edm + "EntityType", new XAttribute("Name", name), new XElement(Edm + "Key", new XElement(Edm + "PropertyRef", new XAttribute("Name", key))),
                fields.Select(f => Prop(f.Name, Type(f.Kind), f.Name != key)));
        var member = Entity("Member", "MemberKey", ResoMembers.MemberFields);
        var office = Entity("Office", "OfficeKey", ResoMembers.OfficeFields);
        var openHouse = Entity("OpenHouse", "OpenHouseKey", ResoOpenHouses.Fields);
        // Media is only reachable through Property?$expand=Media (contained), so it has no entity set of its own.
        var container = new XElement(Edm + "EntityContainer", new XAttribute("Name", "Default"),
            new XElement(Edm + "EntitySet", new XAttribute("Name", "Property"), new XAttribute("EntityType", $"{ResoModel.Namespace}.Property")),
            new XElement(Edm + "EntitySet", new XAttribute("Name", "Lookup"), new XAttribute("EntityType", $"{ResoModel.Namespace}.Lookup")),
            new XElement(Edm + "EntitySet", new XAttribute("Name", "Member"), new XAttribute("EntityType", $"{ResoModel.Namespace}.Member")),
            new XElement(Edm + "EntitySet", new XAttribute("Name", "Office"), new XAttribute("EntityType", $"{ResoModel.Namespace}.Office")),
            new XElement(Edm + "EntitySet", new XAttribute("Name", "OpenHouse"), new XAttribute("EntityType", $"{ResoModel.Namespace}.OpenHouse")));
        var document = new XDocument(new XElement(Edmx + "Edmx", new XAttribute("Version", "4.0"),
            new XElement(Edmx + "DataServices",
                new XElement(Edm + "Schema", new XAttribute("Namespace", ResoModel.Namespace), property, media, lookup, member, office, openHouse, container))));
        return document.Declaration is null ? "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + document.ToString(SaveOptions.DisableFormatting) : document.ToString();
    }
}
