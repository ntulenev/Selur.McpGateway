import { expect } from "@playwright/test";
import { test } from "./operator-fixture.js";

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
      await page.getByLabel(name + " action").selectOption("Remove");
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
    },
  );
}
