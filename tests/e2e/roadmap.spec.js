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
  await page
    .getByLabel("Suite JSON")
    .fill(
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
