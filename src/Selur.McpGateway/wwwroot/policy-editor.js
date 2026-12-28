import { parsePolicyJson } from "./policy-json.js";
import { createValueRule } from "./value-rule.js";
import { qualified, supportedTool } from "./policy.js";

export function createPolicyEditor({
  view,
  show,
  field,
  fields,
  dialog,
  form,
  send,
  request,
  idPattern,
}) {
  const { node } = view;
  function role(state, value) {
    const input = field("Role", "role", {
      value,
      pattern: idPattern,
      hint: "development",
      help: "Choose an existing role or enter a new name.",
    });
    const names = new Set(
      [...state.assignments, ...state.grants].map((a) => a.role),
    );
    const list = node("datalist");
    list.id = "roles";
    for (const name of names) list.append(node("option", name));
    fields.append(list);
    input.setAttribute("list", list.id);
    return input;
  }

  function expiry(existing) {
    const value = existing?.expires
      ? new Date(existing.expires).toISOString().slice(0, -1)
      : "";
    const input = field("Expires (UTC)", "expires", {
      type: "datetime-local",
      value,
      help: "Leave blank for permanent access.",
    });
    input.step = "0.001";
    input.required = false;
    if (existing)
      fields.append(
        node(
          "p",
          "Saving replaces the current policy and may remove access immediately.",
        ),
      );
  }
  const deadline = (data) =>
    data.expires ? new Date(data.expires + "Z").toISOString() : null;

  function preview(state, call) {
    if (
      call &&
      (!state.agents.includes(call.agent) ||
        !state.tools.map(qualified).includes(call.tool))
    )
      throw new Error("The agent or tool is no longer registered.");
    const result = node("p");
    result.setAttribute("role", "status");
    show("Test access", "Check policy", async (data) => {
      result.textContent = "";
      const reply = await request("preview", "POST", {
        agent: data.agent,
        tool: data.tool,
        arguments: parsePolicyJson(data.arguments),
      });
      result.textContent = reply.allowed
        ? "Granted by " + reply.role + " in " + reply.project + "."
        : "Denied. " + reply.reason + ".";
      result.textContent +=
        " " +
        reply.result +
        " · Revision " +
        reply.revision +
        " · " +
        new Date(reply.asOf).toLocaleString();
      return true;
    });
    if (call)
      fields.append(
        node(
          "p",
          "Recorded · " +
            (call.policy
              ? call.policy.reason + " · Revision " + call.policy.revision
              : "Reason unavailable") +
            " · " +
            new Date(call.started).toLocaleString(),
        ),
      );
    field("Agent", "agent", { items: state.agents, value: call?.agent });
    field("Tool", "tool", {
      items: state.tools.map(qualified),
      value: call?.tool,
    });
    field("Arguments (JSON)", "arguments", {
      value: call ? "{}" : '{"project":"CORE"}',
      help: "Checks policy only. No service is contacted.",
    });
    fields.append(result);
    if (!dialog.open) dialog.showModal();
  }
  function assign(state, agent, existing, stage) {
    show("Assign role", stage ? "Compare access" : "Assign", async (data) => {
      if (stage) return stage({ ...data, expires: deadline(data) });
      await send("assign", {
        ...data,
        expires: deadline(data),
        condition: { revision: state.revision, create: !existing },
      });
    });
    field("Agent", "agent", { items: state.agents, value: agent });
    role(state, existing?.role);
    field("Project", "project", {
      hint: "CORE",
      value: existing?.project,
      pattern: idPattern,
      help: "Case-sensitive. Use global only for tools without a project field.",
    });
    if (existing)
      for (const key of ["agent", "role", "project"]) {
        const input = form.elements[key];
        if (input.tagName === "SELECT")
          for (const option of input.options)
            option.disabled = !option.selected;
        else input.readOnly = true;
      }
    expiry(existing);
    dialog.showModal();
  }

  function policy(state, tool, existing, stage) {
    let rules;
    const available = state.tools.filter(supportedTool);
    const selected = (name) => available.find((t) => qualified(t) === name);
    if (!available.length || (tool && !selected(qualified(tool)))) {
      show("Grant tool access", "Close", async () => {});
      fields.append(
        node(
          "p",
          "No supported tool is available for this grant. Check the service schemas.",
        ),
      );
      if (!dialog.open) dialog.showModal();
      return;
    }
    show(
      existing ? "Edit tool grant" : "Grant tool access",
      stage ? "Compare access" : "Save grant",
      async (data) => {
        const item = selected(data.qualified);
        const allowed = rules
          .filter((row) => row.checked.checked)
          .map((row) => ({
            name: row.name,
            values: row.values(),
          }));
        const value = {
          role: data.role,
          source: item.source,
          tool: item.tool,
          rules: allowed,
          expires: deadline(data),
        };
        if (stage) return stage(value);
        await send("grant", {
          ...value,
          condition: { revision: state.revision, create: !existing },
        });
      },
    );
    const roleInput = role(state, existing?.role);
    const tools = field("Tool", "qualified", {
      items: available.map(qualified),
      value: tool && qualified(tool),
    });
    if (existing) {
      roleInput.readOnly = true;
      for (const option of tools.options) option.disabled = !option.selected;
    }
    const area = node("div");
    area.id = "rules";
    fields.append(area);
    tools.onchange = () => {
      const item = selected(tools.value);
      area.replaceChildren(
        node("p", item.description),
        node(
          "p",
          item.parameters.includes("project")
            ? "The project must match the role assignment."
            : "This tool requires a global assignment.",
        ),
      );
      const names = item.parameters.filter((name) => name !== "project");
      if (names.length)
        area.append(
          node(
            "p",
            "Enable each permitted field. Enter exact values as a JSON list of strings.",
          ),
        );
      rules = names.map((name) => {
        const current = existing?.rules.find((r) => r.name === name);
        const required = item.required.includes(name);
        const label = node("label", null, "check");
        const checked = node("input");
        checked.type = "checkbox";
        checked.checked = required || !!current;
        checked.disabled = required;
        label.append(checked, name + (required ? " (required)" : ""));
        area.append(label);
        return createValueRule(
          view,
          area,
          name,
          checked,
          current,
          item.mandatoryReview,
        );
      });
    };
    tools.onchange();
    expiry(existing);
    dialog.showModal();
  }

  return { role, preview, assign, policy };
}
