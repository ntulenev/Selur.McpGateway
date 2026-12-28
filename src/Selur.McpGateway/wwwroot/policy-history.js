import { reviewDetails } from "./access-review.js";
export function createHistory(workspace) {
  const { show, dialog, fields, submit, cancel, request, field, view } =
    workspace;
  const { node, button } = view;
  return function history(version, revision) {
    show("Policy history", "Search", async () => {
      await load();
      return true;
    });
    const filters = node("div", null, "policy-filters");
    fields.append(filters);
    const controls = {};
    for (const name of ["actor", "revision", "agent", "role", "tool"]) {
      const input = field(name[0].toUpperCase() + name.slice(1), name, {
        type: name === "revision" ? "number" : "text",
      });
      input.required = false;
      controls[name] = input;
      filters.append(input.parentElement);
    }
    if (revision) controls.revision.value = String(revision);
    if (version)
      fields.append(
        node("p", "Original permission version · " + version),
        button("Show all revisions", () => history()),
      );
    const list = node("div", null, "policy-list");
    fields.append(list);
    cancel.textContent = "Close";
    if (!dialog.open) dialog.showModal();
    let sequence = 0;
    let search;
    async function load(before) {
      if (!before) {
        search = new URLSearchParams();
        if (version) search.set("version", version);
        for (const [key, input] of Object.entries(controls))
          if (input.value.trim()) search.set(key, input.value.trim());
        list.replaceChildren();
      }
      const query = new URLSearchParams(search);
      if (before) query.set("before", before);
      const ticket = ++sequence;
      const pending = node("p", "Loading history…");
      list.append(pending);
      try {
        const rows = await request("policy-history?" + query);
        if (!list.isConnected || ticket !== sequence) return;
        pending.remove();
        if (!rows.length)
          list.append(
            node("p", "No more retained changes match these filters."),
          );
        for (const item of rows) {
          const summary = item.summary;
          const section = node("details");
          section.open = !!version || rows.length === 1;
          section.append(
            node(
              "summary",
              "#" +
                item.revision +
                " · " +
                summary.action +
                " · " +
                summary.actor,
            ),
            node("small", new Date(summary.at).toLocaleString()),
            node("p", summary.target),
          );
          if (summary.review)
            section.append(reviewDetails(node, summary.review, false));
          if (!item.changes.length)
            section.append(node("small", "Summary only"));
          for (const change of item.changes) {
            const line = node("section");
            const target = node("strong", change.after.edit.target);
            if (change.supportsReversal) {
              const check = node("input");
              check.type = "checkbox";
              check.value = change.after.edit.key;
              const label = node("label", null, "check");
              label.append(check, target);
              line.append(label);
            } else {
              line.append(
                target,
                node(
                  "p",
                  "Approval was unchanged. Output settings must be edited separately.",
                ),
              );
            }
            if (
              change.supportsReversal &&
              !change.after.edit.assignment &&
              !change.after.edit.role
            )
              line.append(
                node(
                  "p",
                  "Reversal changes approval only. Current output settings will stay in place.",
                ),
              );
            for (const [label, point] of [
              ["Before", change.before],
              ["After", change.after],
            ]) {
              line.append(node("p", label + " · " + point.edit.summary));
              if (!point.edit.assignment && !point.edit.role)
                line.append(
                  node(
                    "p",
                    "Output · " +
                      (point.projection?.join(", ") ||
                        (point.trustedText === true
                          ? "Trusted text"
                          : "Not recorded")),
                  ),
                );
              if (point.version) line.append(node("code", point.version));
            }
            section.append(line);
          }
          if (item.changes.some((change) => change.supportsReversal)) {
            const issue = node("p", null, "error");
            const reverse = button("Compare reversal", async () => {
              reverse.disabled = true;
              try {
                const selected = Array.from(
                  section.querySelectorAll("input:checked"),
                  (row) => row.value,
                );
                if (!selected.length)
                  throw new Error(
                    "Select at least one target in this revision.",
                  );
                const state = await request("state");
                const preview = await request(
                  "policy-history/" + item.revision + "/reverse",
                  "POST",
                  selected,
                );
                if (section.isConnected) workspace.drafts(state, preview, true);
              } catch (error) {
                issue.textContent = error.message;
              } finally {
                reverse.disabled = false;
              }
            });
            section.append(view.group(reverse), issue);
          }
          list.append(section);
        }
        if (rows.length === 25) {
          const more = button("Older revisions", () => {
            more.remove();
            load(rows.at(-1).revision);
          });
          list.append(more);
        }
      } catch (e) {
        pending.textContent = e.message;
        pending.className = "error";
      }
    }
    load();
  };
}
