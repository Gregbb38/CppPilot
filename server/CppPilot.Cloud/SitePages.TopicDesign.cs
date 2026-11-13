namespace CppPilot.Cloud;

public static partial class SitePages
{
    private const string TopicStyles = """
        .topic-guide .error-hero h1,.start-guide .error-hero h1{max-width:1000px}
        .topic-section{margin-bottom:42px;padding-bottom:36px;border-bottom:1px solid var(--line);scroll-margin-top:28px}
        .topic-section>p,.topic-section>ul,.topic-section>ol{font-size:15px;line-height:1.85;color:var(--muted)}
        .topic-section li{margin:8px 0}.topic-section>p strong,.topic-section li strong{color:var(--text);font-weight:600}
        .topic-section .cause-heading{margin-bottom:18px}
        .workflow-figure,.parallel-figure,.settings-figure{margin:0 0 32px;padding:22px 24px;border:1px solid var(--line);border-radius:12px;background:var(--card)}
        .workflow-figure>figcaption,.parallel-figure>figcaption,.settings-figure>figcaption{margin-bottom:20px}
        .workflow-figure>figcaption>strong,.parallel-figure>figcaption>strong,.settings-figure>figcaption>strong{display:block;font-size:17px;line-height:1.5;font-weight:600;letter-spacing:-.2px}
        .workflow-figure .error-eyebrow,.parallel-figure .error-eyebrow,.settings-figure .error-eyebrow{display:block;margin-bottom:7px}
        .workflow-diagram{display:flex;list-style:none;margin:0;padding:0;gap:20px}
        .workflow-diagram>li{flex:1;min-width:0;position:relative;border:1px solid var(--line);border-radius:8px;padding:14px 12px;background:var(--bg);margin:0}
        .workflow-diagram>li:not(:last-child):after{content:'\2192';position:absolute;right:-17px;top:50%;transform:translateY(-50%);color:var(--muted);font-size:14px}
        .workflow-number{display:block;font:10px/1.5 Consolas,ui-monospace,monospace;color:var(--accent);margin-bottom:10px}
        .workflow-diagram strong{display:block;font-size:13px;font-weight:600;margin-bottom:5px;color:var(--text)}
        .workflow-diagram>li>span:last-child{display:block;font-size:11px;line-height:1.6;color:var(--muted)}
        .workflow-caption{font-size:12px;line-height:1.8;color:var(--muted);margin:18px 0 0}
        .topic-example{margin-top:24px}.product-screenshot{margin:24px 0 0}.product-screenshot .shot{box-shadow:0 8px 22px rgba(0,0,0,.08)}
        .product-screenshot>figcaption{font-size:12px;line-height:1.7;color:var(--muted);margin-top:10px}
        .compile-row{display:grid;grid-template-columns:65px minmax(0,1fr);gap:14px;align-items:start;margin-top:20px;font:12px/1.7 Consolas,ui-monospace,monospace}
        .compile-row>span{padding-top:5px;color:var(--muted)}
        .compile-lanes{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:5px}
        .compile-lanes>span{padding:5px 8px;background:rgba(110,86,207,.1);border-left:2px solid var(--accent);border-radius:3px;overflow-wrap:anywhere;color:var(--text)}
        .serial>span:nth-child(2){grid-column:2}.serial>span:nth-child(3){grid-column:3}
        .parallel>span{grid-column:1;background:rgba(65,142,112,.1);border-color:#418e70}
        .parallel-figure{margin-top:24px}.table-scroll{overflow-x:auto}.settings-figure{margin-top:24px}
        .settings-figure table{border-collapse:collapse;width:100%;font-size:13px;line-height:1.7;text-align:left}
        .settings-figure th{font-size:11px;letter-spacing:.4px;color:var(--muted);font-weight:500;padding:0 12px 12px 0}
        .settings-figure td{padding:12px 12px 12px 0;border-top:1px solid var(--line);white-space:nowrap}
        .settings-figure code{font-size:12px}
        .topic-index .error-hero{padding:50px 0 36px;margin-bottom:30px}
        .topic-index .topic-cards{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:18px}
        .topic-index a.topic-card{display:flex;gap:22px;align-items:flex-start;padding:24px;border-radius:10px;transition:border-color .15s}
        .topic-card-art{flex-shrink:0;display:grid;place-items:center;width:82px;height:76px;border-radius:10px;background:rgba(110,86,207,.055);color:var(--accent)}
        .topic-card-art svg{width:70px;height:52px}.topic-card .error-eyebrow{font-size:9px;margin:0 0 6px}
        .topic-card h2{font-size:19px;line-height:1.4;letter-spacing:-.4px;margin:0 0 9px}
        .topic-card p:not(.error-eyebrow){font-size:13px;line-height:1.7}.topic-card .card-read{display:block;font-size:12px;color:var(--accent);margin-top:14px}
        .readiness-grid,.provider-options{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:14px;margin:20px 0}
        .readiness-grid>div,.provider-option{border:1px solid var(--line);border-radius:9px;padding:19px;background:var(--card)}
        .readiness-grid h3,.provider-option h3{font-size:16px;margin:0 0 9px;font-weight:600}
        .readiness-grid p,.provider-option p{font-size:13px;color:var(--muted);line-height:1.75;margin:0}
        .provider-option .provider-label{font:10px/1.5 Consolas,ui-monospace,monospace;color:var(--accent);margin-bottom:10px}
        .provider-option a{display:inline-block;font-size:12px;margin-top:15px}.provider-option p+p{margin-top:9px}
        .provider-route{border:1px solid var(--line);border-radius:10px;padding:22px 24px;margin:20px 0;background:var(--card);scroll-margin-top:24px}
        .provider-route h3{font-size:18px;margin:0 0 12px;letter-spacing:-.3px}.provider-route p,.provider-route li{font-size:14px;line-height:1.8;color:var(--muted)}
        .provider-route ol{padding-left:22px}.provider-route li{margin:10px 0}
        .route-check{border-top:1px solid var(--line);padding-top:12px;margin-bottom:0}.route-check strong{color:var(--text)}
        .start-guide .provider-options{grid-template-columns:1fr}.start-guide .provider-option{display:grid;grid-template-columns:140px minmax(0,1fr);gap:5px 16px}
        .start-guide .provider-label{grid-column:1;grid-row:1}.start-guide .provider-option h3{grid-column:1;grid-row:2/4}
        .start-guide .provider-option>p:not(.provider-label),.start-guide .provider-option>a{grid-column:2;margin:0}
        .start-guide .provider-option>a{margin-top:7px}
        .troubleshooting{margin:22px 0}.troubleshooting details{border-radius:8px;padding:15px 18px}.troubleshooting summary{font-size:14px}
        .troubleshooting details p{font-size:14px;line-height:1.85;color:var(--muted)}
        .next-actions{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;margin-top:18px}
        .next-actions a{border:1px solid var(--line);padding:15px 18px;border-radius:8px;background:var(--card);text-decoration:none;font-size:14px}
        .next-actions a>span{display:block;margin-top:5px;font-size:12px;color:var(--muted)}
        @media(max-width:1100px){.workflow-diagram{gap:16px}.workflow-diagram>li{padding:12px 9px}.workflow-diagram>li:not(:last-child):after{right:-14px}}
        @media(max-width:1000px){.topic-index a.topic-card{gap:16px;padding:20px}.topic-card-art{width:62px;height:64px}.topic-card-art svg{width:55px;height:45px}.readiness-grid{grid-template-columns:1fr}}
        @media(max-width:650px){
          .workflow-figure,.parallel-figure,.settings-figure{padding:18px}.workflow-diagram{flex-direction:column;gap:16px}
          .workflow-diagram>li{display:grid;grid-template-columns:22px minmax(0,1fr);gap:3px 10px;padding:12px}
          .workflow-number{grid-row:1/3;margin:2px 0}.workflow-diagram>li>span:last-child{grid-column:2}
          .workflow-diagram>li:not(:last-child):after{content:'\2193';right:auto;left:22px;top:auto;bottom:-18px;transform:none}
          .topic-index .topic-cards{grid-template-columns:1fr}.topic-index .error-hero{padding:34px 0 28px}
          .provider-options,.next-actions{grid-template-columns:1fr}.start-guide .provider-option{display:block}
          .start-guide .provider-option>p:not(.provider-label){margin:9px 0}.provider-route{padding:20px}
          .compile-row{grid-template-columns:1fr;gap:6px}.topic-section{margin-bottom:30px;padding-bottom:28px}
        }
        @media(prefers-color-scheme:dark){.topic-card-art{background:rgba(181,166,236,.07)}.compile-lanes>span{background:rgba(181,166,236,.1)}.parallel>span{background:rgba(128,200,173,.12)}}
        @media(prefers-reduced-motion:reduce){.topic-index a.topic-card{transition:none}}
        """;
}
