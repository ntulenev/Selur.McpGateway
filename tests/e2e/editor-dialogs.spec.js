import { test, expect } from "@playwright/test";
import { directory, operations } from "./guide-data.js";

test("switching between account, service and policy dialogs clears prior values", async ({
  page,
}) => {
  const errors = [];
  page.on("pageerror", (error) => errors.push(error.message));
  const headers = {
    "X-Selur-Permission": "Administrator",
    "X-Selur-Named": "true",
  };
  await page.route("**/api/state", (route) =>
    route.fulfill({ json: directory, headers }),
  );
  await page.route("**/api/alerts", (route) =>
    route.fulfill({ json: { pending: 0, expiring: 0, unresolved: 0 } }),
  );
  for (const key of ["operators", "changes"]) {
    await page.route("**/api/" + key, (route) =>
      route.fulfill({ json: operations[key] }),
    );
  }
  await page.goto("/");
  await page.getByLabel("Operator token").fill("example");
  await page.getByRole("button", { name: /Open console/ }).click();
  const dialog = page.getByRole("dialog");
  const button = (name) => page.getByRole("button", { name, exact: true });
  const navigate = (name) =>
    page.getByRole("link", { name, exact: true }).click();
  const cancel = async () => {
    await dialog.getByRole("button", { name: "Cancel" }).click();
    await expect(dialog).toHaveCount(0);
  };

  await page
    .getByRole("button", { name: /^Budget/ })
    .first()
    .click();
  await dialog.getByLabel("Calls per minute").fill("75");
  await cancel();

  await navigate("Services");
  await button("Approval on").first().click();
  await expect(dialog.getByLabel("Human approval")).toHaveValue("Required");
  await expect(dialog.locator("[name=limit]")).toHaveCount(0);
  await cancel();

  await button("Grant access").first().click();
  await expect(dialog.locator("[name=role]")).toBeVisible();
  await expect(dialog.locator("[name=review]")).toHaveCount(0);
  await cancel();

  await navigate("Operators");
  await button("+ Add operator").click();
  await expect(dialog.getByLabel("Permission")).toHaveValue("ReadOnly");
  await expect(dialog.locator("[name=role]")).toHaveCount(0);
  await cancel();
  expect(errors).toEqual([]);
});

for (const scenario of [
  "sign out",
  "another login",
  "new form",
  "late error",
  "navigate",
]) {
  test(
    "a delayed service dialog does not outlive its owner · " + scenario,
    async ({ page }) => {
      let permission = "Administrator";
      await page.route("**/api/state", (route) =>
        route.fulfill({
          json: { ...directory, revision: 1 },
          headers: { "X-Selur-Permission": permission },
        }),
      );
      await page.route("**/api/alerts", (route) =>
        route.fulfill({ json: { pending: 0, expiring: 0, unresolved: 0 } }),
      );
      const catalog = scenario === "navigate";
      const path = catalog
        ? "**/api/services/git/catalog"
        : "**/api/services/git/monitor";
      let release;
      const pending = new Promise((resolve) => (release = resolve));
      await page.route(path, async (route) => {
        await pending;
        await route.fulfill({
          status: scenario === "late error" ? 500 : 200,
          headers: { "X-Selur-Permission": "Administrator" },
          json: {
            changes: [],
            examples: [],
            minutes: 20,
            detail: "Obsolete error",
          },
        });
      });
      const button = (name) => page.getByRole("button", { name, exact: true });
      const login = async (value) => {
        await page.getByLabel("Operator token").fill(value);
        await page.getByRole("button", { name: /Open console/ }).click();
        await expect(
          page.getByRole("heading", { name: /^(Agents|Services)$/ }),
        ).toBeVisible();
      };
      await page.goto("/");
      await login("first");
      await page.getByRole("link", { name: "Services" }).click();
      const started = page.waitForRequest(path);
      await button(catalog ? "Rediscover" : "Monitor")
        .first()
        .click();
      await started;
      const form = scenario === "new form" || scenario === "late error";
      if (form) {
        await button("+ Connect service").click();
        await page.getByLabel("Source prefix").fill("unsaved");
      } else if (catalog) {
        await page.getByRole("link", { name: "Agents" }).click();
        await expect(
          page.getByRole("heading", { name: "Agents" }),
        ).toBeVisible();
      } else {
        await button("Sign out").click();
        if (scenario === "another login") {
          permission = "ReadOnly";
          await login("second");
        }
      }
      const result = page.waitForResponse(path);
      release();
      await (await result).finished();
      await page.evaluate(
        () =>
          new Promise((resolve) =>
            requestAnimationFrame(() => requestAnimationFrame(resolve)),
          ),
      );
      await expect(page.locator("#notice")).not.toContainText("Obsolete error");
      if (form) {
        await expect(page.getByLabel("Source prefix")).toHaveValue("unsaved");
        await expect(page.getByLabel("Source prefix")).toBeFocused();
        await expect(button("Connect")).toBeEnabled();
      } else await expect(page.getByRole("dialog")).toHaveCount(0);
      if (scenario === "sign out") {
        await expect(page.locator("#console")).not.toHaveAttribute(
          "data-permission",
        );
        await expect(page.locator("#fields")).toBeEmpty();
      }
      if (scenario === "another login")
        await expect(page.locator("#console")).toHaveAttribute(
          "data-permission",
          "ReadOnly",
        );
    },
  );
}

test("reopening an agent inspector before the previous close event keeps the new details", async ({
  page,
}) => {
  await page.route("**/api/state", (route) =>
    route.fulfill({
      json: directory,
      headers: { "X-Selur-Permission": "Administrator" },
    }),
  );
  await page.route("**/api/alerts", (route) =>
    route.fulfill({ json: { pending: 0, expiring: 0, unresolved: 0 } }),
  );
  await page.goto("/");
  await page.getByLabel("Operator token").fill("example");
  await page.getByRole("button", { name: /Open console/ }).click();
  const panel = page.locator("#inspector");
  const content = panel.locator(".details");
  await page.getByRole("button", { name: /Inspect build-assistant/ }).click();
  for (const name of ["build-assistant", "docs-indexer"]) {
    await panel.evaluate((dialog, name) => {
      const closed = new Promise((resolve) =>
        dialog.addEventListener("close", () => resolve(), { once: true }),
      );
      dialog.querySelector("button").click();
      document
        .querySelector('button[aria-label^="Inspect ' + name + ' ·"]')
        .click();
      return closed;
    }, name);
    await expect(panel).toBeVisible();
    await expect(panel.getByRole("heading", { level: 2 })).toHaveText(name);
    await expect(content.locator("section").first()).toBeVisible();
  }
  await page.keyboard.press("Escape");
  await expect(panel).toBeHidden();
  await expect(content).toBeEmpty();
  await page.getByRole("button", { name: /Inspect build-assistant/ }).click();
  await page.evaluate(() => (location.hash = "#access"));
  await expect(panel).toBeHidden();
  await page.getByRole("button", { name: "Sign out" }).click();
  await expect(content).toBeEmpty();
  await expect(panel.locator("h2")).toBeEmpty();
});

for (const status of [200, 409]) {
  test(
    "a queued close preserves the next Monitor response · " + status,
    async ({ page }) => {
      await page.route("**/api/state", (route) =>
        route.fulfill({
          json: { ...directory, revision: 1 },
          headers: { "X-Selur-Permission": "Administrator" },
        }),
      );
      await page.route("**/api/alerts", (route) =>
        route.fulfill({ json: { pending: 0, expiring: 0, unresolved: 0 } }),
      );
      await page.goto("/#services");
      await page.getByLabel("Operator token").fill("example");
      await page.getByRole("button", { name: /Open console/ }).click();
      await page.getByRole("button", { name: "+ Connect service" }).click();
      const path = "**/api/services/git/monitor";
      let release;
      const pending = new Promise((resolve) => (release = resolve));
      await page.route(path, async (route) => {
        await pending;
        await route.fulfill({
          status,
          json: { minutes: 20, changes: [], detail: "Catalog changed." },
        });
      });
      // Start the next request in the same turn. The browser queues the native
      // close event until after the second click, before the response arrives.
      const request = page.waitForRequest(path);
      await page
        .getByText("Monitor", { exact: true })
        .first()
        .evaluate((monitor) => {
          const dialog = document.querySelector("#changes");
          const closed = new Promise((resolve) =>
            dialog.addEventListener("close", () => resolve(), { once: true }),
          );
          dialog.querySelector("#cancel").click();
          monitor.click();
          return closed;
        });
      await request;
      release();
      if (status === 200) {
        await expect(page.getByLabel("Check interval (minutes)")).toHaveValue(
          "20",
        );
        await page.keyboard.press("Escape");
        await expect(page.getByRole("dialog")).toBeHidden();
        await expect(page.locator("#fields")).toBeEmpty();
      } else
        await expect(page.locator("#notice")).toHaveText("Catalog changed.");
    },
  );
}
