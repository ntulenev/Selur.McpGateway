import { parsePolicyJson } from "./policy-json.js";
import { reviewDetails } from "./access-review.js";
import { qualified, supportedTool } from "./policy.js";

export function createDrafts({
  field,
  fields,
  dialog,
  show,
  view,
  assign,
  policy,
  send,
  request,
}) {
  const { node, button, group } = view;
  return function start(state, existing, inverse = false) {
    // Only drafts created here have the full edit list. A comparison received
    // from another workflow may also carry server-side publication checks.
    const edits = [];
    const tools = state.tools.filter(supportedTool);
    const open = () => {
      if (!dialog.open) dialog.showModal();
    };
    function choose() {
      show("Stage a policy change", "Continue", async ({ action }) => {
        if (action === "Assign or update role")
          assign(state, null, null, (value) => stage("assignment", value));
        if (action === "Grant or update tool")
          policy(state, null, null, (value) => stage("grant", value));
        if (action === "Revoke role")
          remove(
            "assignment",
            state.assignments,
            (a) => a.agent + " / " + a.role + " / " + a.project,
          );
        if (action === "Withdraw grant")
          remove("grant", state.grants, (g) => g.role + " / " + qualified(g));
        if (action === "Change approval") {
          show("Stage approval rule", "Compare access", (data) => {
            const item = state.tools.find((t) => qualified(t) === data.tool);
            const review = data.mode === "Required";
            return stage(
              "review",
              { source: item.source, tool: item.tool, review },
              review,
            );
          });
          field("Tool", "tool", { items: tools.map(qualified) });
          field("Human approval", "mode", { items: ["Required", "Off"] });
        }
        return true;
      });
      const actions = [];
      if (state.agents.length) actions.push("Assign or update role");
      if (state.assignments.length) actions.push("Revoke role");
      if (tools.length) actions.push("Grant or update tool", "Change approval");
      if (state.grants.length) actions.push("Withdraw grant");
      field("Policy action", "action", { items: actions });
      fields.append(
        node(
          "p",
          "Live access stays unchanged until publication. Closing the draft discards staged edits.",
        ),
      );
      open();
    }
    function remove(kind, items, label) {
      show("Stage removal", "Compare access", (data) =>
        stage(
          kind,
          items.find((i) => label(i) === data.target),
          false,
        ),
      );
      field("Remove access", "target", { items: items.map(label) });
    }
    async function stage(kind, value, enabled = true) {
      const next = { kind, enabled, [kind]: value };
      const draft = await request("drafts", "POST", {
        revision: state.revision,
        edits: [...edits, next],
      });
      edits.push(next);
      review(draft);
      return true;
    }
    function review(draft, reversing = false) {
      show(
        reversing ? "Review reverse draft" : "Policy comparison",
        draft.proposal?.author ? "Approve and publish" : "Publish changes",
        async () => {
          await send("drafts/" + draft.id + "/publish", {});
          show("Policy published", "Review reverse draft", async () => {
            const undo = await request(
              "drafts/" + draft.id + "/reverse",
              "POST",
              {},
            );
            review(undo, true);
            return true;
          });
          dialog.querySelector("#cancel").textContent = "Done";
          fields.append(
            node(
              "p",
              "Live access has changed. A reverse draft requires a separate review and publication.",
            ),
          );
          return true;
        },
      );
      const list = (name, rows, empty) => {
        fields.append(node("strong", name));
        for (const text of rows.length ? rows : [empty])
          fields.append(node("p", text));
      };
      if (draft.proposal?.author)
        fields.append(
          node(
            "strong",
            "Submitted by " +
              draft.proposal.author +
              " · v" +
              draft.proposal.version,
          ),
        );
      list("Staged changes", draft.changes);
      if (draft.review)
        fields.append(reviewDetails(view.node, draft.review, true));
      list("Effective access", draft.impact, "No change to current access.");
      list("Approvals that will expire", draft.approvals, "None");
      for (const check of draft.checks) {
        const group = node("details");
        group.open = !check.passed;
        group.append(
          node(
            "summary",
            check.name +
              " v" +
              check.version +
              " · " +
              (check.required ? "Required" : "Advisory") +
              " · " +
              (check.passed ? "Passed" : "Failed"),
          ),
        );
        for (const [index, c] of check.results.entries()) {
          const line = node("section");
          line.append(
            node("strong", index + 1 + ". " + c.agent + " · " + c.tool),
            node(
              "p",
              "Expected " +
                c.expected +
                " · " +
                (c.expected === c.after ? "Passed" : "Failed"),
              c.expected === c.after ? "" : "error",
            ),
            node("p", "Live · " + c.before + " · " + c.beforeReason),
            node("p", "Draft · " + c.after + " · " + c.afterReason),
          );
          group.append(line);
        }
        fields.append(group);
      }
      if (draft.checks.some((c) => c.required && !c.passed)) {
        fields.append(
          node(
            "p",
            "Publication blocked by required tests. Revise this draft before publishing.",
            "error",
          ),
        );
        dialog.querySelector("#submit").hidden = true;
      }
      fields.append(
        node(
          "small",
          "Review by " + new Date(draft.until).toLocaleTimeString(),
        ),
      );
      const actions =
        existing || reversing || draft.review || draft.proposal
          ? group()
          : group(button("Add change", choose));
      if (
        !draft.proposal?.author &&
        dialog.ownerDocument.querySelector("#console").dataset.named === "true"
      ) {
        actions.append(
          button("Save proposal", () => {
            show("Save proposal", "Save", async (data) => {
              const saved = await request(
                "proposals/save/" + draft.id,
                "POST",
                data,
              );
              show("Proposal saved", "Done", async () => {});
              dialog.querySelector("#cancel").hidden = true;
              fields.append(
                node(
                  "p",
                  saved.title +
                    " · v" +
                    saved.version +
                    " · Open in Access → Proposals.",
                ),
              );
              return true;
            });
            field("Proposal name", "title").maxLength = 80;
            fields.append(
              node(
                "small",
                "Private for 30 days after the last edit. Saving does not change live access.",
              ),
            );
          }),
        );
      }
      fields.append(actions);
      if (state.agents.length && state.tools.length) {
        const sample = () => {
          show("Test both policies", "Check access", async (data) => {
            const result = await request(
              "drafts/" + draft.id + "/test",
              "POST",
              { ...data, arguments: parsePolicyJson(data.arguments) },
            );
            const effect = (value) => (value ? "Allowed" : "Denied");
            output.textContent =
              "Live · " +
              effect(result.before) +
              " (" +
              result.beforeReason +
              ")" +
              " → Draft · " +
              effect(result.after) +
              " (" +
              result.afterReason +
              ")";
            return true;
          });
          field("Agent", "agent", { items: state.agents });
          field("Tool", "tool", { items: state.tools.map(qualified) });
          field("Arguments (JSON)", "arguments", {
            value: '{"project":"CORE"}',
          });
          const output = node("p");
          output.setAttribute("role", "status");
          fields.append(
            output,
            button("Back to comparison", () => review(draft, reversing)),
          );
        };
        actions.append(button("Test sample", sample));
      }
    }
    if (existing) review(existing, inverse);
    else choose();
  };
}
