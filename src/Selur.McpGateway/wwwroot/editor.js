import { createBaselines } from "./baselines.js";
import { createTemplates } from "./role-templates.js";
import { createProposals } from "./proposals.js";
import { createHistory } from "./policy-history.js";
import { createAccessReport } from "./access-review.js";
import { createSuites } from "./suites.js";
import { createDrafts } from "./drafts.js";
import { createTimeline } from "./timeline.js";
import { createImport } from "./import.js";
import { qualified, parseValues } from "./policy.js";

export function createEditor(document, view, send, copy, request) {
  const { node } = view;
  const dialog = document.querySelector("#changes");
  const fields = document.querySelector("#fields");
  const form = document.querySelector("#editor");
  const error = form.querySelector(".error");
  const cancel = document.querySelector("#cancel");
  const submit = document.querySelector("#submit");
  cancel.onclick = () => dialog.close();
  dialog.oncancel = (event) => {
    if (submit.disabled) event.preventDefault();
  };
  dialog.onclose = () => {
    fields.replaceChildren();
    form.onsubmit = null;
  };

  function show(title, action, execute, danger = false) {
    document.querySelector("#dialog-title").textContent = title;
    submit.hidden = false;
    submit.textContent = action;
    submit.classList.toggle("danger", danger);
    cancel.hidden = false;
    cancel.textContent = "Cancel";
    error.textContent = "";
    fields.replaceChildren();
    form.onsubmit = async (event) => {
      event.preventDefault();
      submit.disabled = cancel.disabled = true;
      error.textContent = "";
      try {
        const keepOpen = await execute(Object.fromEntries(new FormData(form)));
        if (!keepOpen) dialog.close();
      } catch (problem) {
        error.textContent = problem.message;
      } finally {
        submit.disabled = cancel.disabled = false;
      }
    };
  }

  function field(label, name, options = {}) {
    const wrapper = node("label", label);
    const input = node(options.items ? "select" : "input");
    input.name = name;
    input.required = true;
    if (options.items) {
      for (const value of options.items) {
        const option = node("option", value);
        option.value = value;
        input.append(option);
      }
    } else {
      input.type = options.type || "text";
      input.autocomplete = input.type === "password" ? "new-password" : "off";
      input.placeholder = options.hint || "";
      if (options.pattern) input.pattern = options.pattern;
    }
    if (options.value) input.value = options.value;
    wrapper.append(input);
    if (options.help) wrapper.append(node("small", options.help));
    fields.append(wrapper);
    return input;
  }

  const idPattern = "[A-Za-z0-9][A-Za-z0-9._\\-]{0,62}";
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

  function newAgent() {
    show("Register agent", "Register", async (data) => {
      const result = await send("agents", data);
      return reveal(result.token, "agent");
    });
    field("Agent name", "agent", {
      pattern: idPattern,
      hint: "reporting-agent",
      help: "Use letters, numbers, dots, underscores or hyphens.",
    });
    dialog.showModal();
  }

  function reveal(token, kind) {
    show("Save the " + kind + " token", "Copy token", async () => {
      await copy(token);
      submit.textContent = "Copied";
      return true;
    });
    cancel.textContent = "Done";
    fields.append(
      node("p", "Save this token now. It cannot be shown again."),
      node("output", token),
    );
    return true;
  }
  function limit(usage, service) {
    const title = service ? "Concurrent calls" : "Calls per minute";
    show(
      usage.name + " · " + title.toLowerCase(),
      "Save limit",
      async (data) => {
        const path = service
          ? "services/" + usage.name + "/capacity/"
          : "agents/" + usage.name + "/budget/";
        await send(path + data.limit, {});
      },
    );
    const input = field(title, "limit", {
      value: String(usage.limit),
      type: "number",
      help: usage.used + " in use. Set 0 for unlimited.",
    });
    input.min = "0";
    input.step = "1";
    dialog.showModal();
  }
  function manage(state, name) {
    const suspended = state.suspended?.includes(name);
    const path = "agents/" + encodeURIComponent(name);
    const actions = [
      suspended ? "Resume" : "Suspend",
      "Rotate token",
      "Remove",
    ];
    show(
      "Manage " + name,
      "Confirm",
      async (data) => {
        if (data.action === "Rotate token")
          return reveal((await send(path + "/rotate", {})).token, "agent");
        if (data.action === "Remove") await send(path, null, "DELETE");
        else await send(path + "/suspension/" + !suspended, {});
      },
      true,
    );
    const credentials = view.button("Credentials", async () => {
      credentials.disabled = true;
      try {
        const result = await request(path + "/credentials");
        if (credentials.isConnected) activity(path, result);
      } catch (problem) {
        error.textContent = problem.message;
      } finally {
        credentials.disabled = false;
      }
    });
    fields.append(credentials);
    const choice = field("Account action", "action", { items: actions });
    const message = node("p");
    choice.onchange = () => {
      submit.textContent = choice.value;
      message.textContent = {
        Suspend: "Block this agent immediately and keep its assignments.",
        Resume: "Restore access to the agent’s active assignments.",
        "Rotate token":
          "Invalidate all current tokens. Assignments and suspension stay unchanged.",
        Remove: "Permanently remove this agent and all assignments.",
      }[choice.value];
    };
    choice.onchange();
    const assigned = state.assignments
      .filter((a) => a.agent === name)
      .map((a) => a.role + " / " + a.project);
    fields.append(
      message,
      node("strong", "Affected assignments"),
      node("p", assigned.join(", ") || "None"),
    );
    dialog.showModal();
  }
  function activity(path, pair) {
    const active = !!pair.previous;
    show(
      "Agent credentials",
      active ? "Finish handover" : "Start handover",
      async (data) => {
        if (!active)
          return reveal(
            (
              await send(path + "/handover", {
                until: new Date(data.until + "Z").toISOString(),
              })
            ).token,
            "replacement",
          );
        await send(
          path +
            "/handover/" +
            pair.current +
            "/" +
            (data.operation === "Finish handover" ? "finish" : "cancel"),
          {},
        );
      },
    );
    const describe = (title, id, at) => {
      fields.append(
        node("strong", title),
        node("code", id),
        node(
          "p",
          at
            ? "Authenticated " + new Date(at).toLocaleString()
            : "No authentication recorded",
        ),
      );
    };
    describe(
      active ? "Replacement" : "Current",
      pair.current,
      pair.currentUsed,
    );
    if (active) {
      describe("Retiring", pair.previous, pair.previousUsed);
      fields.append(node("p", "Retires " + new Date(pair.until).toUTCString()));
      const choice = field("Handover action", "operation", {
        items: ["Finish handover", "Cancel handover"],
      });
      const hint = node("p");
      fields.append(hint);
      choice.onchange = () => {
        submit.textContent = choice.value;
        hint.textContent =
          choice.value === "Finish handover"
            ? "Invalidate the retiring credential immediately."
            : "Invalidate the replacement and keep the original credential.";
      };
      choice.onchange();
    } else {
      const hour = 60 * 60 * 1000;
      const until = field("Retire current token (UTC)", "until", {
        type: "datetime-local",
        value: new Date(Date.now() + hour).toISOString().slice(0, 16),
        help: "Up to 24 hours. Save the new token and reconnect your client before this deadline.",
      });
      until.required = true;
    }
  }
  function service(source, imported) {
    show(
      source ? "Rotate key for " + source : "Connect service",
      imported ? "Rotate key" : source ? "Verify and rotate" : "Connect",
      async (data) => {
        await send(
          source ? "refresh" : "services",
          source ? { source, key: data.key } : data,
        );
      },
    );
    if (!source) {
      field("Source prefix", "source", {
        pattern: "[a-z][a-z0-9\\-]{0,30}",
        hint: "jira",
        help: "Use lowercase letters, digits or hyphens. Start with a letter.",
      });
      field("MCP endpoint", "endpoint", {
        type: "url",
        hint: "https://jira.example.com/mcp",
        help: "Use HTTPS or loopback HTTP. Omit query parameters.",
      });
    }
    field(source ? "New bearer key" : "Service bearer key", "key", {
      type: "password",
      help: imported
        ? "REST keys are used on the next dispatch. Verify the key at the destination first."
        : "Selur verifies the key by requesting the tool list.",
    });
    dialog.showModal();
  }

  function expiry(existing) {
    const value = existing?.expires
      ? new Date(existing.expires).toISOString().slice(0, 19)
      : "";
    const input = field("Expires (UTC)", "expires", {
      type: "datetime-local",
      value,
      help: "Leave blank for permanent access.",
    });
    input.step = "1";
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
        arguments: JSON.parse(data.arguments),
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
      await send("assign", { ...data, expires: deadline(data) });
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
    const selected = (name) => state.tools.find((t) => qualified(t) === name);
    show(
      existing ? "Edit tool grant" : "Grant tool access",
      stage ? "Compare access" : "Save grant",
      async (data) => {
        const item = selected(data.qualified);
        const allowed = rules
          .filter((row) => row.checked.checked)
          .map((row) => ({
            name: row.name,
            values: parseValues(row.input.value),
          }));
        const value = {
          role: data.role,
          source: item.source,
          tool: item.tool,
          rules: allowed,
          expires: deadline(data),
        };
        if (stage) return stage(value);
        await send("grant", value);
      },
    );
    const roleInput = role(state, existing?.role);
    const tools = field("Tool", "qualified", {
      items: state.tools.filter((t) => t.supported !== false).map(qualified),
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
            "Enable each permitted field. Leave its value list blank to allow any scalar.",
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
        const input = node("input");
        input.type = "text";
        input.setAttribute("aria-label", "Allowed values for " + name);
        input.placeholder = "Exact strings, separated by commas";
        if (item.mandatoryReview) {
          input.required = true;
          input.placeholder = "Required target statuses, separated by commas";
        }
        input.value = current?.values.join(", ") || "";
        checked.onchange = () => {
          input.hidden = !checked.checked;
        };
        checked.onchange();
        area.append(label, input);
        return { name, checked, input };
      });
    };
    tools.onchange();
    expiry(existing);
    dialog.showModal();
  }

  function confirm(title, description, action, run) {
    show(
      title,
      action,
      async () => {
        await run();
      },
      true,
    );
    fields.append(node("p", description));
    dialog.showModal();
  }
  async function monitor(service) {
    const path = "services/" + service.source + "/monitor";
    const status = await request(path);
    show(
      "Catalog monitoring · " + service.source,
      "Save schedule",
      async (data) => {
        await send(path + "/" + data.minutes, {});
      },
    );
    const minutes = field("Check interval (minutes)", "minutes", {
      type: "number",
      value: String(status.minutes),
      help: "Enter 0 to turn off or 5–1440 minutes. Checks use MCP discovery only.",
    });
    minutes.min = 0;
    minutes.max = 1440;
    const when = (value) =>
      value ? new Date(value).toLocaleString() : "No checks yet";
    fields.append(
      node("strong", "Last attempt"),
      node("p", when(status.attempted)),
    );
    if (status.failed)
      fields.append(
        node(
          "p",
          "Check failed. The previous comparison is retained.",
          "error",
        ),
      );
    fields.append(
      node("strong", "Last successful comparison"),
      node("p", when(status.succeeded)),
    );
    if (status.succeeded)
      fields.append(
        node(
          "small",
          "Revision " +
            status.revision +
            " · " +
            status.changes.length +
            " differences",
        ),
      );
    for (const c of status.changes)
      fields.append(node("p", c.tool + " · " + c.change));
    fields.append(
      node(
        "p",
        "Use Rediscover for a fresh comparison before applying changes.",
      ),
    );
    dialog.showModal();
  }
  async function diff(service) {
    const path = "services/" + service.source + "/catalog";
    const { changes, confirmation, examples, revision } = await request(
      path,
      "POST",
      {},
    );
    show(
      "Catalog changes · " + service.source,
      "Rediscover and apply",
      async () => {
        await send(path + "/" + confirmation, {});
      },
    );
    fields.append(node("small", "Revision " + revision));
    for (const example of examples)
      fields.append(node("p", "Policy test · " + example));
    if (!changes.length) fields.append(node("p", "No changes detected."));
    for (const c of changes)
      fields.append(
        node(
          "p",
          c.change +
            " · " +
            c.tool +
            (c.roles.length ? " · Revokes " + c.roles.join(", ") : ""),
        ),
      );
    fields.append(
      node(
        "p",
        "Applying fetches the latest catalog. Changed and removed tools lose their grants.",
      ),
    );
    dialog.showModal();
  }
  function destination(service) {
    const path = "services/" + service.source;
    show(
      "Manage " + service.source,
      "Confirm",
      async (data) => {
        if (data.action === "Remove") await send(path, null, "DELETE");
        else await send(path + "/suspension/" + !service.disabled, {});
      },
      true,
    );
    field("Service action", "action", {
      items: [service.disabled ? "Resume" : "Suspend", "Remove"],
      help: "Removal deletes the credential, tools and grants. Suspension preserves them.",
    });
    dialog.showModal();
  }
  function controls(tool, imported) {
    show("Controls for " + qualified(tool), "Save controls", async (data) => {
      if (data.mode === "Selected fields" && !data.projection.trim())
        throw new Error("Select at least one result field.");
      await send("review", {
        source: tool.source,
        tool: tool.tool,
        review: data.review === "Required",
        projection: imported
          ? null
          : data.mode === "Selected fields"
            ? parseValues(data.projection)
            : [],
      });
    });
    field("Human approval", "review", {
      items: tool.mandatoryReview ? ["Required"] : ["Required", "Off"],
      value: tool.review ? "Required" : "Off",
      help: "When required, one approval permits one matching retry within ten minutes.",
    });
    if (imported) {
      fields.append(
        node("p", "Reimport the definition to change the selected fields."),
        node("code", imported.join(", ")),
      );
      dialog.showModal();
      return;
    }
    const mode = field("Response", "mode", {
      items: ["Selected fields", "Trusted text"],
      value: tool.projection?.length ? "Selected fields" : "Trusted text",
    });
    const fieldsInput = field("Result fields", "projection", {
      value: tool.projection?.join(", "),
      help: "Comma-separated top-level scalar names. Missing fields withhold the response.",
    });
    mode.onchange = () => {
      fieldsInput.required = mode.value === "Selected fields";
      fieldsInput.parentElement.hidden = !fieldsInput.required;
    };
    mode.onchange();
    dialog.showModal();
  }
  function decision(item) {
    show("Review " + item.tool, "Record decision", async (data) => {
      await send("approvals/" + item.id, {
        approve: data.decision === "Approve",
        reason: data.reason,
      });
    });
    fields.append(
      node("p", item.agent + " · " + item.project + " · " + item.fields),
      node("code", item.id),
      node(
        "p",
        "Verify the reference and intended operation with the requester. Argument values are hidden.",
      ),
    );
    const choice = field("Decision", "decision", {
      items: ["Reject", "Approve"],
    });
    const reason = field("Reason", "reason", {
      items: [
        "Insufficient evidence",
        "Outside scope",
        "Verified",
        "Scheduled change",
      ],
    });
    choice.onchange = () => {
      reason.value = choice.value === "Approve" ? "Verified" : "Outside scope";
    };
    dialog.showModal();
  }
  function operator() {
    show("Add operator", "Issue token", async (data) =>
      reveal((await send("operators", data)).token, "operator"),
    );
    field("Operator name", "name", { pattern: idPattern });
    field("Permission", "permission", {
      items: ["ReadOnly", "Reviewer", "Administrator"],
    });
    dialog.showModal();
  }
  const drafts = createDrafts({
    field,
    fields,
    dialog,
    show,
    view,
    assign,
    policy,
    send,
    request,
  });
  const workspace = {
    view,
    show,
    field,
    dialog,
    fields,
    submit,
    cancel,
    error,
    request,
    drafts,
    document,
  };
  const history = createHistory(workspace);
  return {
    baselines: createBaselines({ ...workspace, history }),
    templates: createTemplates({ ...workspace, role }),
    proposals: createProposals(workspace),
    named: () => document.querySelector("#console").dataset.named === "true",
    history,
    accessReport: createAccessReport({
      show,
      field,
      fields,
      dialog,
      view,
      request,
      submit,
      document,
      drafts,
    }),
    suites: createSuites({ show, field, fields, view, dialog, request }),
    drafts,
    timeline: createTimeline({
      history,
      preview,
      field,
      show,
      node,
      dialog,
      fields,
      send,
      request,
      document,
    }),
    importApi: createImport({
      show,
      field,
      dialog,
      fields,
      node,
      send,
      request,
    }),
    limit,
    diff,
    monitor,
    destination,
    review: async (id) => {
      const item = await request("approvals/" + encodeURIComponent(id));
      decision(item);
    },
    decision,
    controls,
    preview,
    operator,
    manage,
    newAgent,
    service,
    assign,
    policy,
    confirm,
  };
}
