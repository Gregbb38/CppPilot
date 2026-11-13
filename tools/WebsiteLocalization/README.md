# Website translations

The public website shares its page models between English and French. English URLs stay
unchanged; French pages use `/fr/`. `Site.fr.json` is embedded in the Cloud project and
contains the reviewed French copy. No translation service or client-side translation is used.

Extract current translation units from the repository root:

```powershell
dotnet run --project tools/WebsiteLocalization/WebsiteLocalization.csproj -- tools/WebsiteLocalization/translation-sources.json
```

The generated file contains `id`, English `source`, and an example `page`. It is ignored
by Git because the English source already lives in the page models. Keep this file stable
while editing an ID-based draft. Add UTF-8 draft lines as `ID|French text`, then apply:

```powershell
python tools/WebsiteLocalization/apply_translations.py tools/WebsiteLocalization/drafts/reviewed.txt
```

The helper checks the placeholder multiset and reports missing units. It never calls an
external API. `{0}`, `{1}`, etc. preserve inline markup, code, diagnostic codes, numbers,
dates, configured publisher details, and user input. Preserve their count and nesting.
Keep Visual Studio menu names searchable in the IDE. Do not translate command lines,
code blocks, original diagnostic output, URLs, or C++ identifiers.

Run the targeted website tests after editing:

```powershell
dotnet test server/CppPilot.Cloud.Tests/CppPilot.Cloud.Tests.csproj
```

Tests render all public pages, check body and metadata coverage, compare code blocks,
validate placeholders, and exercise French search and canonical URLs. Check the French
page in a browser as well, especially when changing text length or inline markup.

`SiteOptions.ForLanguage` clones shared options for each request. `RenderPublicPage`
dispatches both languages. The language selector retains the current query and anchor;
there is no automatic redirect based on browser language. Canonicals point to the current
language, alternate links are reciprocal, and both variants are in the sitemap. Search
remains `noindex` in both languages. Account and sign-in workflows retain their existing
English routes; this catalog covers the public website.
