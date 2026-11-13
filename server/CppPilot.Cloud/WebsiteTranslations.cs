using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CppPilot.Cloud;

// French text lives in a checked-in catalog; page structure and executable examples stay shared.
// Translation units retain numbered placeholders for inline markup, identifiers, and site values.
public static class WebsiteTranslations
{
    public static string Page(string html, SiteOptions site, string path)
    {
        html = html.Replace("<html lang=\"en\">", "<html lang=\"fr\">", StringComparison.Ordinal);
        html = Regex.Replace(html, "<title>(.*?)</title>", match => "<title>" + WebUtility.HtmlEncode(Text(WebUtility.HtmlDecode(match.Groups[1].Value), site)) + "</title>", RegexOptions.Singleline);
        html = Regex.Replace(html, "<meta\\b[^>]*>", match =>
        {
            var name = Regex.Match(match.Value, "(?:name|property)=\"([^\"]+)\"").Groups[1].Value;
            var content = Regex.Match(match.Value, "content=\"([^\"]*)\"");
            if (!content.Success) return match.Value;
            var value = WebUtility.HtmlDecode(content.Groups[1].Value);
            if (name is "description" or "og:title" or "og:description" or "og:image:alt" or "twitter:title" or "twitter:description" or "twitter:image:alt") value = Text(value, site);
            else if (name == "og:url") value = site.Url + SitePages.FrenchPath(path);
            else if (name == "og:locale") value = "fr_FR";
            return match.Value[..content.Groups[1].Index] + WebUtility.HtmlEncode(value) + match.Value[(content.Groups[1].Index + content.Groups[1].Length)..];
        }, RegexOptions.CultureInvariant);
        html = Regex.Replace(html, "<link rel=\"canonical\" href=\"[^\"]+\">", "<link rel=\"canonical\" href=\"" + WebUtility.HtmlEncode(site.Url + SitePages.FrenchPath(path)) + "\">");
        html = Regex.Replace(html, "<script type=\"application/ld\\+json\">(.*?)</script>", match =>
        {
            var node = JsonNode.Parse(match.Groups[1].Value)!;
            void Translate(JsonNode item)
            {
                if (item is JsonArray array) { foreach (var child in array) if (child != null) Translate(child); }
                else if (item is JsonObject obj)
                {
                    foreach (var property in obj.ToArray())
                    {
                        if (property.Value is JsonValue text && text.TryGetValue<string>(out var value))
                        {
                            if (property.Key == "inLanguage") obj[property.Key] = "fr";
                            else if (property.Key is "headline" or "description" or "name" or "text" or "featureList" or "about") obj[property.Key] = Text(value, site);
                            else if (value.StartsWith(site.Url + "/", StringComparison.Ordinal) && !value.EndsWith("#organization", StringComparison.Ordinal) && !value.EndsWith("#website", StringComparison.Ordinal))
                                obj[property.Key] = site.Url + SitePages.FrenchLink(value[site.Url.Length..]);
                        }
                        else if (property.Value != null) Translate(property.Value);
                    }
                }
            }
            Translate(node);
            return "<script type=\"application/ld+json\">" + node.ToJsonString() + "</script>";
        }, RegexOptions.Singleline | RegexOptions.CultureInvariant);
        return Regex.Replace(html, "(<body[^>]*>)(.*)(</body>)", match => match.Groups[1].Value + Html(match.Groups[2].Value, site) + match.Groups[3].Value, RegexOptions.Singleline);
    }
    private static readonly Lazy<Dictionary<string, string>> French = new(() =>
    {
        using var stream = typeof(WebsiteTranslations).Assembly.GetManifestResourceStream("Site.fr.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    });
    private static readonly HashSet<string> Inline = new(StringComparer.OrdinalIgnoreCase)
        { "a", "span", "strong", "em", "code", "br", "time", "b", "i", "small", "mark", "samp", "kbd" };
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase) { "pre", "code", "svg", "script", "style", "i18n-protected" };
    private static readonly Regex Slots = new(@"\{(\d+)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Space = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex VariableText = new(@"\b(?:LNK|MSB|C)\d{4}\b|[\w.+-]+@[\w.-]+\.[A-Za-z]+|(?<!\w)\d+(?:[.,]\d+)*(?!\w)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string Text(string value, SiteOptions site)
    {
        var parts = new List<string>();
        var key = Skeleton([new XText(value)], parts, site);
        return French.Value.TryGetValue(key, out var translated)
            ? Slots.Replace(translated, match => WebUtility.HtmlDecode(parts[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)]))
            : value;
    }

    public static IReadOnlyCollection<string> TextUnits(string value, SiteOptions site) => [Skeleton([new XText(value)], [], site)];

    public static IReadOnlyCollection<string> HtmlUnits(string html, SiteOptions site)
    {
        var root = Parse(html, out _);
        var units = new HashSet<string>(StringComparer.Ordinal);
        Walk(root, site, units, translate: false);
        return units;
    }

    public static bool HasTranslation(string unit) => French.Value.ContainsKey(unit);
    public static IReadOnlyDictionary<string, string> Catalog => French.Value;

    public static string Html(string html, SiteOptions site)
    {
        var root = Parse(html, out var scripts);
        foreach (var element in root.Descendants())
        {
            if (element.AncestorsAndSelf().Any(IsProtected)) continue;
            foreach (var attribute in element.Attributes().ToArray())
            {
                if (attribute.Name.LocalName is "href" or "action") attribute.Value = SitePages.FrenchLink(attribute.Value);
                else if (attribute.Name.LocalName is "alt" or "title" or "placeholder" or "aria-label") attribute.Value = Text(attribute.Value, site);
            }
            if (element.Name.LocalName == "time" && DateOnly.TryParseExact((string?)element.Attribute("datetime"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                element.Value = date.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        }
        Walk(root, site, null, translate: true);
        var output = string.Concat(root.Nodes().Select(node => node.ToString(SaveOptions.DisableFormatting)));
        return Regex.Replace(output, "<i18n-protected index=\"(\\d+)\"\\s*/>", match => scripts[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)]);
    }

    private static bool IsProtected(XElement element) => Protected.Contains(element.Name.LocalName)
        || element.Attribute("data-user-content") != null || element.Attribute("data-site-value") != null || element.Attribute("data-language-link") != null
        || (string?)element.Attribute("aria-hidden") == "true";

    private static bool InlineOnly(XElement element) => element.Elements().All(child => Inline.Contains(child.Name.LocalName) && (IsProtected(child) || InlineOnly(child)));

    private static void Walk(XElement element, SiteOptions site, HashSet<string>? units, bool translate)
    {
        if (IsProtected(element)) return;
        foreach (var attribute in element.Attributes())
            if (attribute.Name.LocalName is "alt" or "title" or "placeholder" or "aria-label")
                AddUnit(Skeleton([new XText(attribute.Value)], [], site), units);
        var unitTag = element.Name.LocalName is "p" or "h1" or "h2" or "h3" or "h4" or "li" or "summary" or "figcaption" or "option" or "label" or "button" or "span" or "strong" or "em" or "a" or "td" or "th";
        if (unitTag && InlineOnly(element))
        {
            var parts = new List<string>();
            var key = Skeleton(element.Nodes(), parts, site);
            AddUnit(key, units);
            if (translate && French.Value.TryGetValue(key, out var translated))
            {
                var encoded = WebUtility.HtmlEncode(translated);
                var inner = Slots.Replace(encoded, match => parts[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)]);
                var replacement = XElement.Parse("<root>" + inner + "</root>", LoadOptions.PreserveWhitespace);
                element.ReplaceNodes(replacement.Nodes());
            }
            return;
        }
        foreach (var child in element.Nodes().ToArray())
        {
            if (child is XElement nested) Walk(nested, site, units, translate);
            else if (child is XText text && !string.IsNullOrWhiteSpace(text.Value))
            {
                var parts = new List<string>();
                var key = Skeleton([text], parts, site);
                AddUnit(key, units);
                if (translate && French.Value.TryGetValue(key, out var translated))
                {
                    var leading = char.IsWhiteSpace(text.Value[0]) ? " " : string.Empty;
                    var trailing = char.IsWhiteSpace(text.Value[^1]) ? " " : string.Empty;
                    text.Value = leading + Slots.Replace(translated, match => WebUtility.HtmlDecode(parts[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)])) + trailing;
                }
            }
        }
    }

    private static void AddUnit(string key, HashSet<string>? units)
    {
        if (Regex.IsMatch(Slots.Replace(key, string.Empty), "[A-Za-z]")) units?.Add(key);
    }

    private static string Skeleton(IEnumerable<XNode> nodes, List<string> parts, SiteOptions site)
    {
        var result = new StringBuilder();
        string Slot(string content)
        {
            var number = parts.Count;
            parts.Add(content);
            return "{" + number.ToString(CultureInfo.InvariantCulture) + "}";
        }
        void AddText(string value)
        {
            var known = new[] { site.SellerName, site.SellerAddress, site.ContactEmail }.Where(item => item.Length > 0).Distinct().OrderByDescending(item => item.Length).ToArray();
            if (known.Length > 0)
            {
                var pattern = string.Join('|', known.Select(Regex.Escape));
                var position = 0;
                foreach (Match match in Regex.Matches(value, pattern, RegexOptions.CultureInvariant))
                {
                    AddVariables(value[position..match.Index]);
                    result.Append(Slot(WebUtility.HtmlEncode(match.Value)));
                    position = match.Index + match.Length;
                }
                AddVariables(value[position..]);
            }
            else AddVariables(value);
        }
        void AddVariables(string value)
        {
            var position = 0;
            foreach (Match match in VariableText.Matches(value))
            {
                result.Append(value[position..match.Index]).Append(Slot(WebUtility.HtmlEncode(match.Value)));
                position = match.Index + match.Length;
            }
            result.Append(value[position..]);
        }
        void Add(XNode node)
        {
            if (node is XText text) AddText(text.Value);
            else if (node is XElement child)
            {
                if (IsProtected(child) || child.Name.LocalName is "br" or "time") result.Append(Slot(child.ToString(SaveOptions.DisableFormatting)));
                else
                {
                    var empty = new XElement(child.Name, child.Attributes());
                    var opening = empty.ToString(SaveOptions.DisableFormatting);
                    opening = opening.EndsWith(" />", StringComparison.Ordinal) ? opening[..^3] + ">" : opening;
                    result.Append(Slot(opening));
                    foreach (var inner in child.Nodes()) Add(inner);
                    result.Append(Slot("</" + child.Name + ">"));
                }
            }
        }
        foreach (var node in nodes) Add(node);
        return Space.Replace(result.ToString(), " ").Trim();
    }

    private static XElement Parse(string html, out List<string> scripts)
    {
        var protectedBlocks = new List<string>();
        html = Regex.Replace(html, "<(script|style)\\b[^>]*>.*?</\\1>", match =>
        {
            var index = protectedBlocks.Count;
            protectedBlocks.Add(match.Value);
            return "<i18n-protected index=\"" + index.ToString(CultureInfo.InvariantCulture) + "\" />";
        }, RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        html = Regex.Replace(html, @"&([A-Za-z][A-Za-z0-9]+);", match => match.Groups[1].Value is "amp" or "lt" or "gt" or "quot" or "apos"
            ? match.Value : match.Groups[1].Value == "nearr" ? "↗" : WebUtility.HtmlDecode(match.Value));
        html = Regex.Replace(html, "<(input|img|br|hr|meta|link)\\b[^>]*>", match => match.Value.EndsWith("/>", StringComparison.Ordinal) ? match.Value : match.Value[..^1] + " />",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        html = Regex.Replace(html, "<[^>]+>", match => Regex.Replace(match.Value, "(\"[^\"]*\"|'[^']*')|(?<=\\s)(selected|required|checked|disabled|open)(?=\\s|/?>)",
            attribute => attribute.Groups[1].Success ? attribute.Value : attribute.Value + "=\"" + attribute.Value + "\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        scripts = protectedBlocks;
        return XElement.Parse("<root>" + html + "</root>", LoadOptions.PreserveWhitespace);
    }
}
