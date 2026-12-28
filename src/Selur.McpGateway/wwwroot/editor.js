import { createBaselines } from "./baselines.js";
import { createTemplates } from "./role-templates.js";
import { createProposals } from "./proposals.js";
import { createHistory } from "./policy-history.js";
import { createAccessReport } from "./access-review.js";
import { createSuites } from "./suites.js";
import { createDrafts } from "./drafts.js";
import { createTimeline } from "./timeline.js";
import { createImport } from "./import.js";
import { createAccountEditor } from "./account-editor.js";
import { createServiceEditor } from "./service-editor.js";
import { createPolicyEditor } from "./policy-editor.js";

export function createEditor(document, view, send, copy, request) {
  const { node } = view;
  const dialog = document.querySelector("#changes");
  const fields = document.querySelector("#fields");
  const form = document.querySelector("#editor");
  const error = form.querySelector(".error");
  const cancel = document.querySelector("#cancel");
  const submit = document.querySelector("#submit");
  cancel.onclick = () => dialog.close();
  dialog.oncancel = (event) => {
    if (submit.disabled) event.preventDefault();
  };
  dialog.onclose = () => {
    if (dialog.open) return;
    fields.replaceChildren();
    form.onsubmit = null;
  };

  function show(title, action, execute, danger = false) {
    document.querySelector("#dialog-title").textContent = title;
    submit.hidden = false;
    submit.textContent = action;
    submit.classList.toggle("danger", danger);
    cancel.hidden = false;
    cancel.textContent = "Cancel";
    error.textContent = "";
    fields.replaceChildren();
    form.onsubmit = async (event) => {
      event.preventDefault();
      submit.disabled = cancel.disabled = true;
      error.textContent = "";
      try {
        const keepOpen = await execute(Object.fromEntries(new FormData(form)));
        if (!keepOpen) dialog.close();
      } catch (problem) {
        error.textContent = problem.message;
      } finally {
        submit.disabled = cancel.disabled = false;
      }
    };
  }

  function field(label, name, options = {}) {
    const wrapper = node("label", label);
    const input = node(options.items ? "select" : "input");
    input.name = name;
    input.required = true;
    if (options.items) {
      for (const value of options.items) {
        const option = node("option", value);
        option.value = value;
        input.append(option);
      }
    } else {
      input.type = options.type || "text";
      input.autocomplete = input.type === "password" ? "new-password" : "off";
      input.placeholder = options.hint || "";
      if (options.pattern) input.pattern = options.pattern;
    }
    if (options.value) input.value = options.value;
    wrapper.append(input);
    if (options.help) wrapper.append(node("small", options.help));
    fields.append(wrapper);
    return input;
  }

  const idPattern = "[A-Za-z0-9][A-Za-z0-9._\\-]{0,62}";
  function confirm(title, description, action, run) {
    show(
      title,
      action,
      async () => {
        await run();
      },
      true,
    );
    fields.append(node("p", description));
    dialog.showModal();
  }

  function decision(item) {
    show("Review " + item.tool, "Record decision", async (data) => {
      await send("approvals/" + item.id, {
        approve: data.decision === "Approve",
        reason: data.reason,
      });
    });
    fields.append(
      node("p", item.agent + " · " + item.project + " · " + item.fields),
      node("code", item.id),
      node(
        "p",
        "Verify the reference and intended operation with the requester. Argument values are hidden.",
      ),
    );
    const choice = field("Decision", "decision", {
      items: ["Reject", "Approve"],
    });
    const reason = field("Reason", "reason", {
      items: [
        "Insufficient evidence",
        "Outside scope",
        "Verified",
        "Scheduled change",
      ],
    });
    choice.onchange = () => {
      reason.value = choice.value === "Approve" ? "Verified" : "Outside scope";
    };
    dialog.showModal();
  }
  const shared = {
    view,
    field,
    fields,
    dialog,
    show,
    submit,
    cancel,
    error,
    send,
    request,
    idPattern,
  };
  const accounts = createAccountEditor({ ...shared, copy });
  const services = createServiceEditor(shared);
  const { role, preview, assign, policy } = createPolicyEditor({
    ...shared,
    form,
  });
  const drafts = createDrafts({
    field,
    fields,
    dialog,
    show,
    view,
    assign,
    policy,
    send,
    request,
  });
  const workspace = { ...shared, drafts, document };
  const history = createHistory(workspace);
  return {
    baselines: createBaselines({ ...workspace, history }),
    templates: createTemplates({ ...workspace, role }),
    proposals: createProposals(workspace),
    named: () => document.querySelector("#console").dataset.named === "true",
    history,
    accessReport: createAccessReport({
      show,
      field,
      fields,
      dialog,
      view,
      request,
      submit,
      document,
      drafts,
    }),
    suites: createSuites({ show, field, fields, view, dialog, request }),
    drafts,
    timeline: createTimeline({
      history,
      preview,
      field,
      show,
      node,
      dialog,
      fields,
      send,
      request,
      document,
    }),
    importApi: createImport({
      show,
      field,
      dialog,
      fields,
      node,
      send,
      request,
    }),
    ...accounts,
    ...services,
    review: async (id) => {
      const item = await request("approvals/" + encodeURIComponent(id));
      decision(item);
    },
    decision,
    preview,
    assign,
    policy,
    confirm,
  };
}
