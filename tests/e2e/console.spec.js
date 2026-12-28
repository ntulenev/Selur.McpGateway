import { expect } from "@playwright/test";
import { test } from "./operator-fixture.js";
import { downloadJson } from "./download.js";
import { readFileSync } from "node:fs";

const version =
  "v" +
  readFileSync("src/Directory.Build.props", "utf8").match(
    /<Version>(.*?)<\/Version>/,
  )[1];

test.describe.configure({ timeout: 75000 });

test("operator registers a client, connects a service, grants access and revokes it", async ({
  operator,
}) => {
  const { page, request, key, calls, click, fill, nav, endpoint, call } =
    operator;

  expect(await (await request.get("/version")).text()).toBe(version);
  await page.goto("/");
  await expect(page.locator("#login .version")).toHaveText(version);
  await fill("Operator token", "incorrect");
  await page.getByRole("button", { name: /Open console/ }).click();
  await expect(page.getByRole("alert")).toContainText("not accepted");
  await fill("Operator token", process.env.SELUR_TEST_TOKEN);
  await page.getByRole("button", { name: /Open console/ }).click();
  await expect(page.locator("aside .version")).toHaveText(version);
  await click("+ Register agent");
  await fill("Agent name", "dev");
  await click("Register");
  const output = page.locator("output");
  await expect(output).toHaveText(/^[0-9A-F]{64}$/);
  const token = await output.innerText();
  await click("Done");
  await expect(output).toHaveCount(0);
  await click("Assign role");
  await fill("Role", "development");
  await fill("Project", "CORE");
  await click("Assign");
  await expect(page.locator("tbody")).toContainText("development / CORE");
  await nav("Services");
  await click("+ Connect service");
  await fill("Source prefix", "jira");
  await fill("MCP endpoint", endpoint);
  await fill("Service bearer key", key);
  await click("Connect");
  await expect(page.getByText("Closed", { exact: true })).toBeVisible();
  await click("Grant access");
  await fill("Role", "development");
  await page.getByLabel("Allowed values for status").fill('["Done"]');
  await click("Save grant");
  await expect(
    page.getByRole("cell", { name: "development", exact: true }),
  ).toBeVisible();
  await page.getByLabel("Sources").selectOption("jira");
  await page.getByRole("searchbox").fill("missing");
  await expect(page.getByText("No matches")).toBeVisible();
  await click("Reset");
  await nav("Agents");
  await click("Inspect dev · 1 tool");
  const preview = page.getByRole("dialog");
  await expect(preview).toContainText("jira__transition");
  await expect(preview).toContainText('status = ["Done"]');
  await expect(preview).toContainText("CORE");
  await page.keyboard.press("Escape");
  await expect(preview).toBeHidden();
  await page.keyboard.press("/");
  await expect(page.getByRole("searchbox")).toBeFocused();
  await nav("Access");
  await expect(page.getByText('status = ["Done"]')).toBeVisible();
  expect(await call(token)).toContain("Done");
  await page.screenshot({ path: "artifacts/access.png" });
  await click("Revoke");
  await page.locator("#submit").click();
  await expect(page.getByText("No role assignments")).toBeVisible();
  await nav("Agents");
  await expect(
    page.getByRole("button", { name: "Inspect dev · No tools" }),
  ).toBeVisible();
  expect(await call(token)).toContain("Access denied.");
  expect(calls).toHaveLength(1);
});

test("audit filters persist across refresh and reset to both outcomes", async ({
  operator,
}) => {
  const { page, key, click, nav, signIn, catalog, register, assign, call } =
    operator;

  await catalog();
  const token = await register();
  await assign();
  expect(await call(token)).toContain("Done");
  await assign("revoke");
  expect(await call(token)).toContain("Access denied.");
  await signIn();
  await nav("Audit log");
  await expect(page.locator("tbody tr")).toHaveCount(2);
  await expect(page.locator("tbody tr").first()).toContainText("Denied");
  await expect(page.locator("tbody tr").last()).toContainText("Succeeded");
  await page.getByLabel("Outcomes").selectOption("Denied");
  await expect(page.locator("tbody tr")).toHaveCount(1);
  await expect(page.locator("tbody tr")).toContainText("Denied");
  await click("Refresh");
  await expect(page.getByText("Refreshed.", { exact: true })).toBeVisible();
  await expect(page.getByLabel("Outcomes")).toHaveValue("Denied");
  await click("Reset");
  await expect(page.locator("tbody tr")).toHaveCount(2);
  await expect(page.locator("body")).not.toContainText(key);
  await click("Full history");
  await expect(page.getByRole("button", { name: "Export page" })).toBeVisible();
});

test("agent credentials, suspension and budgets can be managed independently", async ({
  operator,
}) => {
  const { page, click, signIn, register } = operator;

  await register();
  await signIn();
  await click("Manage");
  await click("Credentials");
  await click("Start handover");
  await expect(page.locator("output")).toBeVisible();
  await click("Done");
  await click("Manage");
  await click("Credentials");
  await expect(page.getByRole("dialog")).toContainText("Retiring");
  await page.getByLabel("Handover action").selectOption("Cancel handover");
  await click("Cancel handover");
  await expect(page.getByRole("dialog")).toBeHidden();
  await click("Manage");
  await click("Suspend");
  await expect(page.getByText("Suspended", { exact: true })).toBeVisible();
  await click("Manage");
  await click("Resume");
  await click("Budget");
  await page.getByRole("spinbutton").fill("20");
  await click("Save limit");
  await expect(page.getByRole("button", { name: /Budget .*20/ })).toBeVisible();
});

test("catalog monitoring and rediscovery preserve the service controls", async ({
  operator,
}) => {
  const { page, click, nav, signIn, catalog } = operator;

  await catalog();
  await signIn();
  await nav("Services");
  await click("Monitor");
  await page.getByLabel("Check interval (minutes)").fill("60");
  await click("Save schedule");
  await expect(page.getByRole("dialog")).toBeHidden();
  await click("Monitor");
  await expect(page.getByLabel("Check interval (minutes)")).toHaveValue("60");
  await page.getByLabel("Check interval (minutes)").fill("0");
  await click("Save schedule");
  await expect(page.getByRole("dialog")).toBeHidden();
  await click("Rediscover");
  await expect(page.getByText("No changes detected.")).toBeVisible();
  await click("Cancel");
  await click("Controls");
  await page.getByLabel("Human approval").selectOption("Required");
  await click("Save controls");
  await expect(page.getByText("Approval on")).toBeVisible();
});

test("policy review, one-time approval and audit history agree on the dispatched call", async ({
  operator,
}) => {
  const { page, click, nav, fill, calls, signIn, catalog, register, call } =
    operator;

  await catalog();
  const token = await register();
  await signIn();
  await nav("Services");
  await click("Controls");
  await page.getByLabel("Human approval").selectOption("Required");
  await click("Save controls");
  await expect(page.getByText("Approval on")).toBeVisible();
  await nav("Access");
  await click("Assign role");
  await fill("Role", "development");
  await fill("Project", "CORE");
  await click("Assign");
  await click("Test access");
  await page
    .getByLabel("Arguments (JSON)")
    .fill('{"project":"CORE","status":"Done"}');
  await click("Check policy");
  await expect(page.getByText("Granted by development in CORE.")).toBeVisible();
  await click("Cancel");
  await click("Review access");
  await page.getByLabel("Review period (days)").selectOption("7");
  await expect(page.getByRole("dialog")).toContainText("Incomplete history");
  await page.getByLabel("Select development/jira__transition").check();
  await page.getByLabel("Filter permissions").fill("unrelated");
  await expect(page.getByRole("dialog")).toContainText(
    "1 of 2 permissions · 1 selected",
  );
  await click("Compare selected");
  await expect(page.getByRole("dialog")).toContainText(
    "Access review evidence",
  );
  await expect(page.getByRole("dialog")).toContainText("Loses");
  await click("Cancel");
  expect(await call(token)).toContain("Approval required");
  await nav("Approvals");
  await click("Review");
  await page.getByLabel("Decision").selectOption("Approve");
  await click("Record decision");
  await expect(page.getByText(/Approved · @bootstrap/)).toBeVisible();
  expect(await call(token)).toContain("Done");
  expect(calls).toHaveLength(1);
  await nav("Audit log");
  await page
    .locator("tbody tr")
    .first()
    .getByRole("button", { name: "jira__transition" })
    .click();
  await expect(page.getByRole("dialog")).toContainText(
    "Consumed · @bootstrap · Verified",
  );
  await expect(page.getByRole("dialog")).toContainText("Complete grant");
  await click("Test current access");
  await expect(page.getByLabel("Arguments (JSON)")).toHaveValue("{}");
  await page
    .getByLabel("Arguments (JSON)")
    .fill('{"project":"OTHER","status":"Done"}');
  await click("Check policy");
  await expect(page.getByRole("dialog")).toContainText("Project mismatch");
  expect(calls).toHaveLength(1);
  await click("Cancel");
  await nav("Metrics");
  await expect(page.locator("tbody")).toContainText("jira");
});

test("an assignment can be located in history and compared as a reverse draft", async ({
  operator,
}) => {
  const { page, click, nav, signIn, register, assign } = operator;

  await register();
  await assign();
  await signIn();
  await nav("Operators");
  await click("Policy history");
  await page.getByLabel("Agent", { exact: true }).fill("dev");
  await click("Search");
  const history = page.getByRole("dialog");
  const entry = history.locator("details").first();
  if (!(await entry.evaluate((item) => item.open)))
    await entry.locator("summary").click();
  await history.getByRole("checkbox").first().check();
  await click("Compare reversal");
  await expect(history).toContainText("Review reverse draft");
  await click("Cancel");
});

test("role templates round trip and pinned grants fit mobile dialogs", async ({
  operator,
}) => {
  test.setTimeout(225000);
  const { page, click, nav, signIn, catalog } = operator;

  await catalog();
  await signIn();
  await nav("Access");
  await click("Role templates");
  await click("Export role");
  await page.locator("select[name=sourceRole]").selectOption("development");
  await click("Select grants");
  await click("Preview file");
  await expect(page.locator("pre")).toContainText("schemaSha256");
  const name = "development-role.json";
  const preview = JSON.parse(await page.locator("pre").textContent());
  const buffer = await downloadJson(page, "Download JSON", name);
  expect(JSON.parse(buffer.toString("utf8"))).toEqual(preview);
  await click("Role templates");
  await click("Import role");
  await page
    .locator("input[type=file]")
    .setInputFiles({ name, mimeType: "application/json", buffer });
  await click("Map sources");
  await page.locator("select[name=source0]").selectOption("jira");
  await click("Compare role");
  await expect(page.getByRole("dialog")).toContainText("No edits");
  await click("Done");
  await click("Role comparison");
  await click("Pin role");
  await page.locator("#editor input[name=name]").fill("approved");
  await page.locator("#editor select[name=role]").selectOption("development");
  await click("Pin baseline");
  await expect(page.getByRole("dialog")).toContainText("All grants match.");
  await click("Close");
  await page.setViewportSize({ width: 390, height: 844 });
  await click("Role comparison");
  await click("Compare");
  await expect(page.getByRole("dialog")).toContainText("Pinned grants");
  await page.getByText("Pinned grants", { exact: false }).first().click();
  await expect(page.getByRole("dialog")).toContainText("jira__transition");
  expect(
    await page
      .getByRole("dialog")
      .evaluate((node) => node.scrollWidth <= node.clientWidth),
  ).toBe(true);
  await click("Close");
});

test("read-only operators can inspect access and view audit results on mobile", async ({
  operator,
}) => {
  const { page, click, fill, nav, signIn, catalog, register, assign, call } =
    operator;

  await catalog();
  const token = await register();
  await assign();
  expect(await call(token)).toContain("Done");
  await signIn();
  await nav("Operators");
  await click("+ Add operator");
  await fill("Operator name", "auditor");
  await click("Issue token");
  const viewer = await page.locator("output").innerText();
  await click("Done");
  await click("Sign out");
  await fill("Operator token", viewer);
  await page.getByRole("button", { name: /Open console/ }).click();
  await expect(
    page.getByText("auditor", { exact: true }).first(),
  ).toBeVisible();
  await expect(
    page.getByRole("button", { name: "+ Add operator" }),
  ).toHaveCount(0);
  await nav("Access");
  await click("Review access");
  await expect(page.getByRole("dialog")).toContainText(
    "development/jira__transition",
  );
  await expect(page.getByRole("dialog").getByRole("checkbox")).toHaveCount(0);
  await expect(
    page.getByRole("button", { name: "Compare selected" }),
  ).toHaveCount(0);
  await click("Close");
  await nav("Audit log");
  await page.setViewportSize({ width: 390, height: 844 });
  await expect(page.locator("aside .version")).toBeVisible();
  await expect(page.locator("tbody .status").first()).toBeInViewport();
  await page.screenshot({
    path: "artifacts/mobile.png",
    animations: "disabled",
  });
  await click("Sign out");
  await expect(
    page.getByLabel("Operator token", { exact: true }),
  ).toBeVisible();
});

test("literal values stay distinct from alternatives in proposals and published history", async ({
  operator,
}) => {
  const { page, request, click, nav, catalog } = operator;

  await catalog();
  await page.goto("/");
  const account = await request.post("/api/operators", {
    data: { name: "exact-review", permission: "Administrator" },
    headers: { Authorization: "Bearer " + process.env.SELUR_TEST_TOKEN },
  });
  expect(account.ok()).toBeTruthy();
  const { token } = await account.json();
  const headers = { Authorization: "Bearer " + token };
  const state = await (await request.get("/api/state", { headers })).json();
  const change = (role, values) => ({
    kind: "grant",
    enabled: true,
    grant: {
      role,
      source: "jira",
      tool: "transition",
      rules: [{ name: "status", values }],
    },
  });
  const result = await request.post("/api/drafts", {
    headers,
    data: {
      revision: state.revision,
      edits: [
        change("literal", ["Open or Done"]),
        change("alternatives", ["Open", "Done"]),
      ],
    },
  });
  expect(result.ok()).toBeTruthy();
  const draft = await result.json();
  const saved = await request.post("/api/proposals/save/" + draft.id, {
    headers,
    data: { title: "Exact values" },
  });
  expect(saved.ok()).toBeTruthy();

  await page.getByLabel("Operator token", { exact: true }).fill(token);
  await page.getByRole("button", { name: /Open console/ }).click();
  await nav("Access");
  const dialog = page.getByRole("dialog");
  const checkChoices = async () => {
    for (const summary of [
      'status = ["Open or Done"]',
      'status = ["Open","Done"]',
    ]) {
      await expect(
        dialog.locator("p").filter({ hasText: summary }).first(),
      ).toBeVisible();
    }
  };
  await click("Proposals");
  await page.getByText("Exact values · v1").click();
  await checkChoices();
  await click("Open comparison");
  await click("Run checks");
  await checkChoices();
  await click("Publish changes");
  await expect(dialog).toContainText("Policy published");
  await click("Done");
  await nav("Operators");
  await click("Policy history");
  await dialog.locator("summary").first().click();
  await checkChoices();
  await click("Close");
  await click("Sign out");
});

for (const rotate of [true, false]) {
  const operation = rotate ? "rotation" : "credential inspection";
  test(
    "agent " + operation + " owns its pending dialog",
    async ({ operator }) => {
      const { page, click, signIn, register } = operator;
      await register();
      await signIn();
      await click("Manage");
      const action = page.getByLabel("Account action");
      await action.selectOption("Rotate token");
      const path = rotate
        ? "**/api/agents/dev/rotate?*"
        : "**/api/agents/dev/credentials";
      let release;
      const held = new Promise((resolve) => (release = resolve));
      await page.route(path, async (route) => {
        const response = await route.fetch();
        await held;
        await route.fulfill({ response });
      });
      const requested = page.waitForRequest(path);
      await click(rotate ? "Rotate token" : "Credentials");
      await requested;
      try {
        await expect(action).toBeDisabled();
        await expect(
          page.getByRole("button", { name: "Credentials" }),
        ).toBeDisabled();
        await expect(page.locator("#submit")).toBeDisabled();
        await page.keyboard.press("Escape");
        await expect(page.getByRole("dialog")).toBeVisible();
      } finally {
        release();
      }
      if (rotate) {
        await expect(page.locator("output")).toHaveText(/^[0-9A-F]{64}$/);
        await click("Done");
      } else {
        await expect(page.getByRole("dialog")).toContainText(
          "Agent credentials",
        );
        await click("Cancel");
      }
      await click("Manage");
      await expect(action).toBeEnabled();
    },
  );
}

test("a one-time token is available while the directory stalls and after it fails", async ({
  operator,
}) => {
  const { page, click, signIn, register } = operator;
  await register();
  await signIn();
  await click("Manage");
  await page.getByLabel("Account action").selectOption("Rotate token");
  let release, started;
  const hold = new Promise((resolve) => (release = resolve));
  const refreshing = new Promise((resolve) => (started = resolve));
  await page.route(
    "**/api/state",
    async (route) => {
      started();
      await hold;
      await route.fulfill({
        status: 503,
        json: { detail: "Directory unavailable." },
      });
    },
    { times: 1 },
  );
  const output = page.locator("output");
  let saved;
  try {
    await click("Rotate token");
    await refreshing;
    await expect(output).toHaveText(/^[0-9A-F]{64}$/);
    saved = await output.innerText();
    await expect(
      page.getByRole("button", { name: "Copy token" }),
    ).toBeEnabled();
    await expect(page.getByRole("button", { name: "Done" })).toBeEnabled();
  } finally {
    release();
  }
  await expect(page.locator("#notice")).toContainText("Directory unavailable.");
  await expect(output).toHaveText(saved);
  await click("Done");
  await expect(output).toHaveCount(0);
  await expect(page.locator("#work")).toContainText("Use Refresh");
  await page.locator("#reload").click();
  await click("Manage");
});

test("Back and Forward preserve a pending rotation and its one-time result", async ({
  operator,
}) => {
  const { page, click, signIn, register, nav } = operator;
  await register();
  await signIn();
  await nav("Access");
  await nav("Agents");
  await click("Manage");
  await page.getByLabel("Account action").selectOption("Rotate token");
  let release, committed;
  const hold = new Promise((resolve) => (release = resolve));
  const rotated = new Promise((resolve) => (committed = resolve));
  await page.route("**/api/agents/dev/rotate?*", async (route) => {
    const response = await route.fetch();
    committed(response.status());
    await hold;
    await route.fulfill({ response });
  });
  const dialog = page.getByRole("dialog");
  await click("Rotate token");
  try {
    expect(await rotated).toBe(200);
    await page.goBack();
    await expect(page).toHaveURL(/#access$/);
    await expect(dialog).toBeVisible();
    await expect(page.locator("#submit")).toBeDisabled();
  } finally {
    release();
  }
  const output = page.locator("output");
  await expect(output).toHaveText(/^[0-9A-F]{64}$/);
  const token = await output.innerText();
  await page.goForward();
  await expect(page).toHaveURL(/#agents$/);
  await expect(output).toHaveText(token);
  await page.goBack();
  await expect(page).toHaveURL(/#access$/);
  await expect(output).toHaveText(token);
  await page.route(
    "**/api/state",
    (route) =>
      route.fulfill({ status: 503, json: { detail: "Page unavailable." } }),
    { times: 1 },
  );
  await click("Done");
  await expect(output).toHaveCount(0);
  await expect(page.locator("#notice")).toContainText("Page unavailable.");
  await expect(page.locator("#work")).toContainText("Use Refresh");
  await expect(page.locator("#work")).not.toContainText("Refreshing accounts");
  await expect(page.locator("nav [aria-current]")).toHaveText("Access");
  await page.locator("#reload").click();
  await expect(
    page.getByRole("heading", { name: "Access", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByRole("link", { name: "Access", exact: true }),
  ).toHaveAttribute("aria-current", "page");
  await nav("Agents");
  await click("Manage");
  await page.goBack();
  await expect(dialog).toBeHidden();
});

test("catalog warnings reflect revoked grants and suspension disables rediscovery", async ({
  operator,
}) => {
  const { page, click, nav, signIn, catalog } = operator;
  await catalog();
  await signIn();
  await nav("Services");
  const dialog = page.getByRole("dialog");
  for (const [change, roles] of [
    ["Description changed", []],
    ["Schema changed", ["development"]],
  ]) {
    await page.route(
      "**/api/services/jira/catalog",
      (route) =>
        route.fulfill({
          json: {
            revision: 1,
            confirmation: "test",
            examples: [],
            changes: [{ tool: "jira__transition", change, roles }],
          },
        }),
      { times: 1 },
    );
    await click("Rediscover");
    await expect(dialog).toContainText(change);
    if (roles.length) {
      await expect(dialog).toContainText("Revokes development");
      await expect(dialog).toContainText(
        "revokes only the grants listed above",
      );
    } else await expect(dialog).toContainText("No grants will be revoked");
    await click("Cancel");
  }
  await click("Manage");
  await click("Confirm");
  const rediscover = page.getByRole("button", { name: "Rediscover" });
  await expect(rediscover).toBeDisabled();
  await expect(
    page.getByText("Resume the service to rediscover tools."),
  ).toBeVisible();
  await click("Manage");
  await click("Confirm");
  await expect(rediscover).toBeEnabled();
});
