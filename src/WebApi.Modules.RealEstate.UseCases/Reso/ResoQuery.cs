using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using soft.square.net.WebApi.Modules.RealEstate.Core.ListingAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UseCases.Reso;

/// <summary>A query option the Web API cannot read or does not support; the message goes to the caller as an OData error.</summary>
public sealed class ResoQueryException(string message) : Exception(message);

/// <summary>The raw OData system query options of one request.</summary>
public sealed record ResoOptions(string? Filter = null, string? OrderBy = null, string? Select = null, string? Expand = null, int? Top = null, int? Skip = null, bool Count = false);

/// <summary>One part of <c>$orderby</c>.</summary>
public sealed record ResoOrder(ResoField Field, bool Descending);

/// <summary>A query that was read and checked: only listed fields, only supported operators, nothing that is built from the caller's text but constants.</summary>
public sealed record ResoQuery(Expression<Func<Listing, bool>>? Filter, IReadOnlyList<ResoOrder> OrderBy, IReadOnlyList<ResoField>? Select, bool ExpandMedia, int Top, int Skip, bool Count,
    IReadOnlyList<ResoAgentRef>? AgentRefs = null);

/// <summary>
/// A <c>ListAgentKey</c> or <c>ListOfficeKey</c> in a filter. The listing only knows its agent's user id, so the handler looks up the user ids of the
/// profile (or of everyone in the agency) first and puts them in <see cref="UserIds"/>, which the filter reads like a closure variable. A key nobody listed has no ids and matches nothing.
/// </summary>
public sealed class ResoAgentRef(bool office, Guid key)
{
    public bool Office { get; } = office;
    public Guid Key { get; } = key;
    public List<string> UserIds { get; set; } = [];
}

/// <summary>
/// Reads the OData v4 system query options this API supports: <c>$filter</c> (<c>eq ne gt ge lt le</c>, <c>and or not</c>, parentheses,
/// <c>contains startswith endswith</c>, <c>null</c>), <c>$orderby</c>, <c>$select</c>, <c>$top</c>, <c>$skip</c>, <c>$count</c> and
/// <c>$expand=Media</c>. Anything else is an error, never ignored. The filter becomes an expression tree over the listed
/// <see cref="ResoModel.Property"/> fields with the caller's values as constants, so it can only ever be a database parameter.
/// </summary>
public static class ResoQueryReader
{
    public const int DefaultTop = 100;
    public const int MaxTop = 200;
    public const int MaxSkip = 100_000;
    public const int MaxFilterLength = 2000;
    private const int MaxTokens = 200;
    private const int MaxDepth = 20;

    public static ResoQuery Read(ResoOptions o)
    {
        var top = o.Top ?? DefaultTop;
        if (top < 0 || top > MaxTop) throw new ResoQueryException($"$top must be 0 to {MaxTop}.");
        var skip = o.Skip ?? 0;
        if (skip < 0 || skip > MaxSkip) throw new ResoQueryException($"$skip must be 0 to {MaxSkip}.");
        var refs = new List<ResoAgentRef>();
        return new ResoQuery(ReadFilter(o.Filter, refs), ReadOrderBy(o.OrderBy), ReadSelect(o.Select), ReadExpand(o.Expand), top, skip, o.Count, refs);
    }

    private static bool ReadExpand(string? expand)
    {
        if (string.IsNullOrWhiteSpace(expand)) return false;
        if (expand.Trim() == "Media") return true;
        throw new ResoQueryException("$expand supports Media only.");
    }

    private static IReadOnlyList<ResoField>? ReadSelect(string? select)
    {
        if (string.IsNullOrWhiteSpace(select)) return null;
        var fields = new List<ResoField>();
        foreach (var name in select.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (name == "*") return null;
            var field = ResoModel.Find(name) ?? throw new ResoQueryException($"$select: there is no field {Clip(name)}.");
            if (!fields.Contains(field)) fields.Add(field);
        }
        if (!fields.Any(f => f.Name == "ListingKey")) fields.Insert(0, ResoModel.Find("ListingKey")!);
        return fields;
    }

    private static IReadOnlyList<ResoOrder> ReadOrderBy(string? orderBy)
    {
        var parts = new List<ResoOrder>();
        if (string.IsNullOrWhiteSpace(orderBy)) return parts;
        foreach (var part in orderBy.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length is < 1 or > 2 || (words.Length == 2 && words[1] is not ("asc" or "desc")))
                throw new ResoQueryException("$orderby is a list of 'Field asc' or 'Field desc'.");
            var field = ResoModel.Find(words[0]) ?? throw new ResoQueryException($"$orderby: there is no field {Clip(words[0])}.");
            if (!field.Queryable || field.ReadAgent is not null) throw new ResoQueryException($"$orderby: {field.Name} cannot be ordered.");
            if (parts.Count >= 5) throw new ResoQueryException("$orderby has at most 5 parts.");
            parts.Add(new ResoOrder(field, words.Length == 2 && words[1] == "desc"));
        }
        return parts;
    }

    private static Expression<Func<Listing, bool>>? ReadFilter(string? filter, List<ResoAgentRef> refs)
    {
        if (string.IsNullOrWhiteSpace(filter)) return null;
        if (filter.Length > MaxFilterLength) throw new ResoQueryException($"$filter is longer than {MaxFilterLength} characters.");
        var parser = new FilterParser(Tokenize(filter), refs);
        var body = parser.Parse();
        return Expression.Lambda<Func<Listing, bool>>(body, parser.Parameter);
    }

    private static string Clip(string s) => s.Length <= 40 ? s : s[..40] + "…";

    // --- tokens ---

    private enum T { Name, String, Number, Date, Open, Close, Comma }

    private sealed record Token(T Kind, string Text);

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (tokens.Count >= MaxTokens) throw new ResoQueryException("$filter is too long.");
            switch (c)
            {
                case '(': tokens.Add(new(T.Open, "(")); i++; break;
                case ')': tokens.Add(new(T.Close, ")")); i++; break;
                case ',': tokens.Add(new(T.Comma, ",")); i++; break;
                case '\'':
                {
                    var sb = new StringBuilder();
                    i++;
                    while (true)
                    {
                        if (i >= text.Length) throw new ResoQueryException("$filter has a text that is not closed.");
                        if (text[i] == '\'')
                        {
                            if (i + 1 < text.Length && text[i + 1] == '\'') { sb.Append('\''); i += 2; continue; }
                            i++;
                            break;
                        }
                        sb.Append(text[i++]);
                    }
                    tokens.Add(new(T.String, sb.ToString()));
                    break;
                }
                default:
                    if (char.IsAsciiDigit(c) || c == '-' || c == '+')
                    {
                        var start = i++;
                        while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] is '.' or ':' or '-' or '+' or 'T' or 'Z' or 'e' or 'E')) i++;
                        var raw = text[start..i];
                        tokens.Add(new(raw.Contains('T') || raw.Count(ch => ch == '-') >= 2 ? T.Date : T.Number, raw));
                        break;
                    }
                    if (char.IsAsciiLetter(c) || c == '_')
                    {
                        var start = i++;
                        while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) i++;
                        tokens.Add(new(T.Name, text[start..i]));
                        break;
                    }
                    throw new ResoQueryException($"$filter has a character it cannot read at position {i + 1}.");
            }
        }
        return tokens;
    }

    // --- grammar ---

    private sealed class FilterParser(List<Token> tokens, List<ResoAgentRef> refs)
    {
        private int _at;
        private int _depth;
        public ParameterExpression Parameter { get; } = Expression.Parameter(typeof(Listing), "l");

        public Expression Parse()
        {
            var e = Or();
            if (_at < tokens.Count) throw new ResoQueryException($"$filter: unexpected {tokens[_at].Text}.");
            return e;
        }

        private Token? Peek => _at < tokens.Count ? tokens[_at] : null;
        private bool IsWord(string w) => Peek is { Kind: T.Name } t && t.Text == w;

        private Expression Or()
        {
            var left = And();
            while (IsWord("or")) { _at++; left = Expression.OrElse(left, And()); }
            return left;
        }

        private Expression And()
        {
            var left = Not();
            while (IsWord("and")) { _at++; left = Expression.AndAlso(left, Not()); }
            return left;
        }

        private Expression Not()
        {
            if (++_depth > MaxDepth) throw new ResoQueryException("$filter is nested too deep.");
            try
            {
                if (IsWord("not")) { _at++; return Expression.Not(Not()); }
                return Comparison();
            }
            finally { _depth--; }
        }

        private Expression Comparison()
        {
            if (Peek is { Kind: T.Open })
            {
                _at++;
                var inner = Or();
                Expect(T.Close, ")");
                return inner;
            }
            if (Peek is { Kind: T.Name } name && name.Text is "contains" or "startswith" or "endswith" && _at + 1 < tokens.Count && tokens[_at + 1].Kind == T.Open)
                return Function(name.Text);

            var field = Field();
            var op = Peek is { Kind: T.Name } o && o.Text is "eq" or "ne" or "gt" or "ge" or "lt" or "le" ? o.Text : null;
            if (op is null)
            {
                if (field.ClrType == typeof(bool?)) return Expression.Equal(Member(field), Expression.Constant(true, typeof(bool?)));
                throw new ResoQueryException($"$filter: {field.Name} needs a comparison (eq, ne, gt, ge, lt, le).");
            }
            _at++;
            if (field.ReadAgent is not null) return AgentCompare(field, op);
            return Compare(field, op, Literal(field));
        }

        /// <summary>ListAgentKey / ListOfficeKey eq or ne a key in quotes: the listings whose agent is (or is not) that profile, or in that agency.</summary>
        private Expression AgentCompare(ResoField field, string op)
        {
            if (op is not ("eq" or "ne")) throw new ResoQueryException($"$filter: {field.Name} can be compared with eq and ne only.");
            if (Peek is not { Kind: T.String } text || !Guid.TryParse(text.Text, out var key))
                throw new ResoQueryException($"$filter: {field.Name} is compared with a key in quotes, as the feed writes it.");
            _at++;
            if (refs.Count >= 5) throw new ResoQueryException("$filter names at most 5 agents or agencies.");
            var reference = new ResoAgentRef(field.Name == "ListOfficeKey", key);
            refs.Add(reference);
            var users = Expression.Property(Expression.Constant(reference), nameof(ResoAgentRef.UserIds));
            var contains = Expression.Call(users, typeof(List<string>).GetMethod(nameof(List<string>.Contains))!, Expression.Property(Parameter, nameof(Listing.ListAgentKey)));
            return op == "eq" ? contains : Expression.Not(contains);
        }

        private Expression Function(string name)
        {
            _at += 2; // name and (
            var field = Field();
            if (field.Kind != EdmKind.String || field.ReadAgent is not null) throw new ResoQueryException($"$filter: {name} works on text fields; {field.Name} is not one.");
            Expect(T.Comma, ",");
            if (Peek is not { Kind: T.String } text) throw new ResoQueryException($"$filter: {name} needs a text in quotes.");
            _at++;
            Expect(T.Close, ")");
            if (field.ClrType != typeof(string)) throw new ResoQueryException($"$filter: {name} does not work on {field.Name}.");
            var method = typeof(string).GetMethod(name switch { "contains" => nameof(string.Contains), "startswith" => nameof(string.StartsWith), _ => nameof(string.EndsWith) }, [typeof(string)])!;
            return Expression.AndAlso(Expression.NotEqual(Member(field), Expression.Constant(null, typeof(string))),
                Expression.Call(Member(field), method, Expression.Constant(text.Text)));
        }

        private ResoField Field()
        {
            if (Peek is not { Kind: T.Name } t) throw new ResoQueryException("$filter: a field name was expected.");
            _at++;
            var found = ResoModel.Find(t.Text) ?? throw new ResoQueryException($"$filter: there is no field {Clip(t.Text)}.");
            return found.Queryable ? found : throw new ResoQueryException($"$filter: {found.Name} cannot be filtered.");
        }

        private void Expect(T kind, string text)
        {
            if (Peek is null || Peek.Kind != kind) throw new ResoQueryException($"$filter: {text} was expected.");
            _at++;
        }

        private Expression Member(ResoField f) => Expression.Property(Parameter, f.Member);

        private object? Literal(ResoField f)
        {
            if (Peek is not { } t) throw new ResoQueryException("$filter: a value was expected.");
            _at++;
            if (t is { Kind: T.Name, Text: "null" }) return null;
            var inv = CultureInfo.InvariantCulture;
            var type = Nullable.GetUnderlyingType(f.ClrType) ?? f.ClrType;
            // Fields that are text in RESO but typed here: their text maps onto the type, and anything unknown matches nothing.
            if (f.Name == "ListingKey")
                return t.Kind == T.String && Guid.TryParse(t.Text, out var g) ? g : throw new ResoQueryException("$filter: ListingKey is a text with a GUID.");
            if (f.Name == "StandardStatus")
                return t.Kind == T.String ? ResoModel.ParseStatus(t.Text) ?? throw new ResoQueryException($"$filter: {Clip(t.Text)} is not a StandardStatus.") : throw new ResoQueryException("$filter: StandardStatus is a text.");
            if (f.Name == "X_Purpose")
                return t.Kind == T.String ? ResoModel.ParsePurpose(t.Text) ?? throw new ResoQueryException("$filter: X_Purpose is 'Sale' or 'Rent'.") : throw new ResoQueryException("$filter: X_Purpose is a text.");
            if (type == typeof(string)) return t.Kind == T.String ? t.Text : throw new ResoQueryException($"$filter: {f.Name} is a text in quotes.");
            if (type == typeof(bool)) return t is { Kind: T.Name, Text: "true" or "false" } ? t.Text == "true" : throw new ResoQueryException($"$filter: {f.Name} is true or false.");
            if (type == typeof(DateTimeOffset))
                return t.Kind == T.Date && DateTimeOffset.TryParse(t.Text, inv, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d) ? d
                    : throw new ResoQueryException($"$filter: {f.Name} is a date like 2027-01-05T10:00:00Z.");
            if (t.Kind != T.Number) throw new ResoQueryException($"$filter: {f.Name} is a number.");
            try { return Convert.ChangeType(decimal.Parse(t.Text, NumberStyles.Float, inv), type, inv); }
            catch (Exception e) when (e is FormatException or OverflowException or InvalidCastException) { throw new ResoQueryException($"$filter: {Clip(t.Text)} is not a value {f.Name} can have."); }
        }

        private Expression Compare(ResoField f, string op, object? value)
        {
            var member = Member(f);
            if (value is null)
            {
                if (!(f.ClrType.IsClass || Nullable.GetUnderlyingType(f.ClrType) is not null)) throw new ResoQueryException($"$filter: {f.Name} is never null.");
                return op switch
                {
                    "eq" => Expression.Equal(member, Expression.Constant(null, f.ClrType)),
                    "ne" => Expression.NotEqual(member, Expression.Constant(null, f.ClrType)),
                    _ => throw new ResoQueryException("$filter: null can only be compared with eq or ne.")
                };
            }
            var orderable = f.ClrType != typeof(string) && !f.ClrType.IsEnum && (Nullable.GetUnderlyingType(f.ClrType) ?? f.ClrType) != typeof(Guid) && (Nullable.GetUnderlyingType(f.ClrType) ?? f.ClrType) != typeof(bool);
            if (!orderable && op is not ("eq" or "ne")) throw new ResoQueryException($"$filter: {f.Name} can be compared with eq and ne only.");
            // A nullable member compared with a constant is false where the member is null, as in OData.
            var typed = Expression.Constant(value, f.ClrType);
            return op switch
            {
                "eq" => Expression.Equal(member, typed),
                "ne" => Expression.NotEqual(member, typed),
                "gt" => Expression.GreaterThan(member, typed),
                "ge" => Expression.GreaterThanOrEqual(member, typed),
                "lt" => Expression.LessThan(member, typed),
                _ => Expression.LessThanOrEqual(member, typed)
            };
        }
    }
}
