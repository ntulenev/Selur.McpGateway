import { qualified, remaining, restrictions, supportedTool } from "./policy.js";

export function createPermissions({
  view,
  agentLabel,
  code,
  fields,
  summary,
  nothing,
  explore,
  editor,
  send,
}) {
  const { node, button, group, title, section, table } = view;
  function access(state, counts, clock) {
    const actions = [];
    const canGrant = state.tools.some(supportedTool);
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
    if (state.agents.length || canGrant)
      actions.push(button("Stage changes", () => editor.drafts(state)));
    if (state.agents.length && state.tools.length)
      actions.push(button("Test access", () => editor.preview(state), "open"));
    if (state.agents.length)
      actions.push(button("Assign role", () => editor.assign(state), ""));
    if (canGrant)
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
      const now = clock.now();
      const assignments = state.assignments
        .filter(
          (a) =>
            (!filter || a.role === filter) &&
            includes(a.agent, a.project, a.role),
        )
        .map((a) => [
          agentLabel(a.agent),
          a.role + remaining(a, now),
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
                  () =>
                    send("revoke", {
                      ...a,
                      condition: { revision: state.revision, create: false },
                    }),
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
          node("span", restrictions(g) + remaining(g, now), "rule-summary"),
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
                  () =>
                    send("deny", {
                      ...g,
                      condition: { revision: state.revision, create: false },
                    }),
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
                canGrant
                  ? "Grant access to a tool for a specific role."
                  : state.tools.length
                    ? "No supported tools are available. Check the service schemas."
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
            clock,
            label: "Search assignments and grants",
            options: fields(roles, "Roles"),
            render,
          })
        : render({ includes: () => true }).content),
    ];
  }

  return { access };
}
