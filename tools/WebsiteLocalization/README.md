# Website translations

The public website shares its page models between English, French, German, Italian, and
Spanish. English URLs stay unchanged; other languages use `/fr/`, `/de/`, `/it/`, and `/es/`.
`Site.*.json` catalogs are embedded in the Cloud project. Runtime rendering uses these
static catalogs, with no translation service or client-side translation.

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

The initial German, Italian, and Spanish drafts were prepared with Google's public
translation endpoint using `prepare_catalogs.py`. This authoring tool sends only public
English website copy, validates the placeholders, and resumes from saved catalogs.
`repair_technical_copy.py` repairs draft units that changed product names or identifiers;
`review_catalogs.py` applies the terminology and SEO corrections and restores exact IDE
labels in explanatory prose, then runs `editorial_audit.py` to preserve the subsequent
editorial corrections. `linguistic_review.json` holds the sentence-by-sentence review of
the French, German, Italian, and Spanish catalogs; `editorial_audit.py` applies it last,
with `technical_review.json` taking precedence for the C++ terminology reviewed with
English terms retained where a literal translation would be ambiguous. It then
propagates each corrected sentence to the units that embed it, aligns cited extension
labels with `src/CppPilot/CppPilotLocalizer.cs`, and keeps Visual Studio's own menu paths
in English outside French. Edit that file, not the catalogs, so that a regeneration keeps
the review. `export_review.py` writes CSV files for native reviewers to
`artifacts/translation-review/`.
These scripts are authoring tools, never invoked by the server.

For the exported CSV review, `apply_csv_review.py` reads source-keyed
`revision-notes.json` from the export folder, validates its placeholders, and persists the
corrections in `linguistic_review.json`. It preserves the supplied CSV files and writes
annotated copies plus an updated combined reference in `reviewed-2026-11-14/`. Each
annotation retains the original translation, the applied correction, and its reason.

Review generated drafts before use, especially technical explanations and legal copy.

Run the targeted website tests after editing:

```powershell
dotnet test server/CppPilot.Cloud.Tests/CppPilot.Cloud.Tests.csproj
```

Tests render all public pages in every language, check body and metadata coverage, compare
code blocks, validate placeholders and product names, and exercise localized search and canonical URLs. Check each
page in a browser as well, especially when changing text length or inline markup.

`SiteOptions.ForLanguage` clones shared options for each request. `RenderPublicPage`
dispatches all five languages. The language selector retains the current query and anchor;
there is no automatic redirect based on browser language. Canonicals point to the current
language, alternate links are reciprocal, and all five variants are in the sitemap. Search
remains `noindex` in every language. Account and sign-in workflows retain their existing
English routes; this catalog covers the public website.
