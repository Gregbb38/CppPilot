namespace CppPilot.Cloud;

public static partial class SitePages
{
    private const string DocumentationStyles = """
        .documentation-search{margin:26px 0 18px;max-width:900px}
        .search-label{display:block;font-size:12px;font-weight:600;color:var(--muted);margin-bottom:9px}
        .search-input-row{display:flex;gap:9px}
        .search-input-row input{flex:1;min-width:0;padding:15px 17px;border:1px solid var(--line);border-radius:8px;background:var(--card);color:var(--text);font:15px/1.5 system-ui,sans-serif}
        .search-input-row input:focus{outline:2px solid var(--accent);outline-offset:2px}
        .search-input-row button{flex-shrink:0;border:0;border-radius:8px;padding:13px 21px;color:#fff;background:#6151ae;font:600 14px/1.5 system-ui,sans-serif;cursor:pointer}
        .search-input-row button:hover{background:#514295}.search-input-row button:focus-visible{outline:2px solid var(--accent);outline-offset:3px}
        .search-input-row button span{margin-left:15px}.search-filters{display:flex;gap:15px;flex-wrap:wrap;margin-top:17px}
        .search-filters label{flex:1;min-width:170px;font-size:11px;color:var(--muted)}
        .search-filters select{display:block;width:100%;margin-top:6px;border:1px solid var(--line);border-radius:6px;padding:10px 11px;background:var(--card);color:var(--text);font:13px/1.5 system-ui,sans-serif}
        .documentation-page .error-hero{padding:48px 0 32px}.documentation-page .error-hero h1{max-width:1000px}
        .search-suggestions{display:flex;align-items:center;flex-wrap:wrap;gap:8px 15px;font-size:12px;margin:24px 0 40px}
        .search-suggestions>span{font:10px/1.5 Consolas,ui-monospace,monospace;color:var(--muted);margin-right:6px}
        .search-suggestions a{text-decoration:none;border-bottom:1px solid var(--line);padding-bottom:2px}
        .documentation-intro{margin:36px 0 24px}.documentation-intro .error-eyebrow{margin-bottom:8px}
        .documentation-intro h2{font-size:26px;font-weight:600;letter-spacing:-.7px;margin:0 0 10px}
        .documentation-intro>p:last-child{font-size:14px;line-height:1.8;color:var(--muted);max-width:800px;margin:0}
        .documentation-areas{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:18px}
        .documentation-area{padding:23px;border:1px solid var(--line);border-radius:10px;background:var(--card);display:flex;flex-direction:column;scroll-margin-top:24px}
        .area-heading{display:flex;gap:14px;align-items:center}.area-heading h2{font-size:19px;font-weight:600;line-height:1.4;margin:0;letter-spacing:-.4px}
        .area-icon{color:var(--accent);flex-shrink:0;display:inline-grid;place-items:center;width:45px;height:42px;background:rgba(110,86,207,.05);border-radius:8px}
        .area-icon svg{width:39px;height:32px}.documentation-area>p{font-size:13px;line-height:1.8;color:var(--muted);margin:16px 0}
        .documentation-area ul{list-style:none;padding:0;margin:0 0 22px}.documentation-area li{font-size:13px;line-height:1.7;border-top:1px solid var(--line);padding:11px 0}
        .documentation-area li a{text-decoration:none}.documentation-area li a:hover{text-decoration:underline}
        .external-reference{display:block;font:9px/1.5 Consolas,ui-monospace,monospace;color:var(--muted);margin-top:3px}
        .area-search{font-size:12px;text-decoration:none;margin-top:auto}.area-search:hover{text-decoration:underline}
        .documentation-standards{display:grid;grid-template-columns:1fr 1fr;gap:40px;border-top:1px solid var(--line);margin:42px 0 0;padding:28px 0}
        .documentation-standards h2{font-size:21px;letter-spacing:-.4px;margin:0 0 12px;font-weight:600}
        .documentation-standards p:not(.error-eyebrow){font-size:14px;line-height:1.8;color:var(--muted)}.documentation-standards a{font-size:13px}
        .home-page .hero{max-width:900px;padding:48px 0 18px}.home-page .hero h1{font-size:clamp(34px,4.7vw,51px);line-height:1.15;font-weight:600;letter-spacing:-1.5px;margin:0 0 20px}
        .home-page .hero .lead{line-height:1.8;max-width:820px;font-size:18px}.home-page .error-eyebrow{font-size:11px;letter-spacing:1.5px;text-transform:uppercase;color:var(--muted)}
        .home-page .hero>p:last-child{font-size:13px;margin:20px 0 0}.home-link-separator{margin:0 12px;color:var(--muted)}
        .home-documentation{border-bottom:1px solid var(--line);padding-bottom:24px;margin-bottom:36px}
        .home-documentation-links{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:12px}
        .home-documentation-links>a{display:flex;align-items:center;gap:12px;border:1px solid var(--line);border-radius:8px;padding:16px;background:var(--card);color:var(--text);text-decoration:none;font-size:13px}
        .home-documentation-links>a>span:last-child{margin-left:auto;color:var(--accent)}.home-documentation-links>a:hover{border-color:var(--accent)}
        .home-documentation>p{font-size:13px}.search-page{max-width:1000px;margin:0 auto}.search-page .error-hero h1{font-size:40px}
        .search-results-header{display:flex;gap:20px;align-items:baseline;justify-content:space-between;margin:22px 0;font-size:13px;color:var(--muted);overflow-wrap:anywhere}
        .search-results-header p{margin:0}.search-results-header a{flex-shrink:0;font-size:12px}
        .search-results{list-style:none;padding:0;margin:0}.search-result{padding:23px 0;border-bottom:1px solid var(--line)}
        .result-meta{display:flex;gap:12px;flex-wrap:wrap;font:10px/1.6 Consolas,ui-monospace,monospace;color:var(--muted);margin-bottom:8px}
        .result-meta>span:first-child{color:var(--accent)}.search-result h2{font-size:21px;font-weight:600;line-height:1.5;letter-spacing:-.3px;margin:0 0 8px}
        .search-result h2 a{text-decoration:none}.search-result h2 a:hover{text-decoration:underline}.search-result>p{font-size:14px;line-height:1.8;color:var(--muted);margin:0;max-width:850px}
        .search-pagination{display:flex;justify-content:center;gap:26px;align-items:center;margin:30px 0;font-size:13px}.search-pagination span{color:var(--muted)}
        .search-empty{padding:26px;border:1px solid var(--line);border-radius:9px;background:var(--card)}.search-empty h2{font-size:23px;margin-top:0}.search-empty p{font-size:14px;line-height:1.8;color:var(--muted)}
        .reference-context{display:grid;grid-template-columns:1fr 1fr;gap:16px;margin:20px 0 0;border-top:1px solid var(--line);padding-top:15px;max-width:920px}
        .reference-context span{display:block;font:10px/1.5 Consolas,ui-monospace,monospace;color:var(--muted);margin-bottom:5px}
        .reference-context strong{font-size:12px;line-height:1.7;font-weight:500;display:block;color:var(--text)}
        .reference-scope-note{font-size:11px;line-height:1.8;color:var(--muted);max-width:920px;margin:13px 0 0}
        .reference-sources{margin:0 0 34px;padding-bottom:28px;border-bottom:1px solid var(--line)}.reference-sources .error-eyebrow{margin-bottom:8px}
        .reference-sources h2{font-size:22px;letter-spacing:-.4px;margin:0 0 14px}.reference-sources ul{padding-left:18px;font-size:13px;line-height:1.9}
        .reference-sources p:last-child{font-size:12px;line-height:1.8;color:var(--muted)}
        @media(max-width:1050px){.documentation-areas{grid-template-columns:repeat(2,minmax(0,1fr))}.home-documentation-links{grid-template-columns:repeat(2,minmax(0,1fr))}}
        @media(max-width:650px){.documentation-areas,.documentation-standards,.home-documentation-links{grid-template-columns:1fr}.documentation-standards{gap:24px}
          .documentation-page .error-hero{padding-top:32px}.search-input-row button{padding:12px 14px}.search-input-row button span{display:none}
          .search-input-row input{font-size:16px;padding:12px}.search-filters{gap:12px}.search-filters label{min-width:100%}
          .search-results-header{display:block}.search-results-header a{display:block;margin-top:8px}.search-page .error-hero h1{font-size:30px}
          .reference-context{grid-template-columns:1fr}.home-page .hero{padding-top:30px}.home-link-separator{margin:0 7px}}
        """;
}
