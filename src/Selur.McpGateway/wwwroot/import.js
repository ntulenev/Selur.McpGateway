export function createImport({
  show,
  field,
  dialog,
  fields,
  node,
  send,
  request,
}) {
  return function importApi(revision, service) {
    show("Import OpenAPI", "Inspect operations", async ({ file }) => {
      if (file.size > 256 * 1024)
        throw new Error("Choose a JSON file up to 256 KiB.");
      const document = await file.text();
      const choices = await request("openapi/inspect", "POST", [document]);
      const valid = choices.filter((c) => !c.reason);
      const excluded = choices
        .filter((c) => c.reason)
        .map((c) => (c.name || "Missing ID") + " · " + c.reason);
      if (!valid.length)
        throw new Error(excluded.join(" ") || "No operations found.");
      show("Map an operation", "Preview changes", async (data) => {
        const payload = {
          document,
          source: data.source,
          endpoint: data.endpoint,
          operation: data.operation,
          parameter: data.parameter,
          fields: selected.filter((row) => row.checked).map((row) => row.value),
          key: data.key || null,
          confirmWrite: confirmation.checked,
          revision,
        };
        if (!payload.fields.length)
          throw new Error("Choose at least one result field.");
        const submittedRoute = route.textContent;
        const summary = notice.textContent;
        const preview = await request("openapi/preview", "POST", payload);
        show("Review catalog change", "Import tool", async () => {
          await send("openapi", payload);
        });
        fields.append(
          node("strong", preview.change + " · " + preview.tool),
          node("code", submittedRoute),
          ...(payload.confirmWrite ? [node("p", summary)] : []),
          node("p", "Destination · " + payload.endpoint),
          node("p", "Project parameter · " + payload.parameter),
          node("p", "Result fields · " + payload.fields.join(", ")),
          node(
            "p",
            preview.roles.length
              ? "Revokes grants for " + preview.roles.join(", ")
              : preview.change === "Unchanged"
                ? "Existing grants stay active."
                : "The tool starts closed.",
          ),
        );
        return true;
      });
      const source = field("Source prefix", "source", {
        value: service?.source,
        hint: "tracker",
        pattern: "[a-z][a-z0-9\\-]{0,30}",
      });
      const endpoint = field("Destination origin", "endpoint", {
        value: service?.endpoint,
        hint: "https://tracker.example.com",
        type: "url",
        help: "Use a trusted origin without a path. The file cannot choose the host.",
      });
      source.readOnly = endpoint.readOnly = !!service;
      if (!service)
        field("Service bearer key", "key", {
          type: "password",
          help: "Used only at dispatch. Import makes no network requests to the service.",
        });
      const operation = field("Operation", "operation", {
        items: valid.map((c) => c.name),
      });
      const route = node("code");
      fields.append(route);
      const parameter = field("Bind project to", "parameter", { items: [] });
      const output = node("div", null, "selection");
      fields.append(node("strong", "Release these fields"), output);
      const warning = node("label", null, "check");
      const confirmation = node("input");
      confirmation.type = "checkbox";
      const notice = node("span");
      warning.append(confirmation, notice);
      fields.append(warning);
      let selected = [];
      operation.onchange = () => {
        const choice = valid.find((c) => c.name === operation.value);
        const writes = choice.retentionHours > 0;
        route.textContent = (writes ? "POST " : "GET ") + choice.route;
        warning.hidden = !writes;
        confirmation.required = writes;
        confirmation.checked = false;
        notice.textContent =
          "I verified independent lookup and " +
          choice.retentionHours +
          " hours of duplicate protection. Every write requires approval.";
        parameter.replaceChildren(node("option", choice.parameter));
        output.replaceChildren();
        selected = choice.fields.map((name) => {
          const label = node("label", null, "check");
          const box = node("input");
          box.type = "checkbox";
          box.value = name;
          label.append(box, name);
          output.append(label);
          return box;
        });
      };
      operation.onchange();
      if (excluded.length) {
        const details = node("details");
        details.append(node("summary", excluded.length + " excluded"));
        for (const issue of excluded) details.append(node("p", issue));
        fields.append(details);
      }
      source.focus();
      return true;
    });
    const upload = field("OpenAPI definition", "file", {
      type: "file",
      help: "OpenAPI 3.0 or 3.1 · JSON up to 256 KiB · inline schemas only.",
    });
    upload.accept = ".json,application/json";
    dialog.showModal();
  };
}
