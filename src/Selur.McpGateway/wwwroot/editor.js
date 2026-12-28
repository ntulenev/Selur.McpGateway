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
import { createPolicySample } from "./policy-sample.js";
import { createPolicyEditor } from "./policy-editor.js";

export function createEditor(
  document,
  view,
  submitChange,
  copy,
  fetchData,
  releaseToken,
  refreshAccounts,
) {
  const { node } = view;
  const dialog = document.querySelector("#changes");
  const fields = document.querySelector("#fields");
  const form = document.querySelector("#editor");
  const error = form.querySelector(".error");
  const cancel = document.querySelector("#cancel");
  const submit = document.querySelector("#submit");
  let generation = 0;
  let protectingToken = false;

  // Discard results from the previous form, including writes completed after navigation.
  const owned =
    (action) =>
    async (...args) => {
      const ticket = generation;
      const value = await action(...args);
      if (ticket !== generation)
        throw new DOMException("Editor closed.", "AbortError");
      return value;
    };
  const request = owned(fetchData);
  const send = owned(submitChange);
  // Protect the submission and its one-time result until the operator dismisses it.
  async function issueToken(path, data) {
    const ticket = generation;
    protectingToken = true;
    try {
      const result = await request(path, "POST", data);
      refreshAccounts();
      return result;
    } catch (problem) {
      if (ticket === generation) endProtection();
      throw problem;
    }
  }

  function endProtection() {
    if (!protectingToken) return;
    protectingToken = false;
    releaseToken();
  }

  function reset() {
    generation++;
    dialog.close();
    fields.replaceChildren();
    form.onsubmit = null;
    error.textContent = "";
    document.querySelector("#dialog-title").textContent = "";
    submit.disabled = cancel.disabled = false;
    endProtection();
  }

  // A pending opener owns the next dialog only until the user moves on.
  async function openLatest(load, display) {
    const ticket = ++generation;
    try {
      const result = await load();
      if (ticket === generation && !dialog.open) display(result);
    } catch (problem) {
      if (ticket === generation && !dialog.open) throw problem;
    }
  }

  // Reset synchronously. A queued close event can belong to a previous
  // dialog and must never invalidate a request the user has just started.
  cancel.onclick = reset;
  dialog.oncancel = (event) => {
    event.preventDefault();
    if (!submit.disabled) reset();
  };

  // A secondary action must not replace a form awaiting a one-time result.
  // Capture FormData first, then lock only controls this operation owns.
  async function runExclusive(action, editable = false) {
    if (submit.disabled) return;
    const ticket = generation;
    const controls = editable
      ? []
      : fields.querySelectorAll(
          "input:enabled, select:enabled, textarea:enabled, button:enabled",
        );
    for (const control of controls) control.disabled = true;
    submit.disabled = cancel.disabled = true;
    error.textContent = "";
    try {
      await action();
    } catch (problem) {
      if (ticket === generation) error.textContent = problem.message;
    } finally {
      if (ticket === generation) {
        for (const control of controls) control.disabled = false;
        submit.disabled = cancel.disabled = false;
      }
    }
  }

  function show(
    title,
    action,
    execute,
    { danger = false, editable = false } = {},
  ) {
    const ticket = ++generation;
    document.querySelector("#dialog-title").textContent = title;
    submit.disabled = cancel.disabled = false;
    submit.hidden = false;
    submit.textContent = action;
    submit.classList.toggle("danger", danger);
    cancel.hidden = false;
    cancel.textContent = "Cancel";
    error.textContent = "";
    fields.replaceChildren();
    form.onsubmit = async (event) => {
      event.preventDefault();
      const data = Object.fromEntries(new FormData(form));
      await runExclusive(async () => {
        const keepOpen = await execute(data);
        if (ticket === generation && !keepOpen) reset();
      }, editable);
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
      { danger: true },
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
    openLatest,
    runExclusive,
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
  const accounts = createAccountEditor({ ...shared, copy, issueToken });
  const services = createServiceEditor(shared);
  const { preview, compare } = createPolicySample(shared);
  const { role, assign, policy } = createPolicyEditor({
    ...shared,
    form,
  });
  const drafts = createDrafts({
    compare,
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
    reset,
    protectsToken: () => protectingToken,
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
    review: (id) =>
      openLatest(
        () => request("approvals/" + encodeURIComponent(id)),
        decision,
      ),
    decision,
    preview,
    assign,
    policy,
    confirm,
  };
}
