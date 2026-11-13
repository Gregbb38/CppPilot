using CppPilot.Cloud;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var units = new Dictionary<string, string>(StringComparer.Ordinal);
var site = new SiteOptions { SellerName = "Example Publisher", SellerAddress = "1 Example Street", ContactEmail = "contact@example.invalid", WebAnalyticsToken = "preview" };
void AddText(string value, string path)
{
    foreach (var unit in WebsiteTranslations.TextUnits(value, site))
        if (Regex.IsMatch(unit, "[A-Za-z]")) units.TryAdd(unit, path);
}
void AddPage(string path, IResult result)
{
    var html = ((ContentHttpResult)result).ResponseContent!;
    var body = Regex.Match(html, "<body[^>]*>(.*)</body>", RegexOptions.Singleline).Groups[1].Value;
    if (path.StartsWith("/search", StringComparison.Ordinal)) body = Regex.Replace(body, "<li class=\"search-result\">.*?</li>", string.Empty, RegexOptions.Singleline);
    foreach (var unit in WebsiteTranslations.HtmlUnits(body, site)) units.TryAdd(unit, path);
    AddText(WebUtility.HtmlDecode(Regex.Match(html, "<title>(.*?)</title>").Groups[1].Value), path);
    foreach (Match meta in Regex.Matches(html, "<meta (?:name|property)=\"(?:description|og:title|og:description|og:image:alt|twitter:title|twitter:description|twitter:image:alt)\" content=\"([^\"]*)\">"))
        AddText(WebUtility.HtmlDecode(meta.Groups[1].Value), path);
    void Json(JsonElement item, string key = "")
    {
        if (item.ValueKind == JsonValueKind.Object) foreach (var property in item.EnumerateObject()) Json(property.Value, property.Name);
        else if (item.ValueKind == JsonValueKind.Array) foreach (var child in item.EnumerateArray()) Json(child, key);
        else if (item.ValueKind == JsonValueKind.String && key is "headline" or "description" or "name" or "text" or "featureList" or "about") AddText(item.GetString()!, path);
    }
    foreach (Match script in Regex.Matches(html, "<script type=\"application/ld\\+json\">(.*?)</script>"))
    { using var doc = JsonDocument.Parse(script.Groups[1].Value); Json(doc.RootElement); }
}
var sitemap = XDocument.Parse(((ContentHttpResult)SitePages.Sitemap(site)).ResponseContent!);
XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
foreach (var url in sitemap.Descendants(ns + "loc"))
{
    var path = new Uri(url.Value).AbsolutePath;
    if (!path.StartsWith("/fr", StringComparison.Ordinal)) AddPage(path, SitePages.RenderPublicPage(site, path));
}
for (var page = 1; page <= 12; page++) AddPage("/search", SitePages.Search(site, page: page));
AddPage("/search-empty", SitePages.Search(site, "not-found-query"));
AddPage("/search-query", SitePages.Search(site, "LNK2019", kind: "example", page: 2));
foreach (var text in SitePages.TranslationTextSources()) AddText(text, "/search-fields");
var empty = new SiteOptions { WebAnalyticsToken = string.Empty };
foreach (var item in new[] { ("/terms-default", SitePages.Terms(empty)), ("/refunds-default", SitePages.Refunds(empty)), ("/privacy-default", SitePages.Privacy(empty)) }) AddPage(item.Item1, item.Item2);
var rows = units.Select((item, index) => new { id = index, source = item.Key, page = item.Value }).ToArray();
var output = args.Length > 0 ? args[0] : "translation-sources.json";
File.WriteAllText(output, JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
Console.WriteLine($"{rows.Length} translation units, {rows.Sum(row => row.source.Split(' ').Length)} words");
