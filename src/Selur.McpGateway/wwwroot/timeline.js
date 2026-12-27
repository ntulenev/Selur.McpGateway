export function createTimeline({
  history,
  show,
  field,
  node,
  dialog,
  fields,
  request,
  send,
  document,
  preview,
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
      const evidence = call.policy;
      row(
        "Access decision",
        evidence
          ? [evidence.reason, evidence.role, "Revision " + evidence.revision]
              .filter(Boolean)
              .join(" · ")
          : "Reason unavailable",
      );
      if (evidence?.grantVersion) {
        const detail = node("details");
        detail.append(
          node("summary", "Permission versions"),
          node("code", "Assignment " + evidence.assignmentVersion),
          node("code", "Grant " + evidence.grantVersion),
        );
        if (
          document.querySelector("#console").dataset.permission ===
          "Administrator"
        ) {
          for (const [label, version] of [
            ["Assignment history", evidence.assignmentVersion],
            ["Grant history", evidence.grantVersion],
          ]) {
            if (!version) continue;
            const link = node("button", label, "link");
            link.type = "button";
            link.onclick = () => history(version);
            detail.append(link);
          }
        }
        panel.append(detail);
      }
      if (evidence?.reservation) row("Before dispatch", evidence.reservation);
      if (call.tool !== "Unknown tool") {
        const compare = node("button", "Test current access", "link open");
        compare.type = "button";
        compare.onclick = async () => {
          compare.disabled = true;
          try {
            const state = await request("state");
            if (!panel.isConnected) return;
            preview(state, call);
          } catch (error) {
            panel.append(node("p", error.message, "error"));
          } finally {
            compare.disabled = false;
          }
        };
        panel.append(compare);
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
      for (const entry of call.findings) {
        row(
          new Date(entry.at).toLocaleString() + " · " + entry.actor,
          entry.result,
          entry.evidence,
        );
      }
      if (
        call.unresolved &&
        document.querySelector("#console").dataset.permission ===
          "Administrator"
      ) {
        if (call.lookupUntil) {
          const status = node(
            "p",
            "Reference valid until " +
              new Date(call.lookupUntil).toLocaleString(),
          );
          status.setAttribute("role", "status");
          const lookup = node("button", "Check destination", "link");
          lookup.type = "button";
          lookup.disabled = call.lookupUntil <= Date.now();
          lookup.onclick = async () => {
            lookup.disabled = true;
            status.textContent = "Checking destination…";
            try {
              const reply = await request(
                "audit/" + encodeURIComponent(correlation) + "/lookup",
                "POST",
                {},
              );
              status.textContent = "Destination · " + reply.outcome;
            } catch (e) {
              status.textContent = e.message;
            } finally {
              lookup.disabled = false;
            }
          };
          panel.append(status, lookup);
        }
        const resolve = node("button", "Record finding", "link");
        resolve.type = "button";
        resolve.onclick = () => {
          show("Record finding", "Save finding", async (data) => {
            await send(
              "audit/" + encodeURIComponent(correlation) + "/findings",
              data,
            );
          });
          fields.append(
            node("code", correlation),
            node(
              "p",
              "Verify the result at the service. This adds a note without repeating the call.",
            ),
          );
          field("Observed result", "result", {
            items: ["Still unknown", "Applied", "Not applied"],
          });
          field("Case reference", "evidence", {
            pattern: "[A-Z]{1,12}-[0-9]{1,12}",
            hint: "OPS-14",
            help: "Use a case ID only. Applied and Not applied close the investigation.",
          });
        };
        panel.append(resolve);
      }
      if (
        call.unresolved &&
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
