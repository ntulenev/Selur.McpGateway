export function qualified(tool) {
  return tool.source + "__" + tool.tool;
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
