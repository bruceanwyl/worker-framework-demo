using System.Net;
using System.Text;
using WorkerFramework.Configuration;
using WorkerFramework.FileJobs;
using WorkerFramework.Hosting;

namespace WorkerDemo.Dashboard;

internal sealed record DashboardView(WorkerDefinition Definition, WorkerPaths Paths,
    WorkerSnapshot? Snapshot, FileJob[] Jobs);

/// <summary>Renders the real worker and job snapshots as a responsive, self-contained status dashboard.</summary>
internal static class DashboardRenderer
{
    public static string Render(DashboardView[] views)
    {
        var jobs = views.SelectMany(v => v.Jobs).ToArray();
        var now = DateTimeOffset.UtcNow;
        var html = new StringBuilder();
        html.Append("""
<!DOCTYPE html><html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Worker Framework | Operations</title>
<style>
:root{color-scheme:light;--ink:#142e36;--muted:#627984;--bg:#eef3f4;--card:#fff;--border:#d6e2e5;--teal:#167d75;--teal-bg:#e5f5f1;--amber:#9a5a05;--amber-bg:#fff2d8;--red:#aa3445;--red-bg:#fce9ec}
*{box-sizing:border-box}body{margin:0;font:15px/1.5 -apple-system,BlinkMacSystemFont,"Segoe UI",sans-serif;background:var(--bg);color:var(--ink)}
header{background:#153941;color:#fff;border-bottom:4px solid #29b1a5;padding:28px 25px}header>div,main,footer{max-width:1330px;margin:0 auto}
.eyebrow{font-size:11px;font-weight:800;letter-spacing:.17em;text-transform:uppercase;color:#75dacf}h1{font-size:clamp(25px,4vw,39px);line-height:1.15;margin:6px 0 7px;letter-spacing:-.035em}
header p{margin:0;color:#c4dedf}.topline{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:12px}
.live{display:inline-flex;gap:8px;align-items:center;border:1px solid #6c9fa0;border-radius:20px;padding:7px 13px;font-size:12px;color:#e6ffff}
.dot{width:8px;height:8px;border-radius:100%;background:#6ce6c7;box-shadow:0 0 0 3px #2b5d5a}
main{padding:23px 20px}.intro{display:flex;align-items:baseline;justify-content:space-between;gap:12px;flex-wrap:wrap}h2{margin:0 0 10px;font-size:19px;letter-spacing:-.02em}h3{margin:0;font-size:17px}
.showcase{margin-bottom:24px}.showcase>p{margin:0 0 14px;color:var(--muted);max-width:94ch}.architecture{display:grid;gap:8px;grid-template-columns:1fr;margin:12px 0}.arch-step{min-width:0;border:1px solid var(--border);border-radius:9px;background:#f5f9fa;padding:11px 12px}.arch-step b{display:block;color:var(--teal);font-size:13px}.arch-step span{font-size:12px;color:var(--muted);display:block;margin-top:3px}.proof-guide{font-size:13px;margin:12px 0 0;border-top:1px solid var(--border);padding-top:12px}.proof-guide summary{font-size:14px}.proof-grid{display:grid;gap:8px;margin-top:10px}.case{border-left:3px solid var(--border);padding:3px 9px;background:#f5f9fa}.case.good{border-color:var(--teal)}.case.warn{border-color:#d69937}.case.bad{border-color:#d36072}.case b{display:block;font-size:12px}.case span{font-size:12px;color:var(--muted)}.boundary{margin:10px 0 0;font-size:12px;color:var(--muted)}.small{font-size:12px;color:var(--muted)}.stats{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:10px;margin:12px 0 24px}
.stat,.worker,.panel{background:var(--card);border:1px solid var(--border);border-radius:13px;box-shadow:0 2px 5px #14394208}.stat{padding:15px}
.stat span{font-size:11px;font-weight:750;text-transform:uppercase;letter-spacing:.06em;color:var(--muted);display:block}.stat strong{font-size:30px;line-height:1.3;font-variant-numeric:tabular-nums}
.stat.good{border-top:3px solid var(--teal)}.stat.warn{border-top:3px solid #d69937}.stat.bad{border-top:3px solid #d36072}
.worker-grid{display:grid;gap:14px;margin-bottom:26px}.worker{padding:18px}.worker-head{display:flex;justify-content:space-between;align-items:flex-start;gap:8px}
.badge{display:inline-block;white-space:nowrap;border-radius:14px;padding:4px 9px;font-size:11px;font-weight:750;background:#e5edf1;color:#3a5965;text-transform:uppercase;letter-spacing:.025em}.badge.Completed,.badge.Listening{background:var(--teal-bg);color:var(--teal)}.badge.Duplicate{background:#e8e9f8;color:#4f4f9c}.badge.Retrying,.badge.Processing,.badge.Claimed{background:var(--amber-bg);color:var(--amber)}.badge.Quarantined,.badge.Faulted{background:var(--red-bg);color:var(--red)}
.path{padding:10px 0;color:var(--muted);font-size:12px;overflow-wrap:anywhere}.flow{display:flex;gap:5px;flex-wrap:wrap;align-items:center;margin:10px 0 14px}.node{border:1px solid var(--border);border-radius:6px;padding:5px 8px;background:#f3f8f9;font-size:12px;font-weight:650}.node.on{border-color:#2ca99d;background:var(--teal-bg);color:var(--teal)}.arrow{color:#91a9ad}.branches{display:flex;flex-wrap:wrap;gap:6px;margin:0 0 10px}.branch{border:1px dashed var(--border);border-radius:6px;padding:4px 8px;font-size:11px;color:var(--muted)}.branch.active{background:var(--amber-bg);border-color:#d69937;color:var(--amber)}.branch.error{background:var(--red-bg);border-color:#d36072;color:var(--red)}
.kpis{display:flex;flex-wrap:wrap;gap:14px;padding-top:10px;border-top:1px solid var(--border);font-size:12px;color:var(--muted)}.kpis b{color:var(--ink);font-variant-numeric:tabular-nums}.last{margin:10px 0 0;font-size:12px;color:var(--muted);overflow-wrap:anywhere}
.panel{padding:16px;margin-bottom:20px}.tablewrap{overflow-x:auto}table{width:100%;border-collapse:collapse;text-align:left;font-size:13px}th{font-size:11px;text-transform:uppercase;letter-spacing:.06em;color:var(--muted);font-weight:750;text-align:left}td,th{padding:10px 8px;border-bottom:1px solid #e5edef;vertical-align:top}td{min-width:75px}td:first-child{overflow-wrap:anywhere}tr:last-child td{border-bottom:0}
.jobname{font-weight:700}.mono{font-family:ui-monospace,monospace;font-size:11px;color:var(--muted)}details{font-size:12px;margin-top:5px}summary{cursor:pointer;color:var(--teal);font-weight:650}summary:focus-visible{outline:2px solid #25a497;outline-offset:2px}details ol{padding-left:18px;margin:5px 0}li{margin:3px 0}
.history{display:grid;gap:8px}.event{display:flex;align-items:baseline;gap:8px;flex-wrap:wrap;padding:7px 0;border-bottom:1px solid var(--border);font-size:12px}
footer{padding:0 20px 26px;color:var(--muted);font-size:12px}.toolbar{display:flex;gap:8px;align-items:center}.toolbar button{padding:6px 10px;font:inherit;font-size:12px;background:white;border:1px solid #bccfd2;border-radius:6px;color:var(--ink);cursor:pointer}button:focus-visible{outline:2px solid var(--teal);outline-offset:2px}
@media(min-width:700px){.architecture{grid-template-columns:repeat(4,minmax(0,1fr))}.proof-grid{grid-template-columns:repeat(3,minmax(0,1fr))}.stats{grid-template-columns:repeat(5,1fr)}.worker-grid{grid-template-columns:1fr 1fr}.stat{padding:17px}.panel{padding:19px}}
@media(prefers-reduced-motion:reduce){*{scroll-behavior:auto}}
</style></head><body><header><div><div class="topline"><div><div class="eyebrow">Portfolio / systems engineering</div><h1>Worker Framework</h1><p>Configurable file pipelines · .NET 10 · Durable recovery</p></div><div class="live"><span class="dot"></span> Local runtime snapshot</div></div></div></header><main>
""");
        html.Append("""
<section class="panel showcase" aria-labelledby="about">
<div class="eyebrow" style="color:var(--teal)">Architecture showcase · .NET 10</div>
<h2 id="about">What this demo proves</h2>
<p>One reusable framework runs two independently configured CSV workers inside a .NET Generic Host.
Their business logic is interchangeable; the framework owns asynchronous state transitions, safe file claims,
persistent retries, recovery, duplicate prevention and quarantine. The operations below are real, not simulated counters.</p>
<div class="architecture" aria-label="Architecture layers, read left to right">
<div class="arch-step"><b>01 · Configure</b><span>JSON selects a registered worker, input/output folders, file mask and retry policy.</span></div>
<div class="arch-step"><b>02 · Orchestrate</b><span>Generic Host supervises workers; a single-reader channel serializes state changes without dedicated threads.</span></div>
<div class="arch-step"><b>03 · Transform</b><span>The shared pipeline claims files and invokes IFileWorker: normalized records or aggregate totals.</span></div>
<div class="arch-step"><b>04 · Commit &amp; observe</b><span>Atomic manifests, content-keyed output, archive/quarantine and the read-only dashboard.</span></div>
</div>
<details class="proof-guide"><summary>Explore the five demo scenarios and how to read the evidence</summary>
<p>Each worker receives five fictional inventory files. The expected results below describe the initial fixture; the live totals and job journal reflect whatever has actually been processed.</p>
<div class="proof-grid">
<div class="case good"><b>Normal input</b><span>Publishes valid JSON and archives the source.</span></div>
<div class="case"><b>Identical content</b><span>One output per worker/content key; the duplicate records zero transform attempts.</span></div>
<div class="case good"><b>Recoverable failure (retry-)</b><span>Two transient failures, persisted retry history, success on attempt three.</span></div>
<div class="case bad"><b>Invalid input (invalid-)</b><span>Quarantine on the first attempt, without retrying bad data.</span></div>
<div class="case bad"><b>Exhausted retry (fail-)</b><span>Three failed attempts lead to quarantine; other work continues.</span></div>
<div class="case warn"><b>Stop &amp; restart</b><span>Restart without reseeding; manifests retain pending attempts. Already committed output is reused.</span></div>
</div>
<p class="boundary">For the original ten-file run: 4 published, 2 duplicate, 4 quarantined. Expand History on a journal row to inspect its actual events, and compare the recent worker state transitions. Restart recovery and concurrent event ordering are covered in the repository verification notes.</p>
</details>
<p class="boundary">Scope: local trusted filesystem, no external side effects or distributed exactly-once guarantee. A pre-publication interruption can replay a pure transformation. Architecture and test evidence: README.md, docs/design.md and docs/verification.md in the repository.</p>
</section>
""");
        html.Append("<div class='intro'><h2>Processing overview</h2><div class='toolbar'><span class='small'>Updated ");
        html.Append(E(now.ToString("yyyy-MM-dd HH:mm:ss 'UTC'")));
        html.Append("</span><button id='refresh' type='button' onclick='location.reload()'>Refresh</button><button id='live' type='button' aria-pressed='false'>Auto-refresh off</button></div></div><div class='stats'>");
        Stat("Workers", views.Length, "");
        Stat("Published", jobs.Count(j => j.Status == JobStatus.Completed), "good");
        Stat("Deduplicated", jobs.Count(j => j.Status == JobStatus.Duplicate), "");
        Stat("Retrying", jobs.Count(j => j.Status == JobStatus.Retrying), "warn");
        Stat("Quarantined", jobs.Count(j => j.Status == JobStatus.Quarantined), "bad");
        html.Append("</div><h2>Worker instances</h2><div class='worker-grid'>");
        foreach (var view in views) {
            var state = view.Snapshot?.Phase.ToString() ?? "Starting";
            html.Append("<section class='worker'><div class='worker-head'><div><h3>");
            html.Append(E(view.Definition.Name));
            html.Append("</h3><div class='small'>");
            html.Append(E(view.Definition.Kind == "normalize" ? "CSV → item JSON" : "CSV → aggregate JSON"));
            html.Append("</div></div>");
            Badge(state);
            html.Append("</div><div class='path'>Inbox: <b>");
            html.Append(E(view.Definition.InputFolder));
            html.Append("</b> · Output: <b>");
            html.Append(E(view.Definition.OutputFolder));
            html.Append("</b></div><div class='flow' aria-label='File pipeline'>");
            foreach (var (label, active) in new[] {
                ("Inbox", state is "Listening" or "Starting"), ("Claim", false),
                ("Transform", state == "Processing"),
                ("Publish", state == "Completed"), ("Archive", state is "Completed" or "Duplicate")
            }) {
                if (label != "Inbox") { html.Append("<span class='arrow' aria-hidden='true'>→</span>"); }
                html.Append(active ? "<span class='node on'>" : "<span class='node'>");
                html.Append(E(label)); html.Append("</span>");
            }
            html.Append("</div><div class='branches'><span class='branch");
            if (state == "Retrying") { html.Append(" active"); }
            html.Append("'>↺ Transient failure → retry</span><span class='branch");
            if (state == "Quarantined") { html.Append(" error"); }
            html.Append("'>↳ Invalid / exhausted → quarantine</span></div><div class='kpis'><span>Poll <b>");
            html.Append(view.Definition.PollIntervalSeconds);
            html.Append("s</b></span><span>Retry base <b>");
            html.Append(view.Definition.RetryIntervalSeconds);
            html.Append("s</b></span><span>Max attempts <b>");
            html.Append(view.Definition.MaxAttempts);
            html.Append("</b></span><span>Jobs <b>");
            html.Append(view.Jobs.Length);
            html.Append("</b></span></div><p class='last'>");
            html.Append(view.Snapshot?.LastJob is { } update
                ? E($"Last: {update.Name} · {update.Status} · {update.Detail}") : "Waiting for files.");
            html.Append("</p></section>");
        }
        html.Append("</div><section class='panel'><div class='intro'><h2>Durable job journal</h2><span class='small'>Expand a row to inspect its actual history</span></div><div class='tablewrap'><table><thead><tr><th>Input file / worker</th><th>Status</th><th>Attempts</th><th>Latest event</th><th>Output key</th></tr></thead><tbody>");
        foreach (var job in jobs.OrderByDescending(j => j.History.LastOrDefault()?.At).Take(100)) {
            html.Append("<tr><td><div class='jobname'>"); html.Append(E(job.OriginalName));
            html.Append("</div><div class='small'>"); html.Append(E(job.Worker));
            html.Append("</div><details><summary>History ("); html.Append(job.History.Count);
            html.Append(")</summary><ol>");
            foreach (var entry in job.History) {
                html.Append("<li>"); html.Append(E($"{entry.At:HH:mm:ss} · {entry.Status}: {entry.Detail}"));
                html.Append("</li>");
            }
            html.Append("</ol></details></td><td>"); Badge(job.Status.ToString());
            html.Append("</td><td>"); html.Append(job.Attempts);
            html.Append("</td><td>"); html.Append(E(job.History.LastOrDefault()?.Detail ?? "—"));
            if (job.NextAttemptAt is { } due) { html.Append("<div class='small'>Due "); html.Append(E(due.ToString("HH:mm:ss 'UTC'"))); html.Append("</div>"); }
            html.Append("</td><td class='mono'>"); html.Append(E(job.OutputName is null ? "—" : job.OutputName[..12] + "…"));
            html.Append("</td></tr>");
        }
        if (jobs.Length == 0) { html.Append("<tr><td colspan='5'>No claimed jobs yet. Drop a completed CSV into either inbox.</td></tr>"); }
        html.Append("</tbody></table></div></section><section class='panel'><h2>Live state transitions</h2><div class='history'>");
        foreach (var item in views.SelectMany(v => (v.Snapshot?.Recent ?? []).Select(t => (v.Definition.Name, Transition:t)))
                     .OrderByDescending(t => t.Transition.At).Take(12)) {
            html.Append("<div class='event'><span class='mono'>"); html.Append(E($"{item.Transition.At:HH:mm:ss} #{item.Transition.Sequence}"));
            html.Append("</span><b>"); html.Append(E(item.Name)); html.Append("</b><span>");
            html.Append(E($"{item.Transition.Previous} → {item.Transition.Current}"));
            html.Append("</span><span class='small'>"); html.Append(E(item.Transition.Event.ToString())); html.Append("</span></div>");
        }
        html.Append("</div></section></main><footer>Generated directly from local worker state and persisted job manifests. Fictional data only. Refresh or enable auto-refresh for the latest atomic snapshot; no network service or external assets.</footer><script>const b=document.getElementById('live');function sync(){const live=location.hash==='#live';b.textContent=live?'Auto-refresh on':'Auto-refresh off';b.setAttribute('aria-pressed',String(live));}b.addEventListener('click',()=>{location.hash=location.hash==='#live'?'still':'live';sync();});sync();setInterval(()=>{if(location.hash==='#live'&&!document.querySelector('details[open]'))location.reload();},2000);</script></body></html>");
        return html.ToString();

        void Stat(string name, int value, string style)
        {
            html.Append("<div class='stat "); html.Append(E(style)); html.Append("'><span>");
            html.Append(E(name)); html.Append("</span><strong>"); html.Append(value); html.Append("</strong></div>");
        }
        void Badge(string value)
        {
            html.Append("<span class='badge "); html.Append(E(value));
            html.Append("'>"); html.Append(E(value)); html.Append("</span>");
        }
    }

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "");
}
