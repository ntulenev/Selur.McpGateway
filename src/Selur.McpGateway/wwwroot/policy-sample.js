import { previewBody } from "./policy-json.js";
import { qualified } from "./policy.js";

export function createPolicySample({
  view,
  field,
  fields,
  dialog,
  show,
  request,
  error,
}) {
  const { node } = view;

  function preview(state, call) {
    if (
      call &&
      (!state.agents.includes(call.agent) ||
        !state.tools.map(qualified).includes(call.tool))
    )
      throw new Error("The agent or tool is no longer registered.");
    sample(state, call, "preview", "Test access", "Check policy", (reply) => {
      const decision = reply.allowed
        ? "Granted by " + reply.role + " in " + reply.project + "."
        : "Denied. " + reply.reason + ".";
      return (
        decision +
        " " +
        reply.result +
        " · Revision " +
        reply.revision +
        " · " +
        new Date(reply.asOf).toLocaleString()
      );
    });
    if (!dialog.open) dialog.showModal();
  }

  function compare(state, id) {
    sample(
      state,
      null,
      "drafts/" + id + "/test",
      "Test both policies",
      "Check access",
      (reply) =>
        "Live · " +
        reply.beforeResult +
        " (" +
        reply.beforeReason +
        ") → Draft · " +
        reply.afterResult +
        " (" +
        reply.afterReason +
        ")",
    );
  }

  function sample(state, call, path, title, action, describe) {
    const output = node("p");
    output.setAttribute("role", "status");
    let generation = 0;
    function invalidate() {
      generation++;
      output.textContent = "";
      error.textContent = "";
    }

    show(
      title,
      action,
      async (data) => {
        invalidate();
        const submitted = generation;
        try {
          const reply = await request(path, "POST", previewBody(data));
          if (submitted === generation) output.textContent = describe(reply);
        } catch (problem) {
          if (submitted === generation) throw problem;
        }
        return true;
      },
      { editable: true },
    );
    if (call)
      fields.append(
        node(
          "p",
          "Recorded · " +
            (call.policy
              ? call.policy.reason + " · Revision " + call.policy.revision
              : "Reason unavailable") +
            " · " +
            new Date(call.started).toLocaleString(),
        ),
      );
    field("Agent", "agent", {
      items: state.agents,
      value: call?.agent,
    }).oninput = invalidate;
    field("Tool", "tool", {
      items: state.tools.map(qualified),
      value: call?.tool,
    }).oninput = invalidate;
    field("Arguments (JSON)", "arguments", {
      value: call ? "{}" : '{"project":"CORE"}',
      help: "Checks policy only. No service is contacted.",
    }).oninput = invalidate;
    fields.append(output);
  }

  return { preview, compare };
}
