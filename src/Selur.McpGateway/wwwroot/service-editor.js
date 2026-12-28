import { parseValues, qualified } from "./policy.js";

export function createServiceEditor({
  view,
  show,
  field,
  fields,
  dialog,
  send,
  request,
  openLatest,
}) {
  const { node } = view;
  function service(source, imported, revision) {
    show(
      source ? "Rotate key for " + source : "Connect service",
      imported ? "Rotate key" : source ? "Verify and rotate" : "Connect",
      async (data) => {
        await send(
          source ? "refresh?revision=" + revision : "services",
          source ? { source, key: data.key } : data,
        );
      },
    );
    if (!source) {
      field("Source prefix", "source", {
        pattern: "[a-z][a-z0-9\\-]{0,30}",
        hint: "jira",
        help: "Use lowercase letters, digits or hyphens. Start with a letter.",
      });
      field("MCP endpoint", "endpoint", {
        type: "url",
        hint: "https://jira.example.com/mcp",
        help: "Use HTTPS or loopback HTTP. Omit query parameters.",
      });
    }
    field(source ? "New bearer key" : "Service bearer key", "key", {
      type: "password",
      help: imported
        ? "REST keys are used on the next dispatch. Verify the key at the destination first."
        : "Selur verifies the key by requesting the tool list.",
    });
    dialog.showModal();
  }

  function monitor(service, revision) {
    const path = "services/" + service.source + "/monitor";
    return openLatest(
      () => request(path),
      (status) => {
        show(
          "Catalog monitoring · " + service.source,
          "Save schedule",
          async (data) => {
            const query = new URLSearchParams({
              revision,
              expectedMinutes: status.minutes,
            });
            await send(path + "/" + data.minutes + "?" + query, {});
          },
        );
        const minutes = field("Check interval (minutes)", "minutes", {
          type: "number",
          value: String(status.minutes),
          help: "Enter 0 to turn off or 5–1440 minutes. Checks use MCP discovery only.",
        });
        minutes.min = 0;
        minutes.max = 1440;
        const when = (value) =>
          value ? new Date(value).toLocaleString() : "No checks yet";
        fields.append(
          node("strong", "Last attempt"),
          node("p", when(status.attempted)),
        );
        if (status.failed)
          fields.append(
            node(
              "p",
              "Check failed. The previous comparison is retained.",
              "error",
            ),
          );
        fields.append(
          node("strong", "Last successful comparison"),
          node("p", when(status.succeeded)),
        );
        if (status.succeeded)
          fields.append(
            node(
              "small",
              "Revision " +
                status.revision +
                " · " +
                status.changes.length +
                " differences",
            ),
          );
        for (const c of status.changes)
          fields.append(node("p", c.tool + " · " + c.change));
        fields.append(
          node(
            "p",
            "Use Rediscover for a fresh comparison before applying changes.",
          ),
        );
        dialog.showModal();
      },
    );
  }
  function diff(service) {
    const path = "services/" + service.source + "/catalog";
    return openLatest(
      () => request(path, "POST", {}),
      ({ changes, confirmation, examples, revision }) => {
        show(
          "Catalog changes · " + service.source,
          "Rediscover and apply",
          async () => {
            await send(path + "/" + confirmation, {});
          },
        );
        fields.append(node("small", "Revision " + revision));
        for (const example of examples)
          fields.append(node("p", "Policy test · " + example));
        if (!changes.length) fields.append(node("p", "No changes detected."));
        for (const c of changes)
          fields.append(
            node(
              "p",
              c.change +
                " · " +
                c.tool +
                (c.roles.length ? " · Revokes " + c.roles.join(", ") : ""),
            ),
          );
        fields.append(
          node(
            "p",
            changes.some((change) => change.roles.length)
              ? "Applying fetches the latest catalog and revokes only the grants listed above."
              : "Applying fetches the latest catalog. No grants will be revoked.",
          ),
        );
        dialog.showModal();
      },
    );
  }
  function destination(service, revision) {
    const path = "services/" + service.source;
    show(
      "Manage " + service.source,
      "Confirm",
      async (data) => {
        if (data.action === "Remove")
          await send(path + "?revision=" + revision, null, "DELETE");
        else
          await send(
            path + "/suspension/" + !service.disabled + "?revision=" + revision,
            {},
          );
      },
      { danger: true },
    );
    field("Service action", "action", {
      items: [service.disabled ? "Resume" : "Suspend", "Remove"],
      help: "Removal deletes the credential, tools and grants. Suspension preserves them.",
    });
    dialog.showModal();
  }
  function controls(tool, imported, revision) {
    show("Controls for " + qualified(tool), "Save controls", async (data) => {
      if (data.mode === "Selected fields" && !data.projection.trim())
        throw new Error("Select at least one result field.");
      await send("review", {
        condition: { revision, create: false },
        source: tool.source,
        tool: tool.tool,
        review: data.review === "Required",
        projection: imported
          ? null
          : data.mode === "Selected fields"
            ? parseValues(data.projection)
            : [],
      });
    });
    field("Human approval", "review", {
      items: tool.mandatoryReview ? ["Required"] : ["Required", "Off"],
      value: tool.review ? "Required" : "Off",
      help: "When required, one approval permits one matching retry within ten minutes.",
    });
    if (imported) {
      fields.append(
        node("p", "Reimport the definition to change the selected fields."),
        node("code", imported.join(", ")),
      );
      dialog.showModal();
      return;
    }
    const mode = field("Response", "mode", {
      items: ["Selected fields", "Trusted text"],
      value: tool.projection?.length ? "Selected fields" : "Trusted text",
    });
    const fieldsInput = field("Result fields", "projection", {
      value: tool.projection?.join(", "),
      help: "Comma-separated top-level scalar names. Missing fields withhold the response.",
    });
    mode.onchange = () => {
      fieldsInput.required = mode.value === "Selected fields";
      fieldsInput.parentElement.hidden = !fieldsInput.required;
    };
    mode.onchange();
    dialog.showModal();
  }

  return { service, monitor, diff, destination, controls };
}
