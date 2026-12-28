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
  constraint,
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
  if (constraint && constraint.type !== "string") {
    box.append(
      node(
        "small",
        name +
          " uses the " +
          constraint.type +
          " type" +
          ". Only values allowed by the tool schema can be used. Exact string lists do not apply.",
      ),
    );
    if (current?.values.length)
      box.append(
        node(
          "p",
          "Stored restriction " +
            JSON.stringify(current.values) +
            " cannot match. Select Allow any scalar to change this grant.",
          "error",
        ),
      );
    const update = () => {
      box.hidden = !checked.checked;
      any.required = checked.checked;
    };
    checked.onchange = update;
    update();
    area.append(box);
    return {
      name,
      checked,
      values: () => {
        if (!any.checked)
          throw new Error("Confirm Allow any scalar for " + name + ".");
        return [];
      },
    };
  }
  const limits = [];
  if (constraint?.choices)
    limits.push("Allowed strings " + JSON.stringify(constraint.choices));
  if (constraint?.minimumLength != null)
    limits.push("Minimum length " + constraint.minimumLength);
  if (constraint?.maximumLength != null)
    limits.push("Maximum length " + constraint.maximumLength);
  if (limits.length) box.append(node("small", limits.join(" · ")));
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
    values: () => {
      if (any.checked) return [];
      const values = exactValues(input.value);
      for (const value of values) {
        const length = [...value].length;
        if (
          (constraint?.choices && !constraint.choices.includes(value)) ||
          (constraint?.minimumLength != null &&
            length < constraint.minimumLength) ||
          (constraint?.maximumLength != null &&
            length > constraint.maximumLength)
        )
          throw new Error("Check the allowed values for " + name + ".");
      }
      return values;
    },
  };
}
