import { reviewDetails } from "./access-review.js";
import {
  remaining,
  agentAccess,
  auditRows,
  qualified,
  restrictions,
} from "./policy.js";

export function createDirectory(
  view,
  editor,
  explorer,
  inspector,
  send,
  notify,
  request,
) {
  const { node, button, group, title, section, table } = view;
  const { explore } = explorer;
  const code = (text) => node("code", text);
  const fields = (items, label) => ({
    label,
    items: [
      ["", "All " + label.toLowerCase()],
      ...items.map((value) => [value, value]),
    ],
  });
  const summary = (count, total, what) =>
    (count === total ? "" : count + " of ") + total + " " + what;
  const nothing = [
    "No matches",
    "Try a different search or reset the filters.",
  ];
  function agentLabel(name) {
    const label = node("div", null, "identity");
    const initials = name
      .split(/[._-]/)
      .filter(Boolean)
      .map((part) => part[0])
      .slice(0, 2)
      .join("")
      .toUpperCase();
    const avatar = node("span", initials, "avatar");
    avatar.setAttribute("aria-hidden", "true");
    label.append(avatar, node("strong", name));
    return label;
  }

  function budget(records, name, service = false) {
    const usage = records?.find((row) => row.name === name) ?? {
      name,
      limit: 0,
      used: 0,
    };
    const label = service ? "Capacity" : "Budget";
    return button(
      label + (usage.limit ? " " + usage.used + "/" + usage.limit : ""),
      () => editor.limit(usage, service),
    );
  }

  function agents(state) {
    const accounts = state.agents.map((name) => ({
      name,
      ...agentAccess(state, name),
    }));
    const header = title(
      "Agents",
      "Register MCP clients and inspect their access by project.",
      button("+ Register agent", editor.newAgent, "primary"),
    );
    const columns = ["Agent", "Role / project", "Tool access", ""];
    if (!accounts.length)
      return [
        header,
        table(
          columns,
          [],
          "No agents registered",
          "Register an agent to issue its bearer token. New accounts start without tool access.",
        ),
      ];
    return [
      header,
      ...explore({
        key: "agents",
        label: "Search agents, roles or projects",
        options: {
          label: "Tool access",
          items: [
            ["", "All agents"],
            ["enabled", "With tools"],
            ["empty", "No tools"],
          ],
        },
        render({ includes, filter }) {
          const visible = accounts.filter(
            ({ name, bindings, tools }) =>
              (!filter || Boolean(tools.size) === (filter === "enabled")) &&
              includes(
                name,
                ...bindings.flatMap(({ assignment: a }) => [a.role, a.project]),
              ),
          );
          const rows = visible.map(({ name, bindings, tools }) => {
            const roles = node("div", null, "bindings");
            for (const { assignment } of bindings)
              roles.append(
                node("span", assignment.role + " / " + assignment.project),
              );
            if (!bindings.length)
              roles.append(node("span", "Unassigned", "muted"));
            const count = tools.size
              ? tools.size + (tools.size === 1 ? " tool" : " tools")
              : "No tools";
            const preview = button(
              count,
              () => inspector.open(name, bindings),
              "link inspect",
            );
            preview.setAttribute(
              "aria-label",
              "Inspect " + name + " · " + count,
            );
            preview.setAttribute("aria-haspopup", "dialog");
            return [
              agentLabel(name),
              roles,
              state.suspended?.includes(name)
                ? node("span", "Suspended", "status bad")
                : preview,
              group(
                button("Assign role", () => editor.assign(state, name)),
                budget(state.budgets, name),
                button("Manage", () => editor.manage(state, name)),
              ),
            ];
          });
          return {
            summary: summary(
              rows.length,
              accounts.length,
              accounts.length === 1 ? "agent" : "agents",
            ),
            content: [table(columns, rows, ...nothing)],
          };
        },
      }),
    ];
  }

  function services(state) {
    const rows = state.services.map((s) => [
      node("strong", s.source + (s.disabled ? " · Suspended" : "")),
      node(
        "span",
        s.endpoint +
          (s.discovered ? " · " + new Date(s.discovered).toLocaleString() : ""),
      ),
      String(state.tools.filter((t) => t.source === s.source).length),
      group(
        s.importedFields
          ? button("Reimport", () => editor.importApi(state.revision, s))
          : button("Rediscover", async (event) => {
              const target = event.currentTarget;
              target.disabled = true;
              target.textContent = "Discovering…";
              try {
                await editor.diff(s);
              } catch (error) {
                notify(error.message, true);
              } finally {
                target.disabled = false;
                target.textContent = "Rediscover";
              }
            }),
        ...(!s.importedFields
          ? [
              button("Monitor", () =>
                editor.monitor(s).catch((e) => notify(e.message, true)),
              ),
            ]
          : []),
        budget(state.capacity, s.source, true),
        button("Manage", () => editor.destination(s)),
        button("Rotate key", () => editor.service(s.source, s.importedFields)),
      ),
    ]);
    const header = title(
      "Services",
      "Manage MCP servers and imported REST operations.",
      button("Import OpenAPI", () => editor.importApi(state.revision)),
      button("+ Connect service", () => editor.service(), "primary"),
    );
    const directory = table(
      ["Source", "Endpoint", "Tools", ""],
      rows,
      "No services connected",
      "Connect your first service with its endpoint and bearer key.",
    );
    const columns = ["Tool", "Description", "Roles", ""];
    if (!state.tools.length)
      return [
        header,
        directory,
        section("Tool catalog"),
        table(
          columns,
          [],
          "No tools discovered",
          "New tools stay closed until you grant access.",
        ),
      ];
    return [
      header,
      directory,
      section("Tool catalog"),
      ...explore({
        key: "services",
        label: "Search tools, descriptions or roles",
        options: fields(
          state.services.map((s) => s.source),
          "Sources",
        ),
        render({ includes, filter }) {
          const tools = state.tools
            .filter((t) => !filter || t.source === filter)
            .flatMap((t) => {
              const roles = state.grants
                .filter((g) => qualified(g) === qualified(t))
                .map((g) => g.role);
              if (!includes(qualified(t), t.description, ...roles)) return [];
              return [
                [
                  code(qualified(t)),
                  t.description || "—",
                  roles.length
                    ? roles.join(", ")
                    : node("span", "Closed", "status"),
                  t.supported === false
                    ? node("span", "Unsupported schema", "failed")
                    : group(
                        button("Grant access", () => editor.policy(state, t)),
                        button(t.review ? "Approval on" : "Controls", () =>
                          editor.controls(
                            t,
                            state.services.find((s) => s.source === t.source)
                              ?.importedFields,
                          ),
                        ),
                      ),
                ],
              ];
            });
          return {
            summary: summary(
              tools.length,
              state.tools.length,
              state.tools.length === 1 ? "tool" : "tools",
            ),
            content: [table(columns, tools, ...nothing)],
          };
        },
      }),
    ];
  }

  function access(state) {
    const actions = [];
    const workspace = [
      button("Role comparison", () => editor.baselines(state)),
      button("Policy tests", editor.suites),
      button("Role templates", () => editor.templates(state)),
    ];
    if (editor.named())
      workspace.push(
        button("Proposals", () => editor.proposals(state)),
        button("Change requests", () => editor.proposals(state, true)),
      );
    if (state.agents.length || state.tools.length)
      actions.push(button("Stage changes", () => editor.drafts(state)));
    if (state.agents.length && state.tools.length)
      actions.push(button("Test access", () => editor.preview(state), "open"));
    if (state.agents.length)
      actions.push(button("Assign role", () => editor.assign(state), ""));
    if (state.tools.some((t) => t.supported !== false))
      actions.push(
        button("+ Grant tool", () => editor.policy(state), "primary"),
      );
    const header = title(
      "Access",
      "Manage project assignments and tool permissions for each role.",
      ...actions,
    );
    const roles = [
      ...new Set(
        [...state.assignments, ...state.grants].map((record) => record.role),
      ),
    ].sort();
    const toolsMenu = group(...workspace);
    toolsMenu.classList.add("policy-menu");
    const render = ({ includes, filter }) => {
      const assignments = state.assignments
        .filter(
          (a) =>
            (!filter || a.role === filter) &&
            includes(a.agent, a.project, a.role),
        )
        .map((a) => [
          agentLabel(a.agent),
          a.role + remaining(a),
          node("code", a.project, "project"),
          group(
            button("Edit", () => editor.assign(state, a.agent, a)),
            button(
              "Revoke",
              () =>
                editor.confirm(
                  "Revoke role?",
                  a.agent +
                    " will lose the " +
                    a.role +
                    " role in " +
                    a.project +
                    ".",
                  "Revoke",
                  () => send("revoke", a),
                ),
              "link danger",
            ),
          ),
        ]);
      const policies = state.grants
        .filter(
          (g) =>
            (!filter || g.role === filter) &&
            includes(g.role, qualified(g), restrictions(g)),
        )
        .map((g) => [
          node("strong", g.role),
          code(qualified(g)),
          restrictions(g) + remaining(g),
          group(
            button("Edit", () => editor.policy(state, g, g)),
            button(
              "Remove",
              () =>
                editor.confirm(
                  "Remove grant?",
                  "All agents with the " +
                    g.role +
                    " role will lose this grant for " +
                    qualified(g) +
                    ".",
                  "Remove",
                  () => send("deny", g),
                ),
              "link danger",
            ),
          ),
        ]);
      const content = [
        section(
          "Role assignments",
          button("Review access", () => editor.accessReport(state), "open"),
        ),
        table(
          ["Agent", "Role", "Project", ""],
          assignments,
          ...(state.assignments.length
            ? nothing
            : [
                "No role assignments",
                state.agents.length
                  ? "Assign a role and project to an agent."
                  : "Register an agent before assigning roles.",
              ]),
        ),
        section("Tool grants"),
        table(
          ["Role", "Tool", "Allowed arguments", ""],
          policies,
          ...(state.grants.length
            ? nothing
            : [
                "No tools granted",
                state.tools.length
                  ? "Grant access to a tool for a specific role."
                  : "Connect a service to discover tools.",
              ]),
        ),
      ];
      return {
        content,
        summary:
          assignments.length +
          " assigned · " +
          policies.length +
          (policies.length === 1 ? " grant" : " grants"),
      };
    };
    return [
      header,
      toolsMenu,
      ...(roles.length
        ? explore({
            key: "access",
            label: "Search assignments and grants",
            options: fields(roles, "Roles"),
            render,
          })
        : render({ includes: () => true }).content),
    ];
  }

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
        if (current !== historyRequest) return;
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
  function operators([people, changes]) {
    return [
      title(
        "Operators",
        "Issue individual credentials and trace policy changes.",
        button("Policy history", () => editor.history()),
        button("+ Add operator", editor.operator, "primary"),
      ),
      table(
        ["Name", "Permission", ""],
        people.map((o) => [
          node("strong", o.name),
          o.permission,
          button(
            "Revoke",
            () =>
              editor.confirm(
                "Revoke " + o.name + "?",
                "This token will immediately stop working.",
                "Revoke",
                () =>
                  send(
                    "operators/" + encodeURIComponent(o.name),
                    null,
                    "DELETE",
                  ),
              ),
            "link danger",
          ),
        ]),
        "No named operators",
        "Add an administrator before disabling bootstrap access.",
      ),
      section("Recent changes"),
      table(
        ["Time", "Operator", "Action", "Target"],
        changes.map((c) => [
          new Date(c.at).toLocaleString(),
          c.actor,
          c.action,
          c.review
            ? reviewDetails(node, c.review, false, c.target)
            : code(c.target),
        ]),
        "No changes yet",
        "Saved policy edits will appear here.",
      ),
    ];
  }
  function reference(id) {
    const details = node("details");
    const label = node("summary", id.slice(0, 8) + "…");
    label.title = "Show full reference";
    details.append(label, code(id));
    return details;
  }
  function approvals(items, counts) {
    const panel = node("div");
    let sequence = 0;
    async function select(mode) {
      const current = ++sequence;
      try {
        const data = await request(
          "approvals" + (mode === null ? "" : "?expiring=" + mode),
        );
        if (current === sequence) panel.replaceChildren(render(data));
      } catch (error) {
        notify(error.message, true);
      }
    }
    const header = title(
      "Approvals",
      "Review the operation before retry. Expiring requests have two minutes or less.",
      button("Waiting · " + counts.pending, () => select(false), "open"),
      button("Expiring · " + counts.expiring, () => select(true), "open"),
      button("Recent", () => select(null), "open"),
    );
    const render = (items) =>
      table(
        ["Agent", "Tool / project", "Reference", "Expires", "Decision", ""],
        items.map((a) => [
          agentLabel(a.agent),
          code(a.tool + " / " + a.project),
          reference(a.id),
          new Date(a.expires).toLocaleString(undefined, {
            month: "short",
            day: "numeric",
            hour: "2-digit",
            minute: "2-digit",
            hourCycle: "h23",
          }),
          a.reviewer
            ? a.status + " · " + a.reviewer + " · " + a.reason
            : node(
                "span",
                a.status,
                a.status === "Waiting" ? "status" : "muted",
              ),
          a.status === "Waiting"
            ? button(
                "Review",
                () =>
                  editor
                    .review(a.id)
                    .catch((error) => notify(error.message, true)),
                "link open decision",
              )
            : "",
        ]),
        "No requests",
        "No matching approvals. Select Recent to see prior decisions.",
      );
    panel.append(render(items));
    return [header, panel];
  }
  return { metrics, approvals, operators, agents, services, access, audit };
}
