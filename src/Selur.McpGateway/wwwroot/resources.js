import { agentAccess, qualified } from "./policy.js";

export function createResources({
  view,
  agentLabel,
  budget,
  code,
  fields,
  summary,
  nothing,
  explore,
  inspector,
  editor,
  notify,
}) {
  const { node, button, group, title, section, table } = view;
  function agents(state, counts, clock) {
    const header = title(
      "Agents",
      "Register MCP clients and inspect their access by project.",
      button("+ Register agent", editor.newAgent, "primary"),
    );
    const columns = ["Agent", "Role / project", "Tool access", ""];
    if (!state.agents.length)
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
        clock,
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
          const now = clock.now();
          const accounts = state.agents.map((name) => ({
            name,
            ...agentAccess(state, name, now),
          }));
          inspector.refresh(accounts, now);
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
              () =>
                inspector.open(
                  name,
                  agentAccess(state, name, clock.now()).bindings,
                  clock.now(),
                ),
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
                budget(state.budgets, name, state.revision),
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

  function rediscover(service) {
    const control = button("Rediscover", async () => {
      control.disabled = true;
      control.textContent = "Discovering…";
      try {
        await editor.diff(service);
      } catch (error) {
        notify(error.message, true);
      } finally {
        control.disabled = false;
        control.textContent = "Rediscover";
      }
    });
    if (!service.disabled) return control;
    control.disabled = true;
    const wrapper = node("div");
    wrapper.append(
      control,
      node("small", "Resume the service to rediscover tools."),
    );
    return wrapper;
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
          : rediscover(s),
        ...(!s.importedFields
          ? [
              button("Monitor", () =>
                editor
                  .monitor(s, state.revision)
                  .catch((e) => notify(e.message, true)),
              ),
            ]
          : []),
        budget(state.capacity, s.source, state.revision, true),
        button("Manage", () => editor.destination(s, state.revision)),
        button("Rotate key", () =>
          editor.service(s.source, s.importedFields, state.revision),
        ),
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
                            state.revision,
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

  return { agents, services };
}
