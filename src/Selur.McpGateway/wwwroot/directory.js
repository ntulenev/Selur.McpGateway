import { createResources } from "./resources.js";
import { createPermissions } from "./permissions.js";
import { createAudit } from "./audit.js";
import { createReviews } from "./reviews.js";

export function createDirectory(
  view,
  editor,
  explorer,
  inspector,
  send,
  notify,
  request,
) {
  const { node, button } = view;
  const { explore } = explorer;
  const code = (text) => node("code", text);
  const fields = (items, label) => ({
    label,
    items: [
      ["", "All " + label.toLowerCase()],
      ...items.map((value) => [value, value]),
    ],
  });
  const summary = (count, total, what) =>
    (count === total ? "" : count + " of ") + total + " " + what;
  const nothing = [
    "No matches",
    "Try a different search or reset the filters.",
  ];
  function agentLabel(name) {
    const label = node("div", null, "identity");
    const initials = name
      .split(/[._-]/)
      .filter(Boolean)
      .map((part) => part[0])
      .slice(0, 2)
      .join("")
      .toUpperCase();
    const avatar = node("span", initials, "avatar");
    avatar.setAttribute("aria-hidden", "true");
    label.append(avatar, node("strong", name));
    return label;
  }

  function budget(records, name, revision, service = false) {
    const usage = records?.find((row) => row.name === name) ?? {
      name,
      limit: 0,
      used: 0,
    };
    const label = service ? "Capacity" : "Budget";
    return button(
      label + (usage.limit ? " " + usage.used + "/" + usage.limit : ""),
      () => editor.limit(usage, service, revision),
    );
  }

  function reference(id) {
    const details = node("details");
    const label = node("summary", id.slice(0, 8) + "…");
    label.title = "Show full reference";
    details.append(label, code(id));
    return details;
  }

  const directory = {
    view,
    editor,
    explore,
    inspector,
    send,
    notify,
    request,
    agentLabel,
    budget,
    fields,
    code,
    summary,
    nothing,
    reference,
  };
  return {
    ...createResources(directory),
    ...createPermissions(directory),
    ...createAudit(directory),
    ...createReviews(directory),
  };
}
