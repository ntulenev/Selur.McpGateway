import { parsePolicyJson } from "./policy-json.js";
export function createSuites({ show, field, fields, view, dialog, request }) {
  const { node, button } = view;
  return async function suites() {
    show("Policy tests", "Done", async () => {});
    const pending = node("p", "Loading test suites…");
    fields.append(pending);
    dialog.showModal();
    try {
      const rows = await request("suites");
      if (!dialog.open || !pending.isConnected) return;
      const display = () => {
        show("Policy tests", "Done", async () => {});
        fields.append(
          node(
            "p",
            "Use synthetic inputs only. Required tests apply to drafts and reverse drafts. Immediate edits remain available.",
          ),
        );
        for (const row of rows) {
          const line = node("div", null, "section");
          line.append(
            node("strong", row.name + " · v" + row.version),
            button("Edit tests", () => edit(row)),
          );
          fields.append(
            line,
            node(
              "p",
              row.cases.length +
                " cases · " +
                (row.required ? "Required" : "Advisory"),
            ),
          );
        }
        fields.append(button("New suite", () => edit(null)));
      };
      function edit(current) {
        show(
          current ? "Edit " + current.name : "New test suite",
          "Save suite",
          async () => {
            const body = parsePolicyJson(input.value);
            if (!current && body?.version !== 0)
              throw new Error(
                "Set version to 0 for a new suite. Use Edit tests to update an existing suite.",
              );
            if (
              current &&
              (body.name !== current.name || body.version !== current.version)
            )
              throw new Error("Keep the original name and version.");
            // Preserve duplicate properties and exact numeric tokens for validation.
            const document = new Blob([input.value], {
              type: "application/json",
            });
            const saved = await request("suites", "POST", document);
            if (current) rows.splice(rows.indexOf(current), 1, saved);
            else rows.push(saved);
            display();
            return true;
          },
        );
        const label = node("label", "Suite JSON");
        const input = node("textarea");
        input.required = true;
        input.spellcheck = false;
        input.rows = 13;
        input.value = JSON.stringify(
          current ?? {
            name: "reporting",
            version: 0,
            required: false,
            cases: [
              {
                agent: "reports",
                tool: "jira__read",
                arguments: { project: "CORE" },
                expected: "Allow",
              },
            ],
          },
          null,
          2,
        );
        label.append(input);
        fields.append(
          label,
          node(
            "small",
            "Paste a suite or edit this example. Use Allow, Deny or Require review. Up to 32 cases and 64 KiB. Set required to true to block failing drafts.",
          ),
        );
      }
      display();
    } catch (error) {
      if (!dialog.open || !pending.isConnected) return;
      fields.replaceChildren(node("p", error.message, "error"));
    }
  };
}
