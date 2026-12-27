import { qualified } from "./policy.js";

export function createTemplates({
  show,
  field,
  dialog,
  fields,
  view,
  request,
  drafts,
  role,
}) {
  const { node, button, group } = view;
  function choices(label, items) {
    const list = node("div", null, "grant-options");
    const checks = items.map((item) => {
      const row = node("label");
      const check = node("input");
      check.type = "checkbox";
      check.checked = true;
      row.append(check, node("code", item));
      list.append(row);
      return check;
    });
    fields.append(node("strong", label), list);
    return () => items.filter((_, index) => checks[index].checked);
  }
  return function templates(state) {
    const sources = state.services
      .filter((s) => !s.importedFields)
      .map((s) => s.source);
    const grants = state.grants.filter((g) => sources.includes(g.source));
    const roles = [...new Set(grants.map((g) => g.role))].sort();
    show("Role templates", "Close", async () => {});
    if (!dialog.open) dialog.showModal();
    const actions = group();
    fields.append(
      node(
        "p",
        "Export selected MCP grants. Review every restriction before sharing a file.",
      ),
      actions,
    );
    actions.append(
      button("Import role", () => {
        show("Import MCP grants", "Map sources", async () => {
          const file = input.files[0];
          if (!file || file.size > 1024 * 1024)
            throw new Error("Choose a JSON file smaller than 1 MiB.");
          const text = await file.text();
          let data;
          try {
            data = JSON.parse(text);
          } catch {
            throw new Error("Invalid JSON file.");
          }
          if (
            data?.version !== 1 ||
            !Array.isArray(data.grants) ||
            !data.grants.length ||
            data.grants.length > 32 ||
            data.grants.some(
              (g) => typeof g?.tool !== "string" || !g.tool.includes("__"),
            )
          )
            throw new Error("Expected version 1 and 1–32 MCP grants.");
          const tools = data.grants.map((g) => g.tool);
          const mappings = [];
          show("Map source grants", "Compare role", async ({ role }) => {
            const live = await request("state");
            const result = await request("role-templates/import", "POST", {
              template: data,
              role,
              sources: mappings.map(([from, input]) => ({
                from,
                to: input.value,
              })),
              selected: selection(),
            });
            if (result.comparison) drafts(live, result.comparison);
            else {
              show("Role matches", "Done", async () => {});
              fields.append(
                node("strong", "No edits. All selected grants match."),
              );
            }
            const members = node("section");
            members.append(node("strong", "Local members of " + role));
            for (const row of result.members.length
              ? result.members
              : ["No existing assignments."])
              members.append(node("p", row));
            fields.prepend(members);
            dialog.scrollTop = 0;
            return true;
          });
          role(state, data.role);
          for (const from of new Set(tools.map((t) => t.split("__")[0]))) {
            const input = field(
              "Local service for " + from,
              "source" + mappings.length,
              { items: ["Choose a service", ...sources] },
            );
            input.options[0].value = "";
            mappings.push([from, input]);
          }
          const selection = choices("Select grants to stage", tools);
          fields.append(
            node(
              "small",
              "Approval and output settings must already match. Omitted grants stay unchanged.",
            ),
          );
          return true;
        });
        const input = field("Template file", "file", { type: "file" });
        input.accept = ".json,application/json";
      }),
    );
    if (!roles.length) {
      fields.append(node("p", "No MCP grants to export."));
      return;
    }
    actions.append(
      button("Export role", () => {
        show("Export MCP grants", "Select grants", async ({ sourceRole }) => {
          const tools = grants
            .filter((g) => g.role === sourceRole)
            .map(qualified);
          show("Select MCP grants", "Preview file", async () => {
            const template = await request("role-templates/export", "POST", {
              role: sourceRole,
              tools: selection(),
            });
            const json = JSON.stringify(template, null, 2);
            show("Review template", "Download JSON", async () => {
              const link = node("a");
              link.href = URL.createObjectURL(
                new Blob([json], { type: "application/json" }),
              );
              link.download = sourceRole + "-role.json";
              link.click();
              setTimeout(() => URL.revokeObjectURL(link.href), 1000);
            });
            fields.append(
              node(
                "strong",
                "Allowlists may contain private values. Check this file before sharing.",
              ),
              node("pre", json, "template-json"),
            );
            return true;
          });
          const selection = choices(
            sourceRole + " · Select up to 32 grants",
            tools,
          );
          return true;
        });
        field("Source role", "sourceRole", { items: roles });
      }),
    );
  };
}
