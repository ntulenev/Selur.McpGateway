export function createProposals(workspace) {
  const { show, dialog, field, fields, cancel, submit, view, request, drafts } =
    workspace;
  const { node, button, group } = view;
  return async function proposals(state, inbox = false) {
    show(
      inbox ? "Change requests" : "Saved proposals",
      "Close",
      async () => {},
    );
    submit.hidden = true;
    cancel.textContent = "Close";
    const list = node("div", null, "policy-list");
    fields.append(
      group(
        button(inbox ? "View saved proposals" : "View change requests", () =>
          proposals(state, !inbox),
        ),
      ),
      node(
        "p",
        inbox
          ? "Review policy changes submitted by other administrators. Tool calls use Approvals."
          : "Private proposals expire 30 days after their last edit.",
      ),
      list,
    );
    if (!dialog.open) dialog.showModal();
    list.textContent = "Loading…";
    try {
      const items = await request(inbox ? "proposals/inbox" : "proposals");
      if (!list.isConnected) return;
      list.textContent = items.length
        ? ""
        : inbox
          ? "No pending requests."
          : "No saved proposals.";
      for (const item of items) {
        const path = "proposals/" + item.id + "/" + item.version;
        const row = node("details");
        row.append(
          node("summary", item.title + " · v" + item.version),
          node(
            "small",
            item.author +
              " · " +
              item.status +
              " · " +
              item.plan.source +
              " · Revision " +
              item.plan.revision +
              " · " +
              new Date(item.updated).toLocaleString(),
          ),
        );
        for (const edit of item.plan.edits) row.append(node("p", edit.summary));
        const actions = group();
        const issue = node("p", null, "error");
        row.append(issue);
        const respond = (label, action) =>
          button(label, () => {
            show(label, label, async () => {
              await request(path + "/" + action, "POST", {});
              await proposals(state, inbox);
              return true;
            });
            fields.append(
              node("strong", item.title),
              node(
                "p",
                action === "submit"
                  ? "Share this version with other named administrators for up to ten minutes. Direct edits, personal drafts and emergency revocation remain available."
                  : "This version will leave the inbox. Live policy stays unchanged.",
              ),
            );
          });
        if (item.submission) {
          const basis = item.submission;
          row.append(
            node(
              "small",
              "Review by " +
                new Date(basis.until).toLocaleString() +
                " · Revision " +
                basis.revision,
            ),
          );
          for (const effect of basis.impact) row.append(node("p", effect));
          for (const id of basis.approvals)
            row.append(node("p", "Approval will expire · " + id));
          for (const check of basis.checks) {
            row.append(
              node(
                "p",
                check.name +
                  " v" +
                  check.version +
                  " · " +
                  (check.passed ? "Passed" : "Failed"),
              ),
            );
            for (const example of check.results)
              row.append(
                node(
                  "small",
                  example.agent +
                    " · " +
                    example.tool +
                    " · " +
                    example.before +
                    " → " +
                    example.after +
                    " · Expected " +
                    example.expected,
                ),
              );
          }
          if (inbox)
            actions.append(
              button("Review policy", async () => {
                try {
                  const live = await request("state");
                  const comparison = await request(
                    path + "/review",
                    "POST",
                    {},
                  );
                  if (row.isConnected) drafts(live, comparison);
                } catch (e) {
                  issue.textContent = e.message;
                }
              }),
              respond("Request changes", "actions/return"),
              respond("Decline", "actions/decline"),
            );
          else actions.append(respond("Withdraw", "actions/withdraw"));
          row.append(actions);
          list.append(row);
          continue;
        }
        actions.append(
          respond("Submit for review", "submit"),
          button("Open comparison", async () => {
            try {
              const compared = await request(path);
              if (row.isConnected) inspect(compared, path);
            } catch (e) {
              issue.textContent = e.message;
            }
          }),
        );
        actions.append(
          button("Rename", () => {
            show("Rename proposal", "Rename", async (data) => {
              await request(path + "/rename", "POST", data);
              await proposals(state);
              return true;
            });
            field("Proposal name", "title", { value: item.title }).maxLength =
              80;
          }),
          button(
            "Discard",
            () => {
              show(
                "Discard proposal",
                "Discard",
                async () => {
                  await request(path, "DELETE");
                  await proposals(state);
                  return true;
                },
                { danger: true },
              );
              fields.append(
                node("p", item.title + " · This proposal will be deleted."),
              );
            },
            "link danger",
          ),
        );
        row.append(actions);
        list.append(row);
      }
    } catch (e) {
      list.textContent = e.message;
    }
    function inspect(compared, path) {
      const choices = [];
      show("Compare proposal", "Run checks", async () => {
        const apply = [],
          omit = [];
        for (const [key, choice] of choices) {
          if (choice.value === "Omit") omit.push(key);
          if (choice.value === "Apply proposed edit") apply.push(key);
        }
        const live = await request("state");
        const result = await request(path + "/resume", "POST", {
          revision: compared.revision,
          apply,
          omit,
        });
        drafts(live, result);
        dialog.scrollTop = 0;
        return true;
      });
      const { proposal } = compared;
      fields.append(
        node("strong", proposal.title),
        node(
          "p",
          "Original revision " +
            proposal.plan.revision +
            " · Current revision " +
            compared.revision,
        ),
      );
      const list = node("div", null, "policy-list");
      fields.append(list);
      for (const [i, edit] of proposal.plan.edits.entries()) {
        const row = node("section");
        const changed = compared.conflicts.includes(edit.key);
        row.append(
          node("strong", edit.target),
          view.table(
            ["Original", "Current", "Proposed"],
            [
              [
                proposal.plan.original[i].edit.summary,
                compared.current[i].edit.summary,
                edit.summary,
              ],
            ],
          ),
        );
        const select = field(
          "Resolution for " + edit.target,
          "resolution" + i,
          {
            items: changed
              ? ["Choose a resolution", "Omit", "Apply proposed edit"]
              : ["Apply proposed edit", "Omit"],
          },
        );
        if (changed) {
          select.options[0].value = "";
          row.append(
            node(
              "p",
              "Target changed. Check the current version before applying this edit.",
              "error",
            ),
          );
        }
        choices.push([edit.key, select]);
        row.append(select.parentElement);
        list.append(row);
      }
      fields.append(
        node(
          "small",
          "Publishing consumes this proposal. Save a separate copy to keep a revised selection.",
        ),
      );
    }
  };
}
