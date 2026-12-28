import { randomUUID } from "node:crypto";
import { readFileSync } from "node:fs";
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

async function chooseFile(page, text) {
  await click(page, "Role templates");
  await click(page, "Import role");
  await page.locator("input[type=file]").setInputFiles({
    name: "role.json",
    mimeType: "application/json",
    buffer: Buffer.from(text),
  });
}

async function importFile(page, text, role, source) {
  await chooseFile(page, text);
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
  test(
    "staging filters available tools for catalog type " + mode,
    async ({ page }) => {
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
      await page
        .getByLabel("Policy action")
        .selectOption("Grant or update tool");
      await click(page, "Continue");
      await expect(
        page.locator("#editor select[name=qualified] option"),
      ).toHaveText(["git__compare"]);
    },
  );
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

test("raw role files reject duplicate choices before mapping and retain intentional empty lists", async ({
  page,
  request,
}) => {
  const call = api(request);
  await connect(call, "portable");
  await call("grant", {
    role: "origin",
    source: "portable",
    tool: "transition",
    rules: [{ name: "status", values: ["Done"] }],
  });
  const template = await call("role-templates/export", {
    role: "origin",
    tools: ["portable__transition"],
  });
  const text = JSON.stringify(template);
  const marker = '"values":["Done"]';
  expect(text).toContain(marker);
  const malformed = text.replace(marker, marker + ',"values":[]');
  const before = await call("state");
  await openAccess(page);
  await chooseFile(page, malformed);
  const inspect = page.waitForResponse("**/api/role-templates/inspect");
  await click(page, "Map sources");
  const reply = await inspect;
  expect(reply.status()).toBe(400);
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByRole("alert")).toContainText("duplicate properties");
  await expect(dialog.getByText("Staged changes")).toHaveCount(0);
  expect((await call("state")).revision).toBe(before.revision);
  await click(page, "Cancel");
  await importFile(
    page,
    text.replace(marker, '"values":[]'),
    "other",
    "portable",
  );
  await expect(dialog).toContainText("status = any scalar");
  await click(page, "Cancel");
});

test("preview, draft comparison and saved tests preserve exact numeric limits", async ({
  page,
  request,
}) => {
  const call = api(request);
  await connect(call, "measure", {
    units: { type: "number", maximum: 1 },
    counter: { type: "integer", maximum: 2 ** 53 },
  });
  await call("agents", { agent: "counter" });
  await call("assign", { agent: "counter", role: "meter", project: "CORE" });
  await call("grant", {
    role: "meter",
    source: "measure",
    tool: "transition",
    rules: [
      { name: "status", values: ["Done"] },
      { name: "units", values: [] },
      { name: "counter", values: [] },
    ],
  });
  await openAccess(page);
  const dialog = page.getByRole("dialog");
  const number = "1.0000000000000001";
  const args = '{"project":"CORE","status":"Done","units":' + number + "}";
  async function fillSample(argumentsJson = args) {
    await dialog.locator("select[name=agent]").selectOption("counter");
    await dialog
      .locator("select[name=tool]")
      .selectOption("measure__transition");
    await page.getByLabel("Arguments (JSON)").fill(argumentsJson);
  }
  for (const [argumentsJson, expected] of [
    [args, "Deny"],
    ['{"project":"CORE","status":"Done","counter":9007199254740993}', "Deny"],
    ['{"project":"CORE","status":"Done","counter":9007199254740992}', "Allow"],
  ]) {
    const direct = await request.post("/api/preview", {
      headers: {
        Authorization: "Bearer " + process.env.SELUR_TEST_TOKEN,
        "Content-Type": "application/json",
      },
      data:
        '{"agent":"counter","tool":"measure__transition","arguments":' +
        argumentsJson +
        "}",
    });
    expect(direct.ok()).toBeTruthy();
    const policy = await direct.json();
    expect(policy.result).toBe(expected);
    await click(page, "Test access");
    await fillSample(argumentsJson);
    const decision = page.waitForResponse("**/api/preview");
    await click(page, "Check policy");
    const result = await decision;
    expect(result.request().postData()).toContain(argumentsJson);
    expect((await result.json()).result).toBe(policy.result);
    await expect(dialog).toContainText(
      expected === "Deny" ? "Invalid input" : "Granted by",
    );
    await click(page, "Cancel");
  }
  await click(page, "Stage changes");
  await click(page, "Continue");
  await dialog.locator("select[name=agent]").selectOption("counter");
  await dialog.locator("input[name=role]").fill("meter");
  await dialog.locator("input[name=project]").fill("OTHER");
  await click(page, "Compare access");
  await click(page, "Test sample");
  await fillSample();
  await click(page, "Check access");
  await expect(dialog).toContainText(
    "Live · Deny (Invalid input) → Draft · Deny (Invalid input)",
  );
  await click(page, "Cancel");
  await click(page, "Policy tests");
  await click(page, "New suite");
  const suite =
    '{"name":"decimal","version":0,"required":false,"cases":[{"agent":"counter","tool":"measure__transition","arguments":' +
    args +
    ',"expected":"Deny"}]}';
  await page.getByLabel("Suite JSON").fill(suite);
  const save = page.waitForResponse("**/api/suites");
  await click(page, "Save suite");
  expect(await (await save).text()).toContain(number);
  await expect(dialog).toContainText("decimal · v1");
  await click(page, "Done");
  await click(page, "Policy tests");
  await dialog
    .locator(".section")
    .filter({ hasText: "decimal · v1" })
    .getByRole("button", { name: "Edit tests" })
    .click();
  await expect(page.getByLabel("Suite JSON")).toHaveValue(
    /1\.0000000000000001/,
  );
});

test("history shows output changes and offers reversal only for changed approval", async ({
  page,
  request,
}) => {
  const call = api(request);
  await connect(call, "controls");
  const settings = {
    source: "controls",
    tool: "transition",
    review: false,
    projection: ["result"],
  };
  await call("review", settings);
  const revision = (await call("state")).revision;
  const data = await call("policy-history?revision=" + revision);
  const change = data[0].changes[0];
  expect(change.supportsReversal).toBe(false);
  expect(change.after.projection).toEqual(["result"]);
  const blocked = await request.post(
    "/api/policy-history/" + revision + "/reverse",
    {
      headers: { Authorization: "Bearer " + process.env.SELUR_TEST_TOKEN },
      data: [change.after.edit.key],
    },
  );
  expect(blocked.status()).toBe(409);
  expect((await call("state")).revision).toBe(revision);
  await call("review", { ...settings, review: true, projection: ["other"] });
  await openAccess(page);
  await page.getByRole("link", { name: "Operators", exact: true }).click();
  await click(page, "Policy history");
  const entries = page
    .getByRole("dialog")
    .locator("details")
    .filter({ hasText: "review/controls__transition" });
  await expect(entries).toHaveCount(2);
  const entry = entries.nth(1);
  await entry.locator("summary").click();
  await expect(entry).toContainText("Output · result");
  await expect(entry).toContainText("Approval was unchanged");
  await expect(entry.getByRole("checkbox")).toHaveCount(0);
  await expect(
    entry.getByRole("button", { name: "Compare reversal" }),
  ).toHaveCount(0);
  const mixed = entries.first();
  await mixed.locator("summary").click();
  await expect(mixed).toContainText("Reversal changes approval only");
  await expect(mixed.getByRole("checkbox")).toBeVisible();
});

test("an open grant editor cannot restore revoked access", async ({
  page,
  request,
}) => {
  const call = api(request);
  await connect(call, "stale");
  const grant = {
    role: "stale",
    source: "stale",
    tool: "transition",
    rules: [{ name: "status", values: ["Done"] }],
  };
  await call("grant", grant);
  await openAccess(page);
  await page
    .getByRole("row")
    .filter({ hasText: "stale__transition" })
    .first()
    .getByRole("button", { name: "Edit" })
    .click();
  await call("deny", grant);
  const expiry = page.locator("input[name=expires]");
  await expiry.fill("2099-12-17T17:01:02");
  const result = page.waitForResponse("**/api/grant");
  await click(page, "Save grant");
  expect((await result).status()).toBe(409);
  await expect(page.getByRole("dialog").getByRole("alert")).toContainText(
    "no longer present",
  );
  await expect(expiry).toHaveValue("2099-12-17T17:01:02");
  expect((await call("state")).grants.some((g) => g.source === "stale")).toBe(
    false,
  );
});

test("duplicate suite fields stay visible for correction and leave the saved version intact", async ({
  page,
  request,
}) => {
  const call = api(request);
  const original = await call("suites", {
    name: "duplicate",
    version: 0,
    required: false,
    cases: [
      {
        agent: "reports",
        tool: "jira__read",
        arguments: { project: "CORE" },
        expected: "Allow",
      },
    ],
  });
  await openAccess(page);
  await click(page, "Policy tests");
  await page
    .locator("#editor .section")
    .filter({ hasText: "duplicate · v1" })
    .getByRole("button", { name: "Edit tests" })
    .click();
  const invalid = JSON.stringify(original).replace(
    '"project":',
    '"project":"OTHER","project":',
  );
  const input = page.getByLabel("Suite JSON");
  await input.fill(invalid);
  const save = page.waitForResponse("**/api/suites");
  await click(page, "Save suite");
  expect((await save).status()).toBe(400);
  await expect(page.locator("#editor")).toContainText("duplicate properties");
  await expect(input).toHaveValue(invalid);
  expect((await call("suites")).find((s) => s.name === original.name)).toEqual(
    original,
  );
});

test("REST approval history shows imported fields and labels missing legacy data", async ({
  page,
  request,
}) => {
  const call = api(request);
  const source = "historyrest";
  await call("openapi", {
    source,
    operation: "summary",
    document: readFileSync("docs/examples/tracker.json", "utf8"),
    parameter: "project",
    endpoint: "http://127.0.0.1:58331",
    fields: ["project", "openCount"],
    key: randomUUID(),
    revision: (await call("state")).revision,
  });
  await call("review", { source, tool: "summary", review: true });
  const revision = (await call("state")).revision;
  const entries = await call("policy-history?revision=" + revision);
  const change = entries[0].changes[0];
  expect(change.before.projection).toEqual(["openCount", "project"]);
  expect(change.after.projection).toEqual(change.before.projection);
  delete change.before.trustedText;
  change.before.projection = [];
  await page.route("**/api/policy-history?*", (route) =>
    route.fulfill({ json: entries }),
  );
  await openAccess(page);
  await page.getByRole("link", { name: "Operators", exact: true }).click();
  await click(page, "Policy history");
  const history = page.getByRole("dialog");
  await expect(history).toContainText("Output · openCount, project");
  await expect(history).toContainText("Output · Not recorded");
  await expect(history).not.toContainText("Trusted text");
});

for (const status of [200, 500]) {
  test(
    "a delayed policy suite response preserves the next editor · " + status,
    async ({ page, request }) => {
      const agent = "delayed" + status;
      await api(request)("agents", { agent });
      let release;
      const pending = new Promise((resolve) => (release = resolve));
      await page.route("**/api/suites", async (route) => {
        await pending;
        await route.fulfill({ status, json: [] });
      });
      await openAccess(page);
      const started = page.waitForRequest("**/api/suites");
      await click(page, "Policy tests");
      await started;
      await click(page, "Cancel");
      await click(page, "Assign role");
      await page.locator("#editor select[name=agent]").selectOption(agent);
      await page.locator("#editor input[name=project]").fill("OPS");
      const role = page.locator("#editor input[name=role]");
      await role.fill("unsaved");
      const response = page.waitForResponse("**/api/suites");
      release();
      await (await response).finished();
      await page.evaluate(
        () =>
          new Promise((done) =>
            requestAnimationFrame(() => requestAnimationFrame(done)),
          ),
      );
      await expect(role).toBeFocused();
      await expect(role).toHaveValue("unsaved");
      const saved = page.waitForResponse("**/api/assign");
      await click(page, "Assign");
      expect((await saved).status()).toBe(204);
    },
  );
}

test("open agent details and filters follow grant and assignment deadlines on server time", async ({
  page,
}) => {
  await page.clock.install({ time: new Date("2040-01-01T00:00:00Z") });
  await page.clock.pauseAt(new Date("2040-01-01T01:00:00Z"));
  const state = {
    ...directory,
    asOf: "2030-01-01T00:00:00Z",
    agents: ["observer"],
    assignments: [
      { agent: "observer", role: "first", project: "CORE" },
      {
        agent: "observer",
        role: "second",
        project: "CORE",
        expires: "2030-01-01T00:00:20Z",
      },
    ],
    grants: [
      {
        role: "first",
        source: "jira",
        tool: "read",
        rules: [],
        expires: "2030-01-01T00:00:10Z",
      },
      { role: "second", source: "jira", tool: "read", rules: [] },
    ],
  };
  await page.route("**/api/state", (route) =>
    route.fulfill({
      json: state,
      headers: { "X-Selur-Permission": "Administrator" },
    }),
  );
  await page.goto("/");
  await page.getByLabel("Operator token").fill(process.env.SELUR_TEST_TOKEN);
  await page.getByRole("button", { name: /Open console/ }).click();
  const filter = page.getByLabel("Tool access", { exact: true });
  await filter.selectOption("enabled");
  const inspect = page.getByRole("button", {
    name: "Inspect observer · 1 tool",
  });
  await inspect.click();
  const panel = page.locator("#inspector");
  const grants = panel.locator(".permission");
  await expect(grants).toHaveCount(2);
  await page.clock.runFor(10000);
  await expect(grants).toHaveCount(1);
  await expect(page.locator("#work")).toContainText("1 tool");
  await page.clock.runFor(10000);
  await expect(grants).toHaveCount(0);
  await expect(panel).toContainText("Expired");
  await page.keyboard.press("Escape");
  await expect(page.locator("#work")).toContainText("No matches");
  await filter.selectOption("empty");
  await expect(
    page.getByRole("button", { name: "Inspect observer · No tools" }),
  ).toBeVisible();
});

test("an assignment expiring while alerts load is absent from the first tool count", async ({
  page,
}) => {
  await page.clock.install({ time: new Date("2040-01-01T00:00:00Z") });
  await page.clock.pauseAt(new Date("2040-01-01T01:00:00Z"));
  const state = {
    ...directory,
    asOf: "2030-01-01T00:00:00Z",
    agents: ["observer"],
    assignments: [
      {
        agent: "observer",
        role: "reports",
        project: "CORE",
        expires: "2030-01-01T00:00:04Z",
      },
    ],
    grants: [{ role: "reports", source: "jira", tool: "read", rules: [] }],
  };
  let release;
  const delayed = new Promise((resolve) => (release = resolve));
  await page.route("**/api/alerts", async (route) => {
    await delayed;
    await route.fulfill({ json: { pending: 0, expiring: 0, unresolved: 0 } });
  });
  await page.route("**/api/state", (route) =>
    route.fulfill({
      json: state,
      headers: { "X-Selur-Permission": "Administrator" },
    }),
  );
  await page.goto("/");
  await page.getByLabel("Operator token").fill(process.env.SELUR_TEST_TOKEN);
  const loaded = page.waitForResponse("**/api/state");
  await page.getByRole("button", { name: /Open console/ }).click();
  await (await loaded).finished();
  await page.clock.runFor(50);
  await page.clock.fastForward(5000);
  release();
  const inspect = page.getByRole("button", {
    name: "Inspect observer · No tools",
  });
  await expect(inspect).toBeVisible();
  await page.getByLabel("Tool access", { exact: true }).selectOption("empty");
  await inspect.click();
  await expect(page.locator("#inspector")).toContainText("Expired");
  await expect(page.locator("#inspector .permission")).toHaveCount(0);
});

test("New suite cannot replace an existing required suite", async ({
  page,
}) => {
  const original = {
    name: "protected",
    version: 1,
    required: true,
    cases: [
      {
        agent: "reports",
        tool: "jira__read",
        arguments: { project: "CORE" },
        expected: "Allow",
      },
    ],
  };
  const requests = [];
  await page.route("**/api/suites", (route) => {
    requests.push(route.request().method());
    return route.fulfill({ json: [original] });
  });
  await openAccess(page);
  await click(page, "Policy tests");
  await click(page, "New suite");
  const input = page.getByLabel("Suite JSON");
  const replacement = JSON.stringify({ ...original, required: false });
  await input.fill(replacement);
  await click(page, "Save suite");
  await expect(page.getByRole("dialog")).toContainText("Use Edit tests");
  await expect(input).toHaveValue(replacement);
  expect(requests).toEqual(["GET"]);
});

test("schema-aware grants require an explicit choice for numeric fields", async ({
  page,
  request,
}) => {
  const call = api(request);
  const source = "numbers";
  await connect(call, source, {
    count: { type: "integer" },
    status: { type: "string", enum: ["Done", "Open"] },
  });
  await openAccess(page);
  await click(page, "+ Grant tool");
  const dialog = page.getByRole("dialog");
  await dialog
    .locator("select[name=qualified]")
    .selectOption("numbers__transition");
  await dialog.locator("input[name=role]").fill("numeric");
  await dialog.getByLabel("count", { exact: true }).check();
  await expect(dialog.getByLabel("Allowed values for count")).toHaveCount(0);
  const any = dialog.getByLabel("Allow any scalar for count");
  await expect(any).not.toBeChecked();
  await expect(dialog).toContainText("integer");
  await expect(dialog).toContainText('["Done","Open"]');
  const status = dialog.getByLabel("Allowed values for status");
  await status.fill('["Other"]');
  await click(page, "Save grant");
  await expect(any).toBeFocused();
  await any.check();
  await click(page, "Save grant");
  await expect(dialog).toContainText("Check the allowed values for status");
  await status.fill('["Done"]');
  await click(page, "Save grant");
  await expect(dialog).toBeHidden();
  const saved = (await call("state")).grants.find((g) => g.source === source);
  expect(saved.rules.find((r) => r.name === "count").values).toEqual([]);
});
