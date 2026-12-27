export function createBaselines({
  show,
  field,
  dialog,
  fields,
  submit,
  cancel,
  view,
  request,
  history,
  drafts,
}) {
  const { node, button, group } = view;
  function showList(title) {
    show(title, "Close", async () => {});
    submit.hidden = true;
    cancel.textContent = "Close";
    if (!dialog.open) dialog.showModal();
  }
  return async function baselines(state) {
    showList("Role comparison");
    const roles = [...new Set(state.grants.map((g) => g.role))].sort();
    const list = node("div", null, "policy-list");
    const message = node("p", "Loading baselines…");
    fields.append(
      node(
        "p",
        "Pin a published role to compare its grants and tool controls with local policy. Pinning leaves live access unchanged.",
      ),
    );
    if (roles.length) fields.append(group(button("Pin role", () => pin())));
    fields.append(message, list);
    function pin(existing) {
      show(
        existing ? "Replace baseline" : "Pin published role",
        existing ? "Confirm replacement" : "Pin baseline",
        async (data) => {
          const result = await request("baselines", "POST", {
            name: existing?.name ?? data.name,
            role: existing?.role ?? data.role,
            revision: state.revision,
            replace: existing?.version ?? 0,
          });
          await compare(result);
          return true;
        },
      );
      if (existing)
        fields.append(
          node(
            "strong",
            existing.name + " · v" + existing.version + " · " + existing.role,
          ),
          node(
            "p",
            "The previous version will remain in history. Existing exceptions do not transfer.",
          ),
        );
      else {
        field("Baseline name", "name", {
          hint: "reporting",
          pattern: "[A-Za-z0-9][A-Za-z0-9._\\-]{0,62}",
        });
        field("Published role", "role", { items: roles });
      }
      fields.append(
        node("p", "Pin all grants at revision " + state.revision + "."),
      );
    }
    try {
      const items = await request("baselines");
      if (!list.isConnected) return;
      message.textContent = items.length
        ? "Select the current version or inspect an earlier one."
        : "No pinned roles.";
      const seen = new Set();
      for (const item of items) {
        const row = node("section");
        const actions = group(button("Compare", () => compare(item)));
        if (!seen.has(item.name))
          actions.append(button("Replace", () => pin(item)));
        row.append(
          node("strong", item.name + " · v" + item.version + " · " + item.role),
          node(
            "small",
            "Pinned by " +
              item.author +
              " at revision " +
              item.revision +
              (seen.has(item.name) ? " · History" : " · Current"),
          ),
          actions,
        );
        list.append(row);
        seen.add(item.name);
      }
    } catch (error) {
      message.textContent = error.message;
    }
    async function compare(item) {
      showList("Compare role");
      const path =
        "baselines/" + encodeURIComponent(item.name) + "/" + item.version;
      const list = node("div", null, "policy-list");
      const status = node("p", "Comparing…");
      fields.append(status, list);
      try {
        const data = await request(path);
        if (!list.isConnected) return;
        const { baseline, differences } = data;
        status.textContent =
          baseline.name +
          " · v" +
          baseline.version +
          " · " +
          baseline.role.value +
          " · Revision " +
          baseline.revision +
          " → " +
          data.revision;
        const pinned = node("details");
        pinned.append(
          node("summary", "Pinned grants · " + baseline.entries.length),
        );
        for (const entry of baseline.entries) {
          const edit = entry.point.edit;
          pinned.append(
            node(
              "p",
              edit.summary +
                (edit.origin ? " · Mapped from " + edit.origin : ""),
            ),
            node("small", controls(entry.contract)),
          );
        }
        list.append(pinned);
        if (!differences.length)
          list.append(node("strong", "All grants match."));
        const selection = [];
        const exceptions = node("details");
        const deferred = differences.filter((d) => d.exception);
        exceptions.append(
          node("summary", "Local exceptions · " + deferred.length),
        );
        const pending = differences.length - deferred.length;
        if (differences.length)
          list.append(
            node(
              "p",
              pending +
                (pending === 1 ? " difference" : " differences") +
                " to review · " +
                deferred.length +
                " deferred",
            ),
          );
        for (const diff of differences) {
          const live = diff.observed.edit;
          const row = node("section");
          row.append(
            node("strong", diff.kind + " · " + live.tool.qualified),
            node(
              "p",
              "Pinned · " + (diff.expected?.point.edit.summary ?? "No grant"),
            ),
            node("small", controls(diff.expected?.contract)),
            node("p", "Live · " + (live.enabled ? live.summary : "No grant")),
            node("small", controls(diff)),
          );
          if (diff.actor)
            row.append(
              button("Revision " + diff.revision + " · " + diff.actor, () =>
                history(null, diff.revision),
              ),
            );
          else row.append(node("small", "No retained author for this change."));
          if (diff.exception) {
            const entry = diff.exception;
            row.append(
              node(
                "p",
                entry.owner +
                  " · " +
                  entry.reason +
                  " · Review by " +
                  new Date(entry.until).toLocaleString(),
              ),
            );
            exceptions.append(row);
            continue;
          }
          if (data.current) {
            if (diff.canCorrect) {
              const label = node("label");
              const check = node("input");
              check.type = "checkbox";
              selection.push([live.key, check]);
              label.append(
                check,
                node("span", "Correct " + live.tool.qualified),
              );
              row.append(label);
            } else
              row.append(
                node(
                  "small",
                  "Manual review required. No automatic restoration.",
                ),
              );
            if (diff.kind !== "Expired" && diff.observed.registration)
              row.append(
                button("Record exception", () => {
                  show(
                    "Local exception",
                    "Save exception",
                    async ({ reason, until }) => {
                      await request(path + "/exceptions", "POST", {
                        revision: data.revision,
                        key: live.key,
                        reason,
                        until: new Date(until + "Z").toISOString(),
                      });
                      await compare(item);
                      return true;
                    },
                  );
                  fields.append(
                    node("strong", live.target),
                    node(
                      "p",
                      "You own this exception. A changed permission or the deadline returns it to review without modifying access.",
                    ),
                  );
                  field("Reason", "reason", {
                    items: ["Local requirement", "Migration", "Incident"],
                  });
                  field("Review by (UTC)", "until", { type: "datetime-local" });
                }),
              );
          }
          list.append(row);
        }
        if (deferred.length) list.append(exceptions);
        if (selection.length) {
          const error = node("p", null, "error");
          fields.append(
            error,
            group(
              button(
                "Compare selected corrections",
                async () => {
                  const keys = selection
                    .filter(([, input]) => input.checked)
                    .map(([key]) => key);
                  if (!keys.length || keys.length > 32) {
                    error.textContent = "Select 1–32 permissions.";
                    return;
                  }
                  try {
                    const live = await request("state");
                    const result = await request(path + "/correct", "POST", {
                      revision: data.revision,
                      keys,
                    });
                    if (list.isConnected) drafts(live, result);
                  } catch (problem) {
                    error.textContent = problem.message;
                  }
                },
                "primary",
              ),
            ),
          );
        }
      } catch (error) {
        status.textContent = error.message;
      }
      function controls(item) {
        if (item?.review == null) return "";
        return (
          (item.review ? "Approval required" : "Direct calls") +
          " · Output " +
          (item.projection.join(", ") || "unrestricted")
        );
      }
    }
  };
}
