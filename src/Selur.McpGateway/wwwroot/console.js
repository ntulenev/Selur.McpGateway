import { accessClock, currentPolicy } from "./policy.js";
import { parsePolicyJson } from "./policy-json.js";
import { createView } from "./view.js";
import { createEditor } from "./editor.js";
import { createDirectory } from "./directory.js";
import { createExplorer } from "./explorer.js";
import { createInspector } from "./inspector.js";

export function createConsole(document, window) {
  const view = createView(document);
  const explorer = createExplorer(document, view);
  const inspector = createInspector(document, view);
  const get = (selector) => document.querySelector(selector);
  const login = get("#login"),
    workspace = get("#console"),
    work = get("#work");
  const notice = get("#notice");
  const endpoint = window.location.origin + "/mcp";
  const copy = (text) => window.navigator.clipboard.writeText(text);
  let navigationDeferred = false;
  const editor = createEditor(
    document,
    view,
    send,
    copy,
    request,
    () => {
      if (!navigationDeferred) return;
      navigationDeferred = false;
      navigate();
    },
    refreshAccounts,
  );
  let token = "",
    generation = 0,
    session = 0,
    clock,
    timer;
  const pages = createDirectory(
    view,
    editor,
    explorer,
    inspector,
    send,
    notify,
    request,
  );
  const route = () => window.location.hash.slice(1).split("?")[0];
  const page = () => (Object.hasOwn(pages, route()) ? route() : "agents");
  const messages = {
    assign: "Role assigned.",
    revoke: "Role revoked.",
    openapi: "OpenAPI catalog saved.",
    services: "Service connected.",
    grant: "Tool grant saved.",
    deny: "Tool grant removed.",
    refresh: "Tool catalog refreshed.",
  };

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
    const origin = session;
    const response = await window.fetch("/api/" + path, {
      method,
      headers: {
        Authorization: "Bearer " + token,
        "Content-Type": "application/json",
      },
      body:
        data instanceof Blob || data instanceof Uint8Array
          ? data
          : JSON.stringify(data),
    });
    if (origin !== session)
      throw new DOMException("Session ended.", "AbortError");
    const permission = response.headers.get("X-Selur-Permission");
    if (permission) {
      workspace.dataset.permission = permission;
      workspace.dataset.named =
        response.headers.get("X-Selur-Named") || "false";
    }
    if (response.status === 403)
      throw new Error("Your operator role does not allow this action.");
    if (!response.ok) {
      if (
        (path === "preview" || path.endsWith("/test")) &&
        response.status === 400
      )
        throw new Error(
          "Check the sample for duplicate properties or invalid arguments.",
        );
      if (path === "suites" && response.status === 400)
        throw new Error(
          "Check the suite for duplicate properties, invalid cases or missing fields.",
        );
      if (path === "role-templates/inspect" && response.status === 400)
        throw new Error(
          "Check the role file for invalid JSON, duplicate properties or missing fields.",
        );
      if (response.status === 401)
        throw new Error("The operator token was not accepted.");
      const problem = await response.json().catch(() => ({}));
      const error = new Error(
        problem.detail || "Could not complete the request.",
      );
      error.status = response.status;
      throw error;
    }
    if (response.status === 204) return null;
    if (path === "suites") return parsePolicyJson(await response.text());
    return response.json();
  }

  function selectPage(name) {
    for (const link of document.querySelectorAll("nav a")) {
      if (link.hash === "#" + name) link.setAttribute("aria-current", "page");
      else link.removeAttribute("aria-current");
    }
  }

  async function load() {
    const current = ++generation;
    const name = page();
    const routes = {
      operators: ["operators", "changes"],
      metrics: ["metrics", "deliveries"],
    };
    // Alerts can finish after a permission expires. Keep the directory's own arrival time.
    let receivedAt;
    async function directory() {
      const state = await request("state");
      receivedAt = Date.now();
      return state;
    }
    const [counts, data] = await Promise.all([
      request("alerts"),
      routes[name]
        ? Promise.all(routes[name].map((path) => request(path)))
        : ["audit", "approvals"].includes(name)
          ? request(name)
          : directory(),
    ]);
    if (current !== generation) return;
    selectPage(name);
    showCounts(counts);
    inspector.close();
    clock?.stop();
    clock = ["agents", "access"].includes(name)
      ? accessClock(data, window, document, receivedAt)
      : null;
    work.replaceChildren(...pages[name](data, counts, clock));
    const ref = new URLSearchParams(window.location.hash.split("?")[1]).get(
      "reference",
    );
    if (!editor.protectsToken() && ref && /^[a-f0-9]{32}$/.test(ref)) {
      window.history.replaceState(null, "", "#" + name);
      if (name === "audit") await editor.timeline(ref);
      if (name === "approvals") await editor.review(ref).catch(failure);
    }
    return data;
  }

  function showCounts(counts) {
    for (const [name, count] of [
      ["approvals", counts.pending],
      ["audit", counts.unresolved],
    ]) {
      const link = get('nav a[href="#' + name + '"]');
      let badge = link.querySelector(".counter");
      if (!badge) {
        badge = view.node("span", null, "counter");
        badge.setAttribute("aria-hidden", "true");
        link.append(badge);
      }
      badge.hidden = !count;
      badge.textContent = String(count);
      badge.classList.toggle(
        "urgent",
        name === "approvals" && counts.expiring > 0,
      );
      link.title =
        name === "approvals"
          ? count + " waiting · " + counts.expiring + " expiring"
          : count + " unresolved";
    }
  }
  window.setInterval(async () => {
    if (!token || document.hidden || workspace.hidden) return;
    const current = generation;
    try {
      const counts = await request("alerts");
      if (current === generation && token) showCounts(counts);
    } catch (problem) {
      if (current === generation) failure(problem);
    }
  }, 30000);
  const failure = (error) => {
    if (error.name !== "AbortError") notify(error.message, true);
  };

  // A committed credential is available even if the directory is offline.
  function refreshAccounts() {
    clock?.stop();
    work.replaceChildren(view.node("p", "Refreshing accounts…"));
    if (!navigationDeferred) loadPage();
  }

  function loadPage() {
    const refresh = load();
    const ticket = generation;
    refresh.catch((error) => {
      if (ticket !== generation) return;
      clock?.stop();
      selectPage(page());
      work.replaceChildren(
        view.node("p", "Use Refresh to retry loading this page."),
      );
      failure(error);
    });
  }

  async function send(path, data, method = "POST") {
    let result;
    try {
      result = await request(path, method, data);
    } catch (error) {
      if (error.status === 409 && data?.condition) {
        const latest = await load().catch(() => null);
        if (latest?.tools) {
          error.message +=
            " " +
            currentPolicy(latest, path, data) +
            " Close and reopen to edit the latest policy.";
        }
      }
      throw error;
    }
    if (navigationDeferred) return result;
    try {
      await load();
      if (token)
        notify(
          method === "DELETE"
            ? "Access removed."
            : path.startsWith("refresh?") && data.key
              ? "Service key rotated."
              : messages[path] || "",
        );
    } catch (error) {
      failure(error);
    }
    return result;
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
    ++session;
    navigationDeferred = false;
    editor.reset();
    token = "";
    workspace.hidden = true;
    delete workspace.dataset.permission;
    delete workspace.dataset.named;
    clock?.stop();
    clock = null;
    explorer.reset();
    inspector.close();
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
  get("#reload").onclick = async (event) => {
    const button = event.currentTarget;
    button.disabled = true;
    try {
      await load();
      if (token) notify("Refreshed.");
    } catch (error) {
      failure(error);
    } finally {
      button.disabled = false;
    }
  };
  function navigate() {
    if (editor.protectsToken()) {
      // The URL already reflects the latest Back or Forward action.
      navigationDeferred = true;
      return;
    }
    editor.reset();
    if (token && !workspace.hidden) loadPage();
  }
  window.addEventListener("hashchange", navigate);
  window.addEventListener("beforeunload", (event) => {
    if (editor.protectsToken()) event.preventDefault();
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
