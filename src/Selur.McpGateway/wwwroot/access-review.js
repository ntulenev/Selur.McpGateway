const date = (value) =>
  value ? new Date(value).toLocaleString() : "No expiry";

function coverage(node, panel, report) {
  panel.append(
    node(
      "p",
      "Revision " +
        report.revision +
        " · " +
        date(report.from) +
        " – " +
        date(report.through),
    ),
  );
  if (!report.complete)
    panel.append(
      node(
        "p",
        "Incomplete history · Attribution and retention coverage starts " +
          date(report.coverageSince) +
          "." +
          (report.hasUnattributed
            ? " Some earlier dispatches have no policy versions."
            : ""),
        "error",
      ),
    );
}

export function reviewDetails(node, review, expanded, target) {
  const details = node("details", null, "review-evidence");
  details.open = expanded;
  details.append(node("summary", "Access review evidence"));
  if (target) details.append(node("p", target));
  details.append(
    node(
      "p",
      "Draft " +
        review.draftId +
        " · " +
        (review.until ? "Shorten to " + date(review.until) : "Withdraw access"),
    ),
  );
  coverage(node, details, review.report);
  for (const entry of review.report.entries) {
    const last = entry.usage.lastUsed
      ? "Last dispatch " + date(entry.usage.lastUsed)
      : "None observed";
    details.append(
      node("strong", entry.target),
      node(
        "p",
        entry.usage.count +
          " dispatches · " +
          last +
          " · " +
          date(entry.expires),
      ),
      node("small", "Version " + entry.version),
    );
  }
  details.append(node("strong", "Alternative grants"));
  for (const text of review.alternatives.length
    ? review.alternatives
    : ["No other active role covers the full input scope."])
    details.append(node("p", text));
  return details;
}

export function createAccessReport({
  show,
  field,
  fields,
  dialog,
  view,
  request,
  submit,
  document,
  drafts,
}) {
  const { node, table } = view;
  return function accessReport(state) {
    const canStage =
      document.querySelector("#console").dataset.permission === "Administrator";
    let report;
    show("Standing access", "Compare selected", async (data) => {
      if (!canStage || !report) return true;
      const versions = Array.from(
        panel.querySelectorAll("input:checked"),
        (input) => input.value,
      );
      if (!versions.length) throw new Error("Select at least one permission.");
      const draft = await request("access-review/drafts", "POST", {
        days: Number(days.value),
        revision: report.revision,
        versions,
        until:
          data.action === "Shorten expiry"
            ? new Date(data.until + "Z").toISOString()
            : null,
      });
      drafts(state, draft);
      dialog.scrollTop = 0;
      return true;
    });
    submit.hidden = true;
    document.querySelector("#cancel").textContent = "Close";
    const days = field("Review period (days)", "days", {
      items: ["1", "7", "30", "90", "365"],
      value: "30",
    });
    const filter = field("Filter permissions", "filter", {
      type: "search",
      hint: "Agent, role, project or tool",
    });
    filter.required = false;
    const filters = node("div", null, "report-filters");
    filters.append(days.parentElement, filter.parentElement);
    fields.append(filters);
    const panel = node("div", null, "access-report");
    panel.setAttribute("aria-live", "polite");
    fields.append(panel);
    if (canStage) {
      const mode = field("Proposed action", "action", {
        items: ["Withdraw access", "Shorten expiry"],
      });
      const until = field("Earlier expiry (UTC)", "until", {
        type: "datetime-local",
      });
      mode.onchange = () => {
        until.disabled = until.parentElement.hidden =
          mode.value !== "Shorten expiry";
      };
      mode.onchange();
    }
    dialog.showModal();
    let generation = 0;
    async function load() {
      const id = ++generation;
      submit.hidden = true;
      filter.oninput = null;
      report = null;
      panel.replaceChildren(node("p", "Loading dispatch history…"));
      try {
        const result = await request("access-review?days=" + days.value);
        if (id !== generation || !panel.isConnected) return;
        report = result;
        const rows = report.entries.map((entry) => {
          const target = node("details");
          target.append(
            node("summary", entry.target),
            node("p", "Version " + entry.version),
          );
          const name = node("div");
          if (canStage) {
            const check = node("input");
            check.type = "checkbox";
            check.value = entry.version;
            check.setAttribute("aria-label", "Select " + entry.target);
            name.append(check);
          }
          name.append(
            node("small", entry.kind + (entry.effective ? "" : " · Inactive")),
            target,
          );
          return [
            name,
            date(entry.expires),
            String(entry.usage.count),
            entry.usage.lastUsed ? date(entry.usage.lastUsed) : "None observed",
          ];
        });
        panel.replaceChildren();
        coverage(node, panel, report);
        const count = node("small", null, "access-selection");
        panel.append(
          node(
            "p",
            "Each dispatch counts toward one assignment and one grant. Check alternatives before removing access.",
          ),
          count,
          table(
            ["Access", "Expires", "Dispatches", "Last dispatch"],
            rows,
            "No standing access",
            "No unexpired assignments or grants.",
          ),
        );
        const records = Array.from(panel.querySelectorAll("tbody tr"));
        function update() {
          const search = filter.value.trim().toLowerCase();
          let selected = 0,
            visible = 0;
          for (const [index, row] of records.entries()) {
            const entry = report.entries[index];
            const checked = row.querySelector("input")?.checked;
            if (checked) selected++;
            row.hidden =
              !checked &&
              !(entry.kind + " " + entry.target).toLowerCase().includes(search);
            if (!row.hidden) visible++;
          }
          count.textContent =
            visible +
            " of " +
            records.length +
            " permissions" +
            (canStage ? " · " + selected + " selected" : "");
        }
        panel.onchange = filter.oninput = update;
        update();
        submit.hidden = !canStage || !rows.length;
      } catch (error) {
        if (id === generation)
          panel.replaceChildren(node("p", error.message, "error"));
      }
    }
    days.onchange = load;
    load();
  };
}
