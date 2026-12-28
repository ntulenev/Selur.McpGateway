import { remaining, qualified, restrictions } from "./policy.js";

export function createInspector(document, view) {
  const { node } = view;
  const panel = document.querySelector("#inspector");
  const content = panel.querySelector(".details");
  function close() {
    panel.close();
    content.replaceChildren();
    panel.querySelector("h2").textContent = "";
  }

  panel.querySelector("button").onclick = close;
  panel.oncancel = (event) => {
    event.preventDefault();
    close();
  };

  function render(agent, bindings, now) {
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
        assignment.role + remaining(assignment, now),
      );
      group.append(heading);
      if (!grants.length)
        group.append(node("p", "No tool grants apply in this project."));
      for (const grant of grants) {
        const entry = node("div", null, "permission");
        entry.append(
          node("code", qualified(grant)),
          node(
            "p",
            restrictions(grant) + remaining(grant, now),
            "rule-summary",
          ),
        );
        group.append(entry);
      }
      content.append(group);
    }
  }
  function refresh(accounts, now) {
    if (!panel.open) return;
    const agent = panel.querySelector("h2").textContent;
    const account = accounts.find((item) => item.name === agent);
    if (account) render(agent, account.bindings, now);
  }
  function open(agent, bindings, now) {
    render(agent, bindings, now);
    panel.showModal();
    panel.scrollTop = 0;
  }
  return { open, refresh, close };
}
