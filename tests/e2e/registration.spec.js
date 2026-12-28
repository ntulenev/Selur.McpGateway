import { expect } from "@playwright/test";
import { test } from "./operator-fixture.js";

test.describe.configure({ timeout: 75000 });

const headers = () => ({
  Authorization: "Bearer " + process.env.SELUR_TEST_TOKEN,
});

for (const agent of [true, false]) {
  const name = agent ? "Agent" : "Service";
  test(
    "stale removal preserves a replacement " + name.toLowerCase(),
    async ({ operator }) => {
      const { page, request, register, signIn, catalog, assign, click, nav } =
        operator;
      await register();
      await catalog();
      await signIn();
      if (!agent) await nav("Services");
      await click("Manage");
      await page
        .getByLabel(agent ? "Account action" : "Service action")
        .selectOption("Remove");
      const path = agent ? "/api/agents/dev" : "/api/services/jira";
      expect(
        (await request.delete(path, { headers: headers() })).status(),
      ).toBe(204);
      if (agent) {
        await register();
        await assign();
      } else await catalog();
      const read = async () =>
        (await request.get("/api/state", { headers: headers() })).json();
      const before = await read();
      const result = page.waitForResponse("**" + path + "?revision=*");
      await page.locator("#submit").click();
      expect((await result).status()).toBe(409);
      await expect(page.getByRole("dialog")).toContainText("Refresh");
      const after = await read();
      expect(after.revision).toBe(before.revision);
      expect(after.assignments).toEqual(before.assignments);
      expect(after.grants).toEqual(before.grants);
      await click("Cancel");
      await click("Refresh");
      await expect(page.getByText("Refreshed.", { exact: true })).toBeVisible();
      await click("Manage");
      await page
        .getByLabel(agent ? "Account action" : "Service action")
        .selectOption("Remove");
      const confirmed = page.waitForResponse(
        "**" + path + "?revision=" + before.revision,
      );
      await page.locator("#submit").click();
      expect((await confirmed).status()).toBe(204);
      const current = await read();
      expect(agent ? current.agents : current.services).toHaveLength(0);
    },
  );
}

test("concurrent monitoring changes require a fresh interval", async ({
  operator,
}) => {
  const { page, request, catalog, signIn, nav, click } = operator;
  await catalog();
  await signIn();
  await nav("Services");
  await click("Monitor");
  const interval = page.getByLabel("Check interval (minutes)");
  await expect(interval).toHaveValue("0");
  const changed = await request.post("/api/services/jira/monitor/5", {
    headers: headers(),
  });
  expect(changed.status()).toBe(204);
  await click("Save schedule");
  await expect(page.getByRole("dialog")).toContainText("The schedule changed");
  await click("Cancel");
  await click("Monitor");
  await expect(interval).toHaveValue("5");
  await interval.fill("0");
  await click("Save schedule");
  await expect(page.getByRole("dialog")).toBeHidden();
  await click("Monitor");
  await expect(interval).toHaveValue("0");
});
