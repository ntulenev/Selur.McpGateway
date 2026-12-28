import { reviewDetails } from "./access-review.js";

export function createReviews({
  view,
  agentLabel,
  code,
  reference,
  editor,
  notify,
  request,
  send,
}) {
  const { node, button, title, section, table } = view;
  function operators([people, changes]) {
    return [
      title(
        "Operators",
        "Issue individual credentials and trace policy changes.",
        button("Policy history", () => editor.history()),
        button("+ Add operator", editor.operator, "primary"),
      ),
      table(
        ["Name", "Permission", ""],
        people.map((o) => [
          node("strong", o.name),
          o.permission,
          button(
            "Revoke",
            () =>
              editor.confirm(
                "Revoke " + o.name + "?",
                "This token will immediately stop working.",
                "Revoke",
                () =>
                  send(
                    "operators/" +
                      encodeURIComponent(o.name) +
                      "?registration=" +
                      encodeURIComponent(o.registration),
                    null,
                    "DELETE",
                  ),
              ),
            "link danger",
          ),
        ]),
        "No named operators",
        "Add an administrator before disabling bootstrap access.",
      ),
      section("Recent changes"),
      table(
        ["Time", "Operator", "Action", "Target"],
        changes.map((c) => [
          new Date(c.at).toLocaleString(),
          c.actor,
          c.action,
          c.review
            ? reviewDetails(node, c.review, false, c.target)
            : code(c.target),
        ]),
        "No changes yet",
        "Saved policy edits will appear here.",
      ),
    ];
  }

  function approvals(items, counts) {
    const panel = node("div");
    let sequence = 0;
    async function select(mode) {
      const current = ++sequence;
      try {
        const data = await request(
          "approvals" + (mode === null ? "" : "?expiring=" + mode),
        );
        if (current === sequence) panel.replaceChildren(render(data));
      } catch (error) {
        if (current === sequence && panel.isConnected)
          notify(error.message, true);
      }
    }
    const header = title(
      "Approvals",
      "Review the operation before retry. Expiring requests have two minutes or less.",
      button("Waiting · " + counts.pending, () => select(false), "open"),
      button("Expiring · " + counts.expiring, () => select(true), "open"),
      button("Recent", () => select(null), "open"),
    );
    const render = (items) =>
      table(
        ["Agent", "Tool / project", "Reference", "Expires", "Decision", ""],
        items.map((a) => [
          agentLabel(a.agent),
          code(a.tool + " / " + a.project),
          reference(a.id),
          new Date(a.expires).toLocaleString(undefined, {
            month: "short",
            day: "numeric",
            hour: "2-digit",
            minute: "2-digit",
            hourCycle: "h23",
          }),
          a.reviewer
            ? a.status + " · " + a.reviewer + " · " + a.reason
            : node(
                "span",
                a.status,
                a.status === "Waiting" ? "status" : "muted",
              ),
          a.status === "Waiting"
            ? button(
                "Review",
                () =>
                  editor
                    .review(a.id)
                    .catch((error) => notify(error.message, true)),
                "link open decision",
              )
            : "",
        ]),
        "No requests",
        "No matching approvals. Select Recent to see prior decisions.",
      );
    panel.append(render(items));
    return [header, panel];
  }

  return { approvals, operators };
}
