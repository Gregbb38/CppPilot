using System.Text;
using System.Text.RegularExpressions;

namespace CppPilot.Cloud;

public static partial class SitePages
{
    // Kept separate from the shared site theme: reference pages have their own reading layout.
    private const string ErrorGuideStyles = """
        .reference-page{--bg:#fafaf9;--card:#fff;--text:#242833;--muted:#626875;--line:#e3e5e9;--accent:#6151ae}
        .reference-page header,.reference-page main,.reference-page footer{max-width:1280px;padding-left:32px;padding-right:32px}
        .reference-page header{border-bottom:1px solid var(--line);padding-top:22px;padding-bottom:22px}
        .reference-page header .brand{letter-spacing:-.5px}
        .reference-page a{text-underline-offset:4px}
        .reference-page a:focus-visible{outline:2px solid var(--accent);outline-offset:5px;border-radius:2px}
        .error-breadcrumb{display:flex;gap:12px;align-items:center;margin:30px 0 0;font:13px/1.5 Consolas,ui-monospace,monospace;color:var(--muted)}
        .error-breadcrumb a{text-decoration:none;color:var(--muted)}
        .error-hero{padding:38px 0 40px;border-bottom:1px solid var(--line)}
        .error-eyebrow{font-size:11px;line-height:1.5;font-weight:650;letter-spacing:1.5px;text-transform:uppercase;color:var(--muted);margin:0 0 16px}
        .error-eyebrow>span{padding:0 8px;color:#afb2bb}
        .error-hero h1{font-size:clamp(30px,3.8vw,49px);line-height:1.15;letter-spacing:-1.6px;font-weight:600;margin:0;max-width:1000px;text-wrap:balance}
        .error-code{display:block;font:500 15px/1.5 Consolas,ui-monospace,monospace;letter-spacing:.2px;color:var(--accent);margin-bottom:12px}
        .error-hero .lead{font-size:18px;line-height:1.8;max-width:880px;margin:22px 0 0}
        .error-hero .lead code{font-size:.85em}
        .diagnostic-output{margin-top:28px;border:1px solid #303b4e;border-radius:10px;background:#18212f;color:#e3e8f0;overflow:hidden;max-width:100%}
        .diagnostic-label{font:11px/1.5 Consolas,ui-monospace,monospace;letter-spacing:.5px;color:#afbacb;border-bottom:1px solid #303b4e;padding:10px 18px}
        .diagnostic-label:before{content:'';display:inline-block;width:6px;height:6px;background:#dfb373;border-radius:50%;margin-right:9px;vertical-align:1px}
        .diagnostic-output pre{margin:0;padding:17px 18px;background:transparent;border:0;border-radius:0;font-size:13px;line-height:1.8;white-space:pre-wrap;overflow-wrap:anywhere}
        .error-layout{display:grid;grid-template-columns:220px minmax(0,1fr);gap:48px;align-items:start;padding-top:36px}
        .error-sidebar{position:sticky;top:28px;max-height:calc(100vh - 56px);overflow:auto;scrollbar-width:thin}
        .error-sections{padding:4px 16px 0 0}
        .error-sections .error-eyebrow{margin-bottom:14px}
        .error-sections ol{list-style:none;padding:0;margin:0}
        .error-sections li{margin:0}
        .error-sections li a{display:grid;grid-template-columns:21px minmax(0,1fr);gap:10px;padding:10px 0;color:var(--muted);font-size:12px;line-height:1.6;text-decoration:none}
        .error-sections li a:hover{color:var(--accent)}
        .toc-number{font:11px/1.9 Consolas,ui-monospace,monospace;color:#9297a2}
        .error-back{display:flex;justify-content:space-between;margin-top:22px;padding-top:17px;border-top:1px solid var(--line);text-decoration:none;font-size:12px}
        .error-main{min-width:0}
        .examples-intro{margin:0 0 34px;padding-bottom:22px;border-bottom:1px solid var(--line)}
        .examples-intro .error-eyebrow{margin-bottom:6px}
        .examples-intro>p:last-child{font-size:14px;color:var(--muted);margin:0}
        .causes{list-style:none;padding:0;margin:0}
        .causes>li{margin:0 0 44px;padding-bottom:40px;border-bottom:1px solid var(--line);scroll-margin-top:28px}
        .cause-heading{display:flex;gap:14px;align-items:flex-start}
        .cause-number{flex-shrink:0;display:grid;place-items:center;width:30px;height:30px;border:1px solid var(--line);border-radius:8px;color:var(--accent);background:var(--card);font:12px/1 Consolas,ui-monospace,monospace;margin-top:1px}
        .cause-heading h2{font-size:23px;letter-spacing:-.5px;line-height:1.4;margin:0;font-weight:600;text-wrap:pretty}
        .causes>li>p{font-size:15px;line-height:1.85;margin:14px 0 20px;color:var(--muted)}
        .error-main p>code,.cause-heading code,.error-sections code{background:rgba(110,86,207,.065);padding:1px 4px;border-radius:4px;color:var(--text);overflow-wrap:anywhere}
        .error-example{margin:0;border:1px solid var(--line);border-radius:10px;overflow:hidden;background:var(--card)}
        .example-comparison{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));background:#111b29;color:#dde5f1}
        .example-pane{min-width:0;display:flex;flex-direction:column}
        .example-before{border-right:1px solid #2a3546}
        .example-pane h3{margin:0;border-bottom:1px solid #2a3546;padding:12px 17px;font:500 11px/1.5 Consolas,ui-monospace,monospace;letter-spacing:.4px;color:#c2cbd9;background:#182332}
        .example-pane h3:before{content:'';display:inline-block;width:6px;height:6px;border-radius:50%;margin-right:8px;background:#e6aa88;vertical-align:1px}
        .example-after h3:before{background:#80c8ad}
        .example-pane pre{margin:0;padding:16px 0 20px;flex:1;border:0;border-radius:0;background:transparent;white-space:pre;overflow-x:auto;font:12px/1.85 Consolas,ui-monospace,monospace;tab-size:4;scrollbar-width:thin;scrollbar-color:#4b596e #111b29}
        .example-pane pre code{display:block;font:inherit;counter-reset:code-line}
        .code-line{display:block;min-width:max-content;counter-increment:code-line;padding-right:18px;border-left:2px solid transparent}
        .code-line:before{content:counter(code-line);display:inline-block;width:30px;text-align:right;margin-right:16px;color:#6d7a90;font-size:10px;user-select:none}
        .example-before .line-change{background:rgba(230,170,136,.055);border-left-color:#bc856c}
        .example-after .line-change{background:rgba(128,200,173,.065);border-left-color:#65a28e}
        .syntax-comment{color:#8c9bb1;font-style:italic}.syntax-string{color:#a6d6b4}.syntax-keyword{color:#c5b6f1}.syntax-number{color:#e5bf94}.syntax-directive{color:#91bee7}
        .error-example figcaption{display:flex;gap:10px;align-items:baseline;margin:0;padding:13px 17px;font-size:12px;line-height:1.75;color:var(--muted);border-top:1px solid var(--line)}
        .error-video{margin-top:16px}.error-video video{display:block;width:100%;height:auto;aspect-ratio:16/9;background:#0b1220}
        .video-transcript{margin-top:10px;font-size:13px;line-height:1.75;color:var(--muted)}.video-transcript summary{cursor:pointer;color:var(--accent);font-size:12px}
        .video-transcript p{margin:8px 0 0}
        .example-note{flex-shrink:0;font:10px/1.5 Consolas,ui-monospace,monospace;color:var(--accent);text-transform:uppercase;letter-spacing:.5px}
        .error-workflow{border:1px solid var(--line);border-radius:10px;padding:24px 28px;background:var(--card);margin:0 0 36px}
        .error-workflow .error-eyebrow{margin-bottom:10px}.error-workflow h2{margin:0 0 12px;font-size:21px;letter-spacing:-.4px}
        .error-workflow p:not(.error-eyebrow){font-size:14px;line-height:1.8;color:var(--muted)}
        .error-marketplace{font-size:12px}.error-related .error-eyebrow{margin-bottom:6px}.error-related{padding-bottom:24px}
        .error-related p:last-child{margin-top:0;font:13px/1.8 Consolas,ui-monospace,monospace}
        .error-index .error-hero{padding:60px 0 40px}.error-index .error-hero h1{font-size:clamp(34px,4.5vw,54px)}
        .error-meta{font:12px/1.5 Consolas,ui-monospace,monospace;color:var(--muted);margin:25px 0 0}.error-meta span{padding:0 10px;color:#afb2bb}
        .error-index>h2{font-size:20px;font-weight:600;letter-spacing:-.3px;margin:36px 0 16px}
        .error-index a.guide{display:flex;align-items:baseline;gap:16px;border-radius:8px;padding:18px;transition:border-color .15s,background .15s}
        .error-index a.guide h3{font:500 14px/1.5 Consolas,ui-monospace,monospace;white-space:nowrap;margin:0}
        .error-index a.guide p{font-size:13px;line-height:1.6}.error-index a.guide:hover{background:rgba(110,86,207,.035)}
        @media(prefers-color-scheme:dark){
          .reference-page{--bg:#171b23;--card:#1e2430;--text:#e5e8ef;--muted:#a4adbc;--line:#303847;--accent:#b5a6ec}
          .cause-number{background:#202735}.error-main p>code,.cause-heading code,.error-sections code{background:rgba(181,166,236,.08)}
          .diagnostic-output{border-color:#354156}.error-index a.guide:hover{background:rgba(181,166,236,.05)}
        }
        @media(max-width:1000px){
          .error-layout{grid-template-columns:180px minmax(0,1fr);gap:28px}.example-comparison{grid-template-columns:1fr}
          .example-before{border-right:0;border-bottom:1px solid #2a3546}.error-hero h1{font-size:37px}
        }
        @media(max-width:760px){
          .reference-page header,.reference-page main,.reference-page footer{padding-left:20px;padding-right:20px}
          .reference-page header nav{gap:8px 14px;font-size:13px}.error-breadcrumb{margin-top:22px}
          .error-hero{padding:28px 0}.error-hero h1{font-size:30px;letter-spacing:-.8px}.error-hero .lead{font-size:16px;line-height:1.8}
          .error-layout{display:block;padding-top:24px}.error-sidebar{position:static;max-height:none;margin-bottom:30px}
          .error-sections{padding:0 0 22px;border-bottom:1px solid var(--line)}.error-sections li a{padding:7px 0;font-size:13px}
          .error-back{margin-top:14px;padding-top:14px}.cause-heading{gap:12px}.cause-heading h2{font-size:21px}
          .examples-intro{margin-bottom:26px}.causes>li{padding-bottom:30px;margin-bottom:30px}.error-workflow{padding:22px}
          .error-index .error-hero{padding:38px 0 28px}.error-example figcaption{display:block}.example-note{display:block;margin-bottom:4px}
        }
        @media(prefers-reduced-motion:reduce){.error-index a.guide{transition:none}}
        """;

    private static readonly Regex ExampleTokens = new(
        """(?<comment>//.*$)|(?<string>R"\(.*?\)"|(?:L|u8)?"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*')|(?<directive>\#\s*\w+)|(?<keyword>\b(?:alignas|auto|bool|char|class|const|constexpr|default|delete|double|else|enum|extern|false|float|for|if|inline|int|long|namespace|nullptr|override|private|public|return|short|signed|sizeof|static|static_cast|struct|template|this|throw|true|typename|unsigned|using|virtual|void|while)\b)|(?<number>\b(?:0x[0-9a-fA-F]+|\d+(?:\.\d+)?)\b)""",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static string FormatExampleCode(string source, string counterpart)
    {
        var otherLines = counterpart.Split('\n').Select(line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        var html = new StringBuilder();
        foreach (var line in source.Split('\n'))
        {
            var changed = !string.IsNullOrWhiteSpace(line) && !otherLines.Contains(line.Trim());
            html.Append(changed ? "<span class=\"code-line line-change\">" : "<span class=\"code-line\">");
            var position = 0;
            foreach (Match token in ExampleTokens.Matches(line))
            {
                html.Append(Encode(line[position..token.Index]));
                var kind = token.Groups["comment"].Success ? "comment" : token.Groups["string"].Success ? "string"
                    : token.Groups["directive"].Success ? "directive" : token.Groups["keyword"].Success ? "keyword" : "number";
                html.Append("<span class=\"syntax-").Append(kind).Append("\">").Append(Encode(token.Value)).Append("</span>");
                position = token.Index + token.Length;
            }
            html.Append(Encode(line[position..])).Append("</span>");
        }
        return html.ToString();
    }
}
