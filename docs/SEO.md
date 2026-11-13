# Website SEO

Reviewed on 12 November 2026. Website source: `server/CppPilot.Cloud`.

## Implemented

- Each of the 55 public pages has its own title and description, one H1, and a canonical URL without attribution parameters.
- Titles retain the diagnostic or task being explained and identify CppPilot. Long diagnostic names have concise search titles; the full message remains visible.
- The errors index explicitly names MSVC build errors in its H1.
- Known public paths redirect permanently to lowercase URLs without a trailing slash. GET and HEAD preserve query parameters such as `from=marketplace`. Unknown pages remain 404; API and sign-in paths are not normalized.
- The home page identifies CppPilot with WebSite, Organization, and SoftwareApplication data. No reviews or ratings are invented.
- Other public pages have BreadcrumbList data. The 41 technical articles include their canonical mainEntityOfPage, language, author, publisher, and modification date, matching the visible byline.
- Open Graph and Twitter metadata include the page title, description, image, and image alternative text. Articles use the Open Graph article type.
- The sitemap contains the public pages only. Account, sign-in, and checkout pages retain noindex metadata. The robots file limits crawling on alternate hosts and excludes service endpoints.
- The reference-page stylesheets are included only on errors, features, how-to guides, and getting started.

Dates are explicit editorial values, not generated from the request time. ContentDate selects the applicable date for each page family. The features, how-to guides, and getting-started pages were illustrated and expanded on 13 November 2026; their dates changed without advancing those of the unchanged error guides. Update the relevant date when content changes, not just to suggest freshness.

## Verification

The targeted SitePagesTests cover metadata uniqueness across the sitemap, valid JSON-LD, canonical URLs, article identity, breadcrumbs, and path normalization.

```powershell
dotnet test server/CppPilot.Cloud.Tests/CppPilot.Cloud.Tests.csproj --no-restore --filter FullyQualifiedName~SitePagesTests
```

Local HTTP checks also verified all 55 pages, GET/HEAD redirects with attribution parameters, unknown-guide 404s, and account-page noindex. These checks validate the implementation, not Google's indexing state.

## After deployment

Use the verified domain property in Google Search Console to submit `https://cpppilot.com/sitemap.xml`, inspect the home page and representative error/guide pages, and review indexed URLs, Google-selected canonicals, queries, impressions, and clicks. Search Console data was not available during this review. A `site:` search alone is not an indexing audit.

References: [title links](https://developers.google.com/search/docs/appearance/title-link), [descriptions](https://developers.google.com/search/docs/appearance/snippet), [canonical URLs](https://developers.google.com/search/docs/crawling-indexing/consolidate-duplicate-urls), [breadcrumbs](https://developers.google.com/search/docs/appearance/structured-data/breadcrumb), [site names](https://developers.google.com/search/docs/appearance/site-names), [article data](https://developers.google.com/search/docs/appearance/structured-data/article).
