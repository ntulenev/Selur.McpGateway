export const supportedTool = (tool) => tool.supported !== false;

export function qualified(tool) {
  return tool.source + "__" + tool.tool;
}

export function restrictions(grant) {
  return (
    (grant.incompatible ? "Needs review · " : "") +
      grant.rules
        .map(
          (rule) =>
            rule.name +
            " = " +
            (rule.values.length ? JSON.stringify(rule.values) : "any scalar"),
        )
        .join(", ") || "No extra fields"
  );
}

export function remaining(item, now = Date.now()) {
  if (!item.expires) return "";
  const minutes = Math.ceil((Date.parse(item.expires) - now) / 60000);
  return minutes <= 0
    ? " · Expired"
    : " · " +
        (minutes < 60 ? minutes + "m" : Math.ceil(minutes / 60) + "h") +
        " left";
}
const active = (item, now) => !item.expires || Date.parse(item.expires) > now;
export function agentAccess(state, agent, now = Date.now()) {
  const bindings = state.assignments
    .filter((assignment) => assignment.agent === agent)
    .map((assignment) => ({
      assignment,
      grants: state.grants.filter(
        (grant) =>
          !state.services?.some(
            (s) => s.source === grant.source && s.disabled,
          ) && matches(assignment, grant, state.tools, now),
      ),
    }));
  if (state.suspended?.includes(agent))
    for (const item of bindings) item.grants = [];
  const tools = new Set(
    bindings.flatMap((binding) => binding.grants.map(qualified)),
  );
  return { bindings, tools };
}

export function auditRows(entries, includes, outcome, sort) {
  const rows = entries.filter(
    (entry) =>
      (!outcome || entry.outcome === outcome) &&
      includes(entry.agent, entry.tool),
  );
  if (sort === "slowest") rows.sort((a, b) => b.milliseconds - a.milliseconds);
  if (sort === "oldest") rows.reverse();
  return rows;
}

export function matches(binding, policy, tools, now = Date.now()) {
  const definition = tools.find((t) => qualified(t) === qualified(policy));
  return (
    !policy.incompatible &&
    binding.role === policy.role &&
    definition &&
    definition.supported !== false &&
    active(binding, now) &&
    active(policy, now) &&
    definition.parameters.includes("project") === (binding.project !== "global")
  );
}

export function parseValues(text) {
  if (!text.trim()) return [];
  const values = text.split(",").map((value) => value.trim());
  if (values.some((value) => !value))
    throw new Error("Enter a value after each comma.");
  return [...new Set(values)];
}

export function currentPolicy(state, path, target) {
  const sameTool = (item) => qualified(item) === qualified(target);
  if (path === "review") {
    const tool = state.tools.find(sameTool);
    if (!tool) return "The tool is no longer available.";
    const output =
      state.services.find((service) => service.source === target.source)
        ?.importedFields ?? tool.projection;
    return (
      "Current approval: " +
      (tool.review ? "required" : "off") +
      ". Output: " +
      (output?.join(", ") || "trusted text") +
      "."
    );
  }
  const assignment = path === "assign" || path === "revoke";
  const item = assignment
    ? state.assignments.find(
        (a) =>
          a.agent === target.agent &&
          a.role === target.role &&
          a.project === target.project,
      )
    : state.grants.find((g) => sameTool(g) && g.role === target.role);
  if (!item) return "The permission is no longer present.";
  const until = item.expires ? "Expires " + item.expires + "." : "No expiry.";
  return assignment
    ? "Current assignment: " + until
    : "Current grant: " + restrictions(item) + ". " + until;
}

// Keep one timer per visible directory, anchored to the server's observation time.
export function accessClock(state, window, document, started = Date.now()) {
  const observed = state.asOf ? Date.parse(state.asOf) : started;
  const now = () => observed + (Date.now() - started);
  const deadlines = [...state.assignments, ...state.grants]
    .map((item) => Date.parse(item.expires))
    .filter((time) => time > observed)
    .sort((a, b) => a - b);
  const longestTimeout = 2 ** 31 - 1;
  let timer, update;
  let next = 0;
  function check() {
    window.clearTimeout(timer);
    if (document.hidden) return;
    const time = now();
    if (deadlines[next] <= time) {
      while (deadlines[next] <= time) next++;
      update();
    }
    if (next < deadlines.length)
      timer = window.setTimeout(
        check,
        Math.min(longestTimeout, deadlines[next] - time),
      );
  }
  return {
    now,
    listen(refresh) {
      update = refresh;
      document.addEventListener("visibilitychange", check);
      check();
    },
    stop() {
      window.clearTimeout(timer);
      document.removeEventListener("visibilitychange", check);
    },
  };
}
