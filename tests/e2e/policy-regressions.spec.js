import { test, expect } from "@playwright/test";
import { directory, entries } from "./guide-data.js";

test.beforeEach(async ({ page }) => {
  const state = structuredClone(directory);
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

test("a late audit response cannot replace the selected scope", async ({
  page,
}) => {
  await page.route("**/api/audit", (route) => route.fulfill({ json: entries }));
  let release;
  const delayed = new Promise((resolve) => {
    release = resolve;
  });
  await page.route("**/api/audit?*", async (route) => {
    const old =
      new URL(route.request().url()).searchParams.get("unresolved") === "false";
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
  await page.getByRole("button", { name: "Full history", exact: true }).click();
  await earlier;
  await page.getByLabel("History scope").selectOption({ index: 1 });
  await expect(page.getByText("current-filter")).toBeVisible();
  const received = page.waitForResponse(/unresolved=false/);
  release();
  await (await received).finished();
  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: "Export page" }).click();
  const stream = await (await download).createReadStream();
  let contents = "";
  for await (const chunk of stream) contents += chunk;
  expect(JSON.parse(contents)[0].correlation).toBe("current-filter");
  await expect(page.locator(".paging tbody")).toContainText("current-filter");
});
