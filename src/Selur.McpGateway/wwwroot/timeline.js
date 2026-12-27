export function createTimeline({
  show,
  node,
  dialog,
  fields,
  request,
  send,
  document,
}) {
  return async function timeline(correlation) {
    show("Call timeline", "Done", async () => {});
    const panel = node("div", null, "timeline");
    panel.append(node("p", "Loading call history…"));
    fields.append(panel);
    const cancel = document.querySelector("#cancel");
    cancel.hidden = true;
    if (!dialog.open) dialog.showModal();
    try {
      const call = await request("audit/" + encodeURIComponent(correlation));
      if (!panel.isConnected) return;
      panel.replaceChildren(
        node("strong", call.tool),
        node("p", call.agent + " · " + new Date(call.started).toLocaleString()),
      );
      function row(label, value, detail) {
        const block = node("section");
        block.append(node("small", label), node("p", value));
        if (detail) block.append(node("code", detail));
        panel.append(block);
      }
      if (call.reference) {
        row(
          "Review",
          [call.decision, call.reviewer, call.reason]
            .filter(Boolean)
            .join(" · "),
          call.reference,
        );
        if (call.decided)
          panel.append(node("small", new Date(call.decided).toLocaleString()));
      }
      row("Recorded outcome", call.outcome, call.correlation);
      if (call.dispatch && call.dispatch !== call.correlation)
        row(
          "Dispatch",
          call.dispatchOutcome || "No retained result",
          call.dispatch,
        );
      if (
        [
          "Failed",
          "Cancelled",
          "Outcome unknown",
          "Response withheld",
        ].includes(call.outcome)
      )
        panel.append(
          node(
            "p",
            "Check the destination before retrying. The operation may have run.",
          ),
        );
    } catch (e) {
      panel.replaceChildren(node("p", e.message, "error"));
    }
  };
}
