export function createAccountEditor({
  view,
  show,
  field,
  fields,
  dialog,
  submit,
  cancel,
  error,
  send,
  request,
  copy,
  idPattern,
}) {
  const { node } = view;
  function newAgent() {
    show("Register agent", "Register", async (data) => {
      const result = await send("agents", data);
      return reveal(result.token, "agent");
    });
    field("Agent name", "agent", {
      pattern: idPattern,
      hint: "reporting-agent",
      help: "Use letters, numbers, dots, underscores or hyphens.",
    });
    dialog.showModal();
  }

  function reveal(token, kind) {
    show("Save the " + kind + " token", "Copy token", async () => {
      await copy(token);
      submit.textContent = "Copied";
      return true;
    });
    cancel.textContent = "Done";
    fields.append(
      node("p", "Save this token now. It cannot be shown again."),
      node("output", token),
    );
    return true;
  }
  function limit(usage, service, revision) {
    const title = service ? "Concurrent calls" : "Calls per minute";
    show(
      usage.name + " · " + title.toLowerCase(),
      "Save limit",
      async (data) => {
        const path = service
          ? "services/" + usage.name + "/capacity/"
          : "agents/" + usage.name + "/budget/";
        await send(path + data.limit + "?revision=" + revision, {});
      },
    );
    const input = field(title, "limit", {
      value: String(usage.limit),
      type: "number",
      help: usage.used + " in use. Set 0 for unlimited.",
    });
    input.min = "0";
    input.step = "1";
    dialog.showModal();
  }
  function manage(state, name) {
    const suspended = state.suspended?.includes(name);
    const path = "agents/" + encodeURIComponent(name);
    const condition = "?revision=" + state.revision;
    const actions = [
      suspended ? "Resume" : "Suspend",
      "Rotate token",
      "Remove",
    ];
    show(
      "Manage " + name,
      "Confirm",
      async (data) => {
        if (data.action === "Rotate token")
          return reveal(
            (await send(path + "/rotate" + condition, {})).token,
            "agent",
          );
        if (data.action === "Remove")
          await send(path + condition, null, "DELETE");
        else await send(path + "/suspension/" + !suspended + condition, {});
      },
      true,
    );
    const credentials = view.button("Credentials", async () => {
      credentials.disabled = true;
      try {
        const result = await request(path + "/credentials");
        if (dialog.open && credentials.isConnected)
          activity(path, result, condition);
      } catch (problem) {
        if (dialog.open && credentials.isConnected)
          error.textContent = problem.message;
      } finally {
        credentials.disabled = false;
      }
    });
    fields.append(credentials);
    const choice = field("Account action", "action", { items: actions });
    const message = node("p");
    choice.onchange = () => {
      submit.textContent = choice.value;
      message.textContent = {
        Suspend: "Block this agent immediately and keep its assignments.",
        Resume: "Restore access to the agent’s active assignments.",
        "Rotate token":
          "Invalidate all current tokens. Assignments and suspension stay unchanged.",
        Remove: "Permanently remove this agent and all assignments.",
      }[choice.value];
    };
    choice.onchange();
    const assigned = state.assignments
      .filter((a) => a.agent === name)
      .map((a) => a.role + " / " + a.project);
    fields.append(
      message,
      node("strong", "Affected assignments"),
      node("p", assigned.join(", ") || "None"),
    );
    dialog.showModal();
  }
  function activity(path, pair, condition) {
    const active = !!pair.previous;
    show(
      "Agent credentials",
      active ? "Finish handover" : "Start handover",
      async (data) => {
        if (!active)
          return reveal(
            (
              await send(path + "/handover" + condition, {
                until: new Date(data.until + "Z").toISOString(),
              })
            ).token,
            "replacement",
          );
        await send(
          path +
            "/handover/" +
            pair.current +
            "/" +
            (data.operation === "Finish handover" ? "finish" : "cancel"),
          {},
        );
      },
    );
    const describe = (title, id, at) => {
      fields.append(
        node("strong", title),
        node("code", id),
        node(
          "p",
          at
            ? "Authenticated " + new Date(at).toLocaleString()
            : "No authentication recorded",
        ),
      );
    };
    describe(
      active ? "Replacement" : "Current",
      pair.current,
      pair.currentUsed,
    );
    if (active) {
      describe("Retiring", pair.previous, pair.previousUsed);
      fields.append(node("p", "Retires " + new Date(pair.until).toUTCString()));
      const choice = field("Handover action", "operation", {
        items: ["Finish handover", "Cancel handover"],
      });
      const hint = node("p");
      fields.append(hint);
      choice.onchange = () => {
        submit.textContent = choice.value;
        hint.textContent =
          choice.value === "Finish handover"
            ? "Invalidate the retiring credential immediately."
            : "Invalidate the replacement and keep the original credential.";
      };
      choice.onchange();
    } else {
      const hour = 60 * 60 * 1000;
      const until = field("Retire current token (UTC)", "until", {
        type: "datetime-local",
        value: new Date(Date.now() + hour).toISOString().slice(0, 16),
        help: "Up to 24 hours. Save the new token and reconnect your client before this deadline.",
      });
      until.required = true;
    }
  }

  function operator() {
    show("Add operator", "Issue token", async (data) =>
      reveal((await send("operators", data)).token, "operator"),
    );
    field("Operator name", "name", { pattern: idPattern });
    field("Permission", "permission", {
      items: ["ReadOnly", "Reviewer", "Administrator"],
    });
    dialog.showModal();
  }

  return { newAgent, manage, limit, operator };
}
