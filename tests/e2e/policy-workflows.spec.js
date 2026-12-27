import { test, expect } from "@playwright/test";
import { startCatalog } from "./mcp-fixture.js";
import { directory } from "./guide-data.js";

const click = (page, name) =>
  page.getByRole("button", { name, exact: true }).click();
async function openAccess(page) {
  await page.goto("/");
  await page.getByLabel("Operator token").fill(process.env.SELUR_TEST_TOKEN);
  await page.getByRole("button", { name: /Open console/ }).click();
  await page.getByRole("link", { name: "Access", exact: true }).click();
}

function api(request) {
  return async (path, data) => {
    const headers = { Authorization: "Bearer " + process.env.SELUR_TEST_TOKEN };
    const url = "/api/" + path;
    const reply =
      data === undefined
        ? await request.get(url, { headers })
        : await request.post(url, { headers, data });
    expect(reply.ok(), path).toBeTruthy();
    return reply.status() === 204 ? null : reply.json();
  };
}

async function connect(call, source, extraFields) {
  const { server, key } = await startCatalog(extraFields);
  try {
    await call("services", {
      source,
      key,
      endpoint: "http://127.0.0.1:" + server.address().port + "/mcp",
    });
  } finally {
    server.closeAllConnections();
    server.close();
  }
}

async function importFile(page, text, role, source) {
  await click(page, "Role templates");
  await click(page, "Import role");
  await page
    .locator("input[type=file]")
    .setInputFiles({
      name: "role.json",
      mimeType: "application/json",
      buffer: Buffer.from(text),
    });
  await click(page, "Map sources");
  await page.locator("select[name=source0]").selectOption(source);
  await page.locator("#editor input[name=role]").fill(role);
  await click(page, "Compare role");
}

test("import and baseline comparisons keep their original grant through publication", async ({
  page,
  request,
}) => {
  const call = api(request);
  const source = "workflow";
  await connect(call, source);
  const grant = {
    role: "original",
    source,
    tool: "transition",
    rules: [{ name: "status", values: ["Done"] }],
  };
  await call("grant", grant);
  const file = await call("role-templates/export", {
    role: grant.role,
    tools: ["workflow__transition"],
  });
  await openAccess(page);
  const role = "restricted";
  const dialog = page.getByRole("dialog");
  async function publish() {
    await expect(dialog).toContainText('status = ["Done"]');
    await expect(
      dialog.getByRole("button", { name: "Add change" }),
    ).toHaveCount(0);
    await click(page, "Publish changes");
    await expect(dialog).toContainText("Policy published");
    await click(page, "Done");
    const state = await call("state");
    expect(state.grants.find((g) => g.role === role).rules).toEqual(
      grant.rules,
    );
    return state;
  }
  await importFile(page, JSON.stringify(file), role, source);
  const state = await publish();
  await call("baselines", {
    name: "expected",
    role,
    revision: state.revision,
    replace: 0,
  });
  await call("grant", {
    ...grant,
    role,
    rules: [{ name: "status", values: [] }],
  });
  await click(page, "Role comparison");
  await dialog
    .locator("section")
    .filter({ hasText: "expected · v1" })
    .getByRole("button", { name: "Compare", exact: true })
    .click();
  await page.getByLabel("Correct workflow__transition").check();
  await click(page, "Compare selected corrections");
  await publish();
});

for (const mode of ["empty", "unsupported", "mixed"]) {
  test("staging filters available tools for catalog type " + mode, async ({ page }) => {
    const state = structuredClone(directory);
    state.grants = [];
    state.tools =
      mode === "empty"
        ? []
        : state.tools.map((t, i) => ({
            ...t,
            supported: mode === "mixed" && i === 0,
          }));
    await page.route("**/api/state", (route) =>
      route.fulfill({
        json: state,
        headers: { "X-Selur-Permission": "Administrator" },
      }),
    );
    await page.route("**/api/alerts", (route) =>
      route.fulfill({ json: { pending: 0, expiring: 0, unresolved: 0 } }),
    );
    await openAccess(page);
    if (mode === "unsupported")
      await expect(
        page.getByText(/No supported tools are available/),
      ).toBeVisible();
    await click(page, "Stage changes");
    const options = page.locator("#editor select[name=action] option");
    await expect(options).toContainText(["Assign or update role"]);
    const actions = await options.allTextContents();
    if (mode !== "mixed") {
      expect(actions).not.toContain("Grant or update tool");
      expect(actions).not.toContain("Change approval");
      return;
    }
    await page.getByLabel("Policy action").selectOption("Grant or update tool");
    await click(page, "Continue");
    await expect(
      page.locator("#editor select[name=qualified] option"),
    ).toHaveText(["git__compare"]);
  });
}

test("a locally staged draft keeps both assignments when adding a change", async ({
  page,
  request,
}) => {
  const call = api(request);
  await call("agents", { agent: "draft-worker" });
  await openAccess(page);
  await click(page, "Stage changes");
  for (const project of ["ONE", "TWO"]) {
    await click(page, "Continue");
    await page
      .locator("#editor select[name=agent]")
      .selectOption("draft-worker");
    await page.locator("#editor input[name=role]").fill("staff");
    await page.locator("#editor input[name=project]").fill(project);
    await click(page, "Compare access");
    await expect(page.getByRole("dialog")).toContainText(
      "draft-worker/staff/" + project,
    );
    if (project === "ONE") await click(page, "Add change");
  }
  await expect(page.getByRole("dialog")).toContainText(
    "draft-worker/staff/ONE",
  );
  await click(page, "Publish changes");
  await expect(page.getByRole("dialog")).toContainText("Policy published");
  expect(
    (await call("state")).assignments
      .filter((a) => a.agent === "draft-worker")
      .map((a) => a.project)
      .sort(),
  ).toEqual(["ONE", "TWO"]);
});
