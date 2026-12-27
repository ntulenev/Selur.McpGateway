export function qualified(tool) {
  return tool.source + "__" + tool.tool;
}

export function restrictions(grant) {
  return (
    grant.rules
      .map(
        (rule) =>
          rule.name + " = " + (rule.values.join(" or ") || "any scalar"),
      )
      .join(", ") || "No extra fields"
  );
}

export function agentAccess(state, agent) {
  const bindings = state.assignments
    .filter((assignment) => assignment.agent === agent)
    .map((assignment) => ({
      assignment,
      grants: state.grants.filter((grant) =>
        matches(assignment, grant, state.tools),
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

export function matches(binding, policy, tools) {
  const definition = tools.find((t) => qualified(t) === qualified(policy));
  return (
    binding.role === policy.role &&
    definition &&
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
