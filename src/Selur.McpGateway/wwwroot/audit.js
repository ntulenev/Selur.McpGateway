import { auditRows } from "./policy.js";

export function createAudit({
  view,
  code,
  fields,
  summary,
  nothing,
  explore,
  editor,
  notify,
  request,
}) {
  const { node, button, group, title, section, table } = view;
  function metrics([rows, delivery]) {
    const status = delivery.enabled
      ? table(
          [
            "Receiver",
            "Scheduled",
            "Awaiting confirmation",
            "Attempts exhausted",
          ],
          [
            [
              node("strong", "Operator webhook"),
              String(delivery.scheduled),
              String(delivery.retrying),
              node(
                "span",
                String(delivery.exhausted),
                delivery.exhausted ? "status bad" : "",
              ),
            ],
          ],
        )
      : node(
          "p",
          "Webhook delivery is off. Review requests and unresolved calls remain available in the console.",
        );
    const help = delivery.exhausted
      ? "Check the receiver and review outstanding items in Approvals and Audit log. Selur stops after five attempts."
      : "Counts cover active requests and unresolved calls. Scheduled events include reminders that are not due yet.";
    return [
      title(
        "Metrics",
        "Completed dispatches across retained history. Failures include withheld and uncertain results.",
      ),
      table(
        ["Service", "Calls", "Failures", "Failure rate", "Mean duration"],
        rows.map((row) => [
          node("strong", row.source),
          String(row.calls),
          String(row.failures),
          ((100 * row.failures) / row.calls).toFixed(1) + "%",
          row.averageMs.toFixed(2) + " ms",
        ]),
        "No completed calls",
        "Service statistics appear after the first dispatch.",
      ),
      section("Notification delivery"),
      status,
      ...(delivery.enabled ? [node("p", help, "delivery-hint")] : []),
    ];
  }
  function audit(entries, counts) {
    const paging = node("section", null, "paging");
    const scope = node("select");
    scope.setAttribute("aria-label", "History scope");
    scope.append(node("option", "All outcomes"), node("option", "Unresolved"));
    scope.onchange = () => load(false);
    const query = node("input");
    query.placeholder = "Search all history";
    query.maxLength = 128;
    query.setAttribute("aria-label", "Search all history");
    const archive = node("div");
    let page = [],
      term = "",
      historyRequest = 0;
    const download = (rows) => {
      const a = node("a");
      a.href = URL.createObjectURL(
        new Blob([JSON.stringify(rows, null, 2)], { type: "application/json" }),
      );
      a.download = "selur-audit.json";
      a.click();
      setTimeout(() => URL.revokeObjectURL(a.href), 1000);
    };
    async function load(older) {
      const params = new URLSearchParams({
        query: term,
        unresolved: scope.selectedIndex === 1,
      });
      if (older) params.set("before", page.at(-1).sequence);
      const current = ++historyRequest;
      page = [];
      archive.replaceChildren(node("p", "Loading calls…"));
      try {
        const rows = await request("audit?" + params);
        if (current !== historyRequest) return;
        page = rows;
        archive.replaceChildren(
          table(
            ["Time", "Reference", "Agent", "Tool", "Outcome"],
            page.map((e) => [
              new Date(e.timestamp).toLocaleString(),
              button(
                e.correlation,
                () => editor.timeline(e.correlation),
                "link open reference",
              ),
              e.agent,
              e.tool,
              e.outcome,
            ]),
            "No matching calls",
            "Try another search.",
          ),
          group(
            ...(page.length
              ? [button("Export page", () => download(page), "open")]
              : []),
            ...(page.length === 200
              ? [button("Older calls", () => load(true), "open")]
              : []),
          ),
        );
      } catch (error) {
        if (current !== historyRequest || !archive.isConnected) return;
        archive.replaceChildren();
        notify(error.message, true);
      }
    }
    const search = () => {
      term = query.value.trim();
      load(false);
    };
    query.onkeydown = (e) => {
      if (e.key === "Enter") search();
    };
    paging.append(
      group(scope, query, button("Search history", search, "open")),
      archive,
    );
    const history = () => {
      paging.hidden = !paging.hidden;
      if (!paging.hidden) {
        query.focus();
        search();
      }
    };
    paging.hidden = true;
    const header = title(
      "Audit log",
      "Latest 200 tool calls, shown in local time. " +
        counts.unresolved +
        " unresolved.",
      button(
        "Unresolved",
        () => {
          scope.selectedIndex = 1;
          paging.hidden = false;
          search();
        },
        "open",
      ),
      button(
        "Full history",
        () => {
          if (scope.selectedIndex === 1) {
            scope.selectedIndex = 0;
            paging.hidden = true;
          }
          history();
        },
        "open",
      ),
    );
    const columns = ["Time", "Agent", "Tool", "Decision", "Result", "Duration"];
    if (!entries.length)
      return [
        header,
        table(
          columns,
          [],
          "No calls recorded",
          "Tool calls and policy denials will appear here.",
        ),
      ];
    const clock = new Intl.DateTimeFormat(undefined, {
      month: "short",
      day: "numeric",
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      hourCycle: "h23",
    });
    return [
      header,
      paging,
      ...explore({
        key: "audit",
        label: "Search agents or tools",
        options: fields(
          [
            "Succeeded",
            "Denied",
            "Failed",
            "Cancelled",
            "Pending",
            "Awaiting review",
            "Limited",
            "Response withheld",
            "Outcome unknown",
          ],
          "Outcomes",
        ),
        secondary: {
          label: "Sort calls",
          items: [
            ["", "Newest first"],
            ["oldest", "Oldest first"],
            ["slowest", "Slowest first"],
          ],
        },
        render({ includes, filter, sort }) {
          const rows = auditRows(entries, includes, filter, sort).map((e) => {
            const time = node("time", clock.format(new Date(e.timestamp)));
            time.dateTime = e.timestamp;
            time.title =
              new Date(e.timestamp).toISOString() + " " + (e.correlation || "");
            return [
              time,
              node("strong", e.agent),
              e.correlation
                ? button(
                    e.tool,
                    () => editor.timeline(e.correlation),
                    "link open reference",
                  )
                : code(e.tool),
              node(
                "span",
                e.allowed ? "Allowed" : "Denied",
                e.allowed ? "status good" : "status bad",
              ),
              node("span", e.outcome, e.outcome === "Failed" ? "failed" : ""),
              node("span", e.milliseconds.toFixed(2) + " ms", "duration"),
            ];
          });
          return {
            summary: summary(
              rows.length,
              entries.length,
              entries.length === 1 ? "call" : "calls",
            ),
            content: [table(columns, rows, ...nothing)],
          };
        },
      }),
    ];
  }

  return { metrics, audit };
}
