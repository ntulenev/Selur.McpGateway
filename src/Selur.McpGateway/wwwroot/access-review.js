const date = (value) =>
  value ? new Date(value).toLocaleString() : "No expiry";

export function createAccessReport({
  show,
  field,
  fields,
  dialog,
  view,
  request,
  submit,
  document,
}) {
  const { node, table } = view;
  return function accessReport(state) {
    show("Standing access", "Close", async () => {});
    submit.hidden = true;
    document.querySelector("#cancel").textContent = "Close";
    const days = field("Review period (days)", "days", {
      items: ["1", "7", "30", "90", "365"],
      value: "30",
    });
    const panel = node("div", null, "access-report");
    panel.setAttribute("aria-live", "polite");
    fields.append(panel);
    dialog.showModal();
    let generation = 0;
    async function load() {
      const id = ++generation;
      panel.replaceChildren(node("p", "Loading dispatch history…"));
      try {
        const report = await request("access-review?days=" + days.value);
        if (id !== generation || !panel.isConnected) return;
        const rows = report.entries.map((entry) => {
          const target = node("details");
          target.append(
            node("summary", entry.target),
            node("p", "Version " + entry.version),
          );
          const name = node("div");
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
        const period =
          "Revision " +
          report.revision +
          " · " +
          date(report.from) +
          " – " +
          date(report.through);
        panel.replaceChildren(node("p", period));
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
        panel.append(
          node(
            "p",
            "Only the assignment and grant used for a permitted dispatch receive credit. A zero count alone does not justify removal.",
          ),
          table(
            ["Access", "Expires", "Dispatches", "Last dispatch"],
            rows,
            "No standing access",
            "No unexpired assignments or grants.",
          ),
        );
      } catch (error) {
        if (id === generation)
          panel.replaceChildren(node("p", error.message, "error"));
      }
    }
    days.onchange = load;
    load();
  };
}
