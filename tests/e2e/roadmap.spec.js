import { readFileSync } from "node:fs";
import { test, expect } from "@playwright/test";
test("operator inspects and imports one scoped OpenAPI operation", async ({
  page,
}) => {
  test.setTimeout(75000);
  const click = (name) =>
    page.getByRole("button", { name, exact: true }).click();
  const nav = (name) => page.getByRole("link", { name, exact: true }).click();
  const fill = (name, value) =>
    page.getByLabel(name).and(page.locator("form input")).fill(value);
  const errors = [];
  page.on("pageerror", (error) => errors.push(error.message));
  await page.goto("/");
  await fill("Operator token", process.env.SELUR_TEST_TOKEN);
  await page.getByRole("button", { name: /Open console/ }).click();
  await nav("Services");
  await click("Import OpenAPI");
  await page
    .getByLabel("OpenAPI definition")
    .setInputFiles("docs/examples/tracker.json");
  await click("Inspect operations");
  await fill("Source prefix", "tracker");
  await fill("Destination origin", "https://tracker.example.test");
  await fill("Service bearer key", "local-fixture-token");
  await page.getByRole("checkbox", { name: "openCount" }).check();
  await click("Preview changes");
  await expect(page.getByText("The tool starts closed.")).toBeVisible();
  await click("Import tool");
  await expect(
    page.getByText("tracker__summary", { exact: true }),
  ).toBeVisible();
  await expect(page.locator("body")).not.toContainText("local-fixture-token");
  await nav("Access");
  await click("Policy tests");
  await click("New suite");
  await page.getByLabel("Suite JSON").fill(
    JSON.stringify({
      name: "sample",
      version: 0,
      required: false,
      cases: [
        {
          agent: "reports",
          tool: "tracker__summary",
          arguments: { project: "CORE" },
          expected: "Allow",
        },
      ],
    }),
  );
  await click("Save suite");
  await expect(page.getByRole("dialog")).toContainText("sample · v1");
  await click("Done");
  await click("Stage changes");
  await page.getByLabel("Policy action").selectOption("Change approval");
  await click("Continue");
  await page
    .getByRole("dialog")
    .getByLabel("Tool")
    .selectOption("tracker__summary");
  await click("Compare access");
  await expect(page.getByRole("dialog")).toContainText(
    "Enable review/tracker__summary",
  );
  await expect(page.getByRole("dialog")).toContainText(
    "sample v1 · Advisory · Failed",
  );
  await click("Publish changes");
  await click("Review reverse draft");
  await expect(page.getByRole("dialog")).toContainText(
    "Disable review/tracker__summary",
  );
  await click("Publish changes");
  await click("Done");
  await nav("Services");
  await page
    .locator("tr")
    .filter({ hasText: "tracker.example.test" })
    .getByRole("button", { name: "Manage" })
    .click();
  await page.getByLabel("Service action").selectOption("Remove");
  await click("Confirm");
  await expect(page.getByText("tracker__summary", { exact: true })).toHaveCount(
    0,
  );
  expect(errors).toEqual([]);
});

test("OpenAPI review keeps the submitted operation and route together", async ({
  page,
}) => {
  const definition = JSON.parse(
    readFileSync("docs/examples/tracker.json", "utf8"),
  );
  const original = "/projects/{project}/summary";
  const alternate = structuredClone(definition.paths[original]);
  alternate.get.operationId = "alternate";
  definition.paths["/alternate/{project}"] = alternate;
  const click = (name) =>
    page.getByRole("button", { name, exact: true }).click();
  await page.goto("/#services");
  await page.getByLabel("Operator token").fill(process.env.SELUR_TEST_TOKEN);
  await page.getByRole("button", { name: /Open console/ }).click();
  await click("Import OpenAPI");
  await page.getByLabel("OpenAPI definition").setInputFiles({
    name: "routes.json",
    mimeType: "application/json",
    buffer: Buffer.from(JSON.stringify(definition)),
  });
  await click("Inspect operations");
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel("Source prefix").fill("routes");
  await dialog
    .getByLabel("Destination origin")
    .fill("https://tracker.example.test");
  await dialog.getByLabel("Service bearer key").fill("local-fixture-token");
  const operation = dialog.locator("select[name=operation]");
  await operation.selectOption("summary");
  await dialog.getByRole("checkbox", { name: "openCount" }).check();
  const path = "**/api/openapi/preview";
  let release;
  const gate = new Promise((resolve) => (release = resolve));
  await page.route(path, async (route) => {
    const response = await route.fetch();
    await gate;
    await route.fulfill({ response });
  });
  const preview = page.waitForRequest(path);
  await click("Preview changes");
  await preview;
  try {
    await expect(operation).toBeDisabled();
    // Even a programmatic change must not alter the submitted route.
    await operation.evaluate((select) => {
      select.value = "alternate";
      select.dispatchEvent(new Event("change"));
    });
  } finally {
    release();
  }
  await expect(dialog).toContainText("New tool · routes__summary");
  await expect(dialog).toContainText("GET " + original);
  await expect(dialog).not.toContainText("alternate");
  const saved = page.waitForRequest("**/api/openapi");
  await click("Import tool");
  expect((await saved).postDataJSON().operation).toBe("summary");
  await expect(
    page.getByText("routes__summary", { exact: true }),
  ).toBeVisible();
});
