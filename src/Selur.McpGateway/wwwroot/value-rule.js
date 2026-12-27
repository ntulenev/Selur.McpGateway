export function exactValues(text) {
  let list;
  try {
    list = JSON.parse(text);
  } catch {
    throw new Error('Use a JSON list such as ["Open", "Done"].');
  }
  if (
    !Array.isArray(list) ||
    !list.length ||
    list.some((value) => typeof value !== "string" || !value.length)
  )
    throw new Error(
      "Provide at least one nonempty string for a restricted field.",
    );
  return [...new Set(list)];
}

export function createValueRule(
  { node },
  area,
  name,
  checked,
  current,
  mandatory,
) {
  const box = node("div");
  const any = node("input");
  any.type = "checkbox";
  any.checked = !mandatory && current?.values.length === 0;
  if (!mandatory) {
    const label = node("label", null, "check");
    label.append(any, "Allow any scalar for " + name);
    box.append(label);
  }
  const input = node("textarea");
  input.rows = 2;
  input.placeholder = '["Open", "Done"]';
  input.setAttribute("aria-label", "Allowed values for " + name);
  input.value = current?.values.length ? JSON.stringify(current.values) : "";
  box.append(input);
  const update = () => {
    box.hidden = !checked.checked;
    input.disabled = !checked.checked || any.checked;
    input.hidden = any.checked;
    input.required = !input.disabled;
  };
  checked.onchange = any.onchange = update;
  update();
  area.append(box);
  return {
    name,
    checked,
    values: () => (any.checked ? [] : exactValues(input.value)),
  };
}
