import { createView } from "./view.js";
import { createEditor } from "./editor.js";
import { matches, qualified } from "./policy.js";

export function createConsole(document, window) {
  const view = createView(document);
  const { node, button, group, title, section, table } = view;
  const get = (selector) => document.querySelector(selector);
  const login = get("#login"),
    workspace = get("#console"),
    work = get("#work");
  const notice = get("#notice");
  const endpoint = window.location.origin + "/mcp";
  const copy = (text) => window.navigator.clipboard.writeText(text);
  const editor = createEditor(document, view, send, copy);
  let token = "",
    generation = 0,
    timer;
  const pages = { agents, services, access, audit };
  const page = () =>
    Object.hasOwn(pages, window.location.hash.slice(1))
      ? window.location.hash.slice(1)
      : "agents";
  const status = (text, kind = "") => node("span", text, "status " + kind);
  const code = (text) => node("code", text);

  function notify(message, error = false) {
    window.clearTimeout(timer);
    notice.classList.toggle("error", error);
    notice.textContent = message;
    if (!error)
      timer = window.setTimeout(() => {
        notice.textContent = "";
      }, 3500);
  }

  async function request(path, method = "GET", data) {
    const response = await window.fetch("/api/" + path, {
      method,
      headers: {
        Authorization: "Bearer " + token,
        "Content-Type": "application/json",
      },
      body: data ? JSON.stringify(data) : undefined,
    });
    if (!response.ok) {
      if (response.status === 401 || response.status === 403)
        throw new Error("The operator token was not accepted.");
      const problem = await response.json().catch(() => ({}));
      throw new Error(problem.detail || "Could not complete the request.");
    }
    return response.status === 204 ? null : response.json();
  }

  async function load() {
    const current = ++generation;
    const name = page();
    const data = await request(name === "audit" ? "audit" : "state");
    if (current !== generation) return;
    for (const link of document.querySelectorAll("nav a")) {
      if (link.hash === "#" + name) link.setAttribute("aria-current", "page");
      else link.removeAttribute("aria-current");
    }
    work.replaceChildren(...pages[name](data));
  }

  const failure = (error) => notify(error.message, true);

  async function send(path, data, method = "POST") {
    const result = await request(path, method, data);
    await load().catch(failure);
    return result;
  }

  function agents(state) {
    return [
      title(
        "Agents",
        "Register MCP clients and assign project access.",
        button("+ Register agent", editor.newAgent, "primary"),
      ),
      table(
        ["Agent", "Role / project", "Tool access", ""],
        state.agents.map((name) => {
          const roles = state.assignments.filter((a) => a.agent === name);
          const tools = new Set(
            state.grants
              .filter((g) => roles.some((a) => matches(a, g, state.tools)))
              .map(qualified),
          );
          return [
            node("strong", name),
            roles.map((a) => a.role + " / " + a.project).join(", ") ||
              node("span", "Unassigned", "muted"),
            tools.size
              ? status(
                  tools.size + (tools.size === 1 ? " tool" : " tools"),
                  "good",
                )
              : status("No tools"),
            group(
              button("Assign role", () => editor.assign(state, name)),
              button(
                "Remove",
                () =>
                  editor.confirm(
                    "Remove " + name + "?",
                    "This invalidates the agent token and removes all its assignments.",
                    "Remove",
                    () =>
                      send(
                        "agents/" + encodeURIComponent(name),
                        null,
                        "DELETE",
                      ),
                  ),
                "link danger",
              ),
            ),
          ];
        }),
        "No agents registered",
        "Register an agent to issue its bearer token. New accounts start without tool access.",
      ),
    ];
  }

  function services(state) {
    const rows = state.services.map((s) => [
      node("strong", s.source),
      code(s.endpoint),
      String(state.tools.filter((t) => t.source === s.source).length),
      group(
        button("Rediscover", async (event) => {
          event.currentTarget.disabled = true;
          try {
            await send("refresh", { source: s.source, key: null });
            notify("Tool catalog refreshed.");
          } catch (error) {
            failure(error);
            await load().catch(failure);
          }
        }),
        button("Rotate key", () => editor.service(s.source)),
      ),
    ]);
    const tools = state.tools.map((t) => {
      const grants = state.grants.filter((g) => qualified(g) === qualified(t));
      return [
        code(qualified(t)),
        t.description || "—",
        grants.length ? grants.map((g) => g.role).join(", ") : status("Closed"),
        button("Grant access", () => editor.policy(state, t)),
      ];
    });
    return [
      title(
        "Services",
        "Connect a Streamable HTTP server to discover its tools.",
        button("+ Connect service", () => editor.service(), "primary"),
      ),
      table(
        ["Source", "Endpoint", "Tools", ""],
        rows,
        "No services connected",
        "Connect your first service with its endpoint and bearer key.",
      ),
      section("Tool catalog"),
      table(
        ["Tool", "Description", "Roles", ""],
        tools,
        "No tools discovered",
        "New tools stay closed until you grant access.",
      ),
    ];
  }

  function access(state) {
    const assign = state.agents.length
      ? button("Assign role", () => editor.assign(state), "")
      : null;
    const grant = state.tools.length
      ? button("+ Grant tool", () => editor.policy(state), "primary")
      : null;
    const assignments = state.assignments.map((a) => [
      node("strong", a.agent),
      a.role,
      code(a.project),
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
    ]);
    const policies = state.grants.map((g) => [
      node("strong", g.role),
      code(qualified(g)),
      g.rules
        .map((r) => r.name + " = " + (r.values.join(" or ") || "any scalar"))
        .join(", ") || "No extra fields",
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
    return [
      title(
        "Access",
        "Link an agent to a role, then grant tools to that role.",
        ...[assign, grant].filter(Boolean),
      ),
      section("Role assignments"),
      table(
        ["Agent", "Role", "Project", ""],
        assignments,
        "No role assignments",
        state.agents.length
          ? "Assign a role and project to an agent."
          : "Register an agent before assigning roles.",
      ),
      section("Tool grants"),
      table(
        ["Role", "Tool", "Allowed arguments", ""],
        policies,
        "No tools granted",
        state.tools.length
          ? "Grant access to a tool for a specific role."
          : "Connect a service to discover tools.",
      ),
    ];
  }

  function audit(entries) {
    const rows = entries.map((e) => [
      new Date(e.timestamp).toLocaleString(),
      node("strong", e.agent),
      code(e.tool),
      status(e.allowed ? "Allowed" : "Denied", e.allowed ? "good" : "bad"),
      e.outcome,
      e.milliseconds.toFixed(2) + " ms",
    ]);
    return [
      title("Audit log", "Latest 200 tool calls, shown in local time."),
      table(
        ["Time", "Agent", "Tool", "Decision", "Result", "Duration"],
        rows,
        "No calls recorded",
        "Tool calls and policy denials will appear here.",
      ),
    ];
  }

  get("#credentials").onsubmit = async (event) => {
    event.preventDefault();
    const form = event.currentTarget;
    const submit = form.querySelector("button");
    submit.disabled = true;
    token = form.elements.token.value;
    form.reset();
    try {
      await load();
      login.hidden = true;
      workspace.hidden = false;
      get("#credentials .error").textContent = "";
    } catch (problem) {
      token = "";
      get("#credentials .error").textContent = problem.message;
    } finally {
      submit.disabled = false;
    }
  };
  get("#logout").onclick = () => {
    ++generation;
    token = "";
    workspace.hidden = true;
    work.replaceChildren();
    login.hidden = false;
    notify("");
    get("[name=token]").focus();
  };
  get("#endpoint span").textContent = endpoint;
  get("#endpoint").onclick = async () => {
    try {
      await copy(endpoint);
      notify("MCP endpoint copied.");
    } catch {
      notify("Select the endpoint to copy it.", true);
    }
  };
  get("#reload").onclick = () =>
    load()
      .then(() => notify("Refreshed."))
      .catch(failure);
  window.addEventListener("hashchange", () => {
    if (token && !workspace.hidden) load().catch(failure);
  });
  for (const item of document.querySelectorAll(".server"))
    item.textContent = window.location.host;
  window
    .fetch("/version")
    .then((response) => response.text())
    .then((version) => {
      for (const item of document.querySelectorAll(".version"))
        item.textContent = version;
    })
    .catch(() => {
      get("#credentials .error").textContent = "Gateway unavailable.";
    });
}
