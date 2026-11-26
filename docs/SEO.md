# Website SEO

Reviewed on 14 November 2026. Website source: `server/CppPilot.Cloud`.
This revision adds the multilingual version and the editorial corrections described below.

On 26 November 2026, the LNK2001, C2440, and C2664 guides gained complete downloadable
reproductions. Each ZIP contains broken and corrected console sources, a build script, and
English instructions. The article sections are translated into all five site languages and
show the same source files as the downloads. Both expected failures and corrected program
outputs were verified with MSVC 19.51.36260 for x64 on Windows. Only these three guides'
editorial dates were advanced. This improves reproducibility; it does not establish or
guarantee Google indexing.

## Implemented

- Each of the 56 public pages has five language variants (280 sitemap URLs), with its own title and description, one H1, and a canonical URL without attribution parameters. The documentation portal is included; search-result pages use noindex and are excluded.
- English URLs are unchanged. French, German, Italian, and Spanish use `/fr/`, `/de/`, `/it/`, and `/es/`. Each indexed page declares all five reciprocal hreflang alternates and the English x-default; its canonical points to its own language. No browser-language redirect is forced.
- Titles retain the diagnostic or task being explained and identify CppPilot. Long diagnostic names have concise search titles; the full message remains visible.
- The errors index explicitly names MSVC build errors in its H1.
- Known website paths redirect permanently to lowercase URLs without a trailing slash. GET and HEAD preserve query parameters such as `from=marketplace` or search filters. Unknown pages remain 404; API and sign-in paths are not normalized.
- The home page identifies CppPilot with WebSite, Organization, and SoftwareApplication data. No reviews or ratings are invented.
- Other public pages have BreadcrumbList data. The 41 technical articles include their canonical mainEntityOfPage, language, author, publisher, and modification date, matching the visible byline.
- Open Graph and Twitter metadata include the page title, description, image, and image alternative text. Articles use the Open Graph article type.
- The sitemap contains the public pages only. Account, sign-in, and checkout pages retain noindex metadata. The robots file limits crawling on alternate hosts and excludes service endpoints.
- The reference-page layout styles are scoped to errors, features, how-to guides, getting started, documentation, and search. Shared documentation/search styles also support the home page and source panels.

Dates are explicit editorial values, not generated from the request time. ContentDate selects the applicable date for each page family. The documentation portal, home page, and technical guides were updated or reviewed on 13 November 2026; the LNK2001 explanation was corrected on 14 November. Legal pages retain their previous sitemap date. Update the relevant date when content changes, not just to suggest freshness.

## Verification

The targeted SitePagesTests cover metadata uniqueness across the sitemap, valid JSON-LD, canonical URLs, article identity, breadcrumbs, and path normalization.

```powershell
dotnet test server/CppPilot.Cloud.Tests/CppPilot.Cloud.Tests.csproj --no-restore --filter FullyQualifiedName~SitePagesTests
```

Include `DownloadExamplesTests` and `WebsiteTranslationTests` when changing the downloadable
examples. Downloads are served at `/examples/lnk2001.zip`, `/examples/c2440.zip`, and
`/examples/c2664.zip`; only these names are accepted. Generated sample build outputs are
excluded from embedded resources and Git. To verify a sample, extract its ZIP and follow its
README from an x64 Native Tools Command Prompt; check the broken build's diagnostic, then
the corrected build's exit code and executable output.

Local HTTP checks verify the sitemap pages, GET/HEAD redirects with attribution parameters, unknown-guide 404s, and account-page noindex. Search regression tests are in DocumentationSearchTests. These checks validate the implementation, not Google's indexing state.

WebsiteTranslationTests cover all language variants, code preservation, catalog completeness,
product names, and selected semantic regressions. See [the editorial audit](CONTENT_AUDIT.md)
for the defects corrected and the limits of the linguistic review; structural SEO tests
do not establish translation quality.

## After deployment

Use the verified domain property in Google Search Console to submit `https://cpppilot.com/sitemap.xml`, inspect the home page and representative error/guide pages, and review indexed URLs, Google-selected canonicals, queries, impressions, and clicks. Search Console data was not available during this review. A `site:` search alone is not an indexing audit.

References: [title links](https://developers.google.com/search/docs/appearance/title-link), [descriptions](https://developers.google.com/search/docs/appearance/snippet), [canonical URLs](https://developers.google.com/search/docs/crawling-indexing/consolidate-duplicate-urls), [breadcrumbs](https://developers.google.com/search/docs/appearance/structured-data/breadcrumb), [site names](https://developers.google.com/search/docs/appearance/site-names), [article data](https://developers.google.com/search/docs/appearance/structured-data/article).
