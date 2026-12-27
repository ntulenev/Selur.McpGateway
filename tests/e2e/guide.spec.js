import { test, expect } from "@playwright/test";
import {
  directory,
  entries,
  operations,
  standingAccess,
} from "./guide-data.js";

test.use({
  viewport: { width: 1360, height: 850 },
  locale: "en-US",
  timezoneId: "UTC",
  reducedMotion: "reduce",
});

test("backoffice guide shows effective access and the difference between denials and failures", async ({
  page,
}) => {
  // Documentation uses synthetic read models and the actual published UI and version.
  for (const [name, json] of Object.entries(operations)) {
    await page.route("**/api/" + name, (route) => route.fulfill({ json }));
  }
  await page.route("**/api/alerts", (route) =>
    route.fulfill({ json: { pending: 1, expiring: 0, unresolved: 1 } }),
  );
  await page.route("**/api/state", (route) =>
    route.fulfill({
      json: directory,
      headers: {
        "X-Selur-Permission": "Administrator",
        "X-Selur-Named": "true",
      },
    }),
  );
  await page.route("**/api/access-review?days=30", (route) =>
    route.fulfill({
      json: standingAccess,
      headers: {
        "X-Selur-Permission": "Administrator",
        "X-Selur-Named": "true",
      },
    }),
  );
  await page.route("**/api/audit", (route) => route.fulfill({ json: entries }));
  const capture = async (name) => {
    await page.mouse.move(0, 0);
    await expect(page.locator("aside .version")).toHaveText(/^v\d+\.\d+\.\d+/);
    const overflow = await page
      .locator("body, .sheet")
      .evaluateAll((items) =>
        items.some((item) => item.scrollWidth > item.clientWidth),
      );
    expect(overflow).toBe(false);
    await page.screenshot({
      path: "artifacts/backoffice/" + name + ".png",
      animations: "disabled",
    });
  };
  const nav = async (name) => {
    await page.getByRole("link", { name, exact: true }).click();
    await expect(
      page.getByRole("heading", { level: 1, name, exact: true }),
    ).toBeVisible();
  };
  await page.goto("/");
  await page.getByLabel("Operator token").fill("documentation");
  await page.getByRole("button", { name: /Open console/ }).click();
  await expect(page.getByRole("heading", { name: "Agents" })).toBeVisible();
  await capture("agents");
  await page
    .getByRole("button", { name: "Inspect release-bot · 4 tools" })
    .click();
  const panel = page.getByRole("dialog");
  await expect(panel).toContainText('status = ["In progress","Done"]');
  await expect(panel.getByRole("heading", { level: 3 })).toHaveCount(2);
  await capture("effective-access");
  await page.getByRole("button", { name: "Close access preview" }).click();
  await page.getByLabel("Tool access", { exact: true }).selectOption("empty");
  await expect(page.locator("tbody tr")).toHaveCount(1);
  await expect(page.locator("tbody")).toContainText("support-agent");
  await nav("Services");
  await page.setViewportSize({ width: 1360, height: 990 });
  await capture("services");
  await page.getByLabel("Sources").selectOption("wiki");
  await expect(page.locator("table").last().locator("tbody tr")).toHaveCount(2);
  await nav("Access");
  await page
    .getByRole("combobox", { name: "Roles", exact: true })
    .selectOption("development");
  await expect(page.locator("tbody tr")).toHaveCount(6);
  await page.setViewportSize({ width: 1360, height: 960 });
  await capture("access");
  const modal = page.getByRole("dialog");
  await page
    .getByRole("button", { name: "Change requests", exact: true })
    .click();
  await modal.getByText("Limit transitions to Done · v2").click();
  await expect(modal).toContainText("Require review → Deny");
  await capture("change-requests");
  await page.keyboard.press("Escape");
  await page
    .getByRole("button", { name: "Role comparison", exact: true })
    .click();
  await modal.getByRole("button", { name: "Compare", exact: true }).click();
  await modal.getByRole("checkbox").check();
  await expect(modal).toContainText("Broadened");
  await capture("role-comparison");
  await page.keyboard.press("Escape");
  await page.getByRole("button", { name: "Review access" }).click();
  const report = page.getByRole("dialog");
  await expect(report).toContainText("Incomplete history");
  await report.getByLabel("Filter permissions").fill("reporting");
  await report.getByLabel("Select release-bot/reporting/CORE").check();
  await expect(report).toContainText("4 of 15 permissions · 1 selected");
  await page.setViewportSize({ width: 1360, height: 1100 });
  await capture("standing-access");
  await page.setViewportSize({ width: 390, height: 844 });
  await expect(report.getByText("Compare selected")).toBeVisible();
  expect(
    await report.evaluate(
      (element) => element.scrollWidth <= element.clientWidth,
    ),
  ).toBe(true);
  await page.keyboard.press("Escape");
  await page.setViewportSize({ width: 1360, height: 850 });
  for (const name of ["Operators", "Approvals", "Metrics"]) {
    await nav(name);
    if (name === "Metrics")
      await expect(
        page.getByText("Operator webhook", { exact: true }),
      ).toBeVisible();
    await capture(name.toLowerCase());
  }
  await nav("Audit log");
  await page.setViewportSize({ width: 1360, height: 850 });
  await capture("audit");
  await page.getByLabel("Sort calls").selectOption("slowest");
  await expect(page.locator("tbody tr").first()).toContainText("Failed");
  await expect(page.locator("tbody tr").first()).toContainText("Allowed");
  await page.getByLabel("Outcomes").selectOption("Denied");
  await expect(page.locator("tbody tr")).toHaveCount(3);
  await page.setViewportSize({ width: 390, height: 844 });
  await expect(page.locator("tbody .status").first()).toBeInViewport();
  await nav("Agents");
  await expect(page.locator("tbody tr")).toHaveCount(1);
  await page.getByRole("button", { name: "Reset" }).click();
  await page
    .getByRole("button", { name: "Inspect release-bot · 4 tools" })
    .click();
  await expect(panel).toBeInViewport();
  await capture("mobile-preview");
  await page.keyboard.press("Escape");
  await nav("Services");
  await page.getByRole("button", { name: "Sign out" }).click();
  await page.getByLabel("Operator token").fill("documentation");
  await page.getByRole("button", { name: /Open console/ }).click();
  await expect(page.getByLabel("Sources")).toHaveValue("");
});
