import { test, expect } from "@playwright/test";
import { directory, entries } from "./guide-data.js";

const preciseDeadline = "2099-12-17T17:01:02.789Z";

test.beforeEach(async ({ page }) => {
  const state = structuredClone(directory);
  state.assignments[0].expires = preciseDeadline;
  state.grants.find((g) => g.tool === "transition").expires = preciseDeadline;
  state.grants.find((g) => g.tool === "transition").rules[0].values = [
    "Waiting, pending",
    "   ",
    "  Ready  ",
    "line\nbreak",
  ];
  await page.route("**/api/state", (route) =>
    route.fulfill({
      json: state,
      headers: { "X-Selur-Permission": "Administrator" },
    }),
  );
  await page.route("**/api/alerts", (route) =>
    route.fulfill({ json: { pending: 0, expiring: 0, unresolved: 1 } }),
  );
  await page.goto("/");
  await page.getByLabel("Operator token").fill("fixture");
  await page.getByRole("button", { name: /Open console/ }).click();
  await expect(page.getByRole("heading", { name: "Agents" })).toBeVisible();
});

test("expiry-only grant edits preserve literal strings and require explicit unrestricted access", async ({
  page,
}) => {
  await page.route("**/api/grant", (route) => route.fulfill({ status: 204 }));
  await page.getByRole("link", { name: "Access", exact: true }).click();
  const summary = page
    .locator(".rule-summary")
    .filter({ hasText: "Waiting, pending" });
  await expect(summary).toHaveCSS("white-space", "break-spaces");
  await expect(summary).toContainText(
    '["Waiting, pending","   ","  Ready  ","line\\nbreak"]',
  );
  const open = () =>
    page
      .getByRole("row")
      .filter({ hasText: "jira__transition" })
      .first()
      .getByRole("button", { name: "Edit" })
      .click();
  const save = async () => {
    const result = page.waitForRequest("**/api/grant");
    await page.getByRole("button", { name: "Save grant" }).click();
    await expect(page.getByRole("dialog")).toBeHidden();
    return (await result).postDataJSON().rules[0].values;
  };
  await open();
  await page.locator("[name=expires]").fill("2099-01-01T00:00:00");
  expect(await save()).toEqual([
    "Waiting, pending",
    "   ",
    "  Ready  ",
    "line\nbreak",
  ]);
  await open();
  await page.getByLabel("Allow any scalar for status").check();
  expect(await save()).toEqual([]);
});

for (const form of [
  { path: "assign", row: directory.assignments[0].agent, save: "Assign" },
  { path: "grant", row: "jira__transition", save: "Save grant" },
]) {
  test(
    "saving an unchanged " + form.path + " preserves milliseconds",
    async ({ page }) => {
      const route = "**/api/" + form.path;
      await page.route(route, (r) => r.fulfill({ status: 204 }));
      await page.getByRole("link", { name: "Access", exact: true }).click();
      await page
        .getByRole("row")
        .filter({ hasText: form.row })
        .first()
        .getByRole("button", { name: "Edit" })
        .click();
      const result = page.waitForRequest(route);
      await page
        .getByRole("dialog")
        .getByRole("button", { name: form.save, exact: true })
        .click();
      expect((await result).postDataJSON().expires).toBe(preciseDeadline);
    },
  );
}

test.use({ trace: "retain-on-failure" });

test.describe("audit downloads", () => {
  test.describe.configure({ timeout: 75000 });
  test("a late audit response cannot replace the selected scope", async ({
    page,
  }, info) => {
    await page.route("**/api/audit", (route) =>
      route.fulfill({ json: entries }),
    );
    let release;
    const delayed = new Promise((resolve) => {
      release = resolve;
    });
    await page.route("**/api/audit?*", async (route) => {
      const old =
        new URL(route.request().url()).searchParams.get("unresolved") ===
        "false";
      if (old) await delayed;
      await route.fulfill({
        json: [
          {
            ...entries[0],
            correlation: old ? "previous-filter" : "current-filter",
            outcome: old ? "Succeeded" : "Failed",
          },
        ],
      });
    });
    await page.getByRole("link", { name: "Audit log" }).click();
    const earlier = page.waitForRequest(/unresolved=false/);
    await page
      .getByRole("button", { name: "Full history", exact: true })
      .click();
    await earlier;
    await page.getByLabel("History scope").selectOption({ index: 1 });
    await expect(page.getByText("current-filter")).toBeVisible();
    const received = page.waitForResponse(/unresolved=false/);
    release();
    await (await received).finished();
    const start = performance.now();
    const timings = {};
    const mark = (phase) =>
      (timings[phase] = Math.round(performance.now() - start));
    try {
      const download = page.waitForEvent("download").then((file) => {
        mark("downloadEventMs");
        return file;
      });
      await page.getByRole("button", { name: "Export page" }).click();
      mark("clickMs");
      const stream = await (await download).createReadStream();
      mark("streamOpenedMs");
      let contents = "";
      for await (const chunk of stream) contents += chunk;
      mark("streamFinishedMs");
      expect(JSON.parse(contents)[0].correlation).toBe("current-filter");
      await expect(page.locator(".paging tbody")).toContainText(
        "current-filter",
      );
    } finally {
      await info.attach("export-timings.json", {
        contentType: "application/json",
        body: JSON.stringify(timings),
      });
    }
  });
});
