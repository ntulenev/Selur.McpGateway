export function createProposals(workspace) {
  const { show, dialog, field, fields, cancel, submit, view, request, drafts } =
    workspace;
  const { node, button, group } = view;
  return async function proposals(state) {
    show("Saved proposals", "Close", async () => {});
    submit.hidden = true;
    cancel.textContent = "Close";
    const list = node("div", null, "policy-list");
    fields.append(
      node("p", "Private proposals expire 30 days after their last edit."),
      list,
    );
    if (!dialog.open) dialog.showModal();
    list.textContent = "Loading…";
    try {
      const items = await request("proposals");
      if (!list.isConnected) return;
      list.textContent = items.length ? "" : "No saved proposals.";
      for (const item of items) {
        const path = "proposals/" + item.id + "/" + item.version;
        const row = node("details");
        row.append(
          node("summary", item.title + " · v" + item.version),
          node(
            "small",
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
        actions.append(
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
                true,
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
