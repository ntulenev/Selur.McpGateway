import { remaining, qualified, restrictions } from "./policy.js";

export function createInspector(document, view) {
  const { node } = view;
  const panel = document.querySelector("#inspector");
  const content = panel.querySelector(".details");
  panel.querySelector("button").onclick = () => panel.close();
  panel.onclose = () => content.replaceChildren();

  function open(agent, bindings) {
    panel.querySelector("h2").textContent = agent;
    content.replaceChildren();
    if (!bindings.length)
      content.append(
        node("p", "No roles assigned. This agent cannot call any tools."),
      );
    for (const { assignment, grants } of bindings) {
      const group = node("section");
      const heading = node("h3");
      heading.append(
        node("code", assignment.project, "project"),
        assignment.role + remaining(assignment),
      );
      group.append(heading);
      if (!grants.length)
        group.append(node("p", "No tool grants apply in this project."));
      for (const grant of grants) {
        const entry = node("div", null, "permission");
        entry.append(
          node("code", qualified(grant)),
          node("p", restrictions(grant) + remaining(grant), "rule-summary"),
        );
        group.append(entry);
      }
      content.append(group);
    }
    panel.showModal();
    panel.scrollTop = 0;
  }
  return { open, close: () => panel.close() };
}
