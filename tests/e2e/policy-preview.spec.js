import { expect } from "@playwright/test";
import { test } from "./operator-fixture.js";

test.describe.configure({ timeout: 75000 });
const args = '{"project":"CORE","status":"Done"}';

async function openPolicy(operator) {
  const { register, catalog, assign, signIn, nav } = operator;
  await register();
  await catalog();
  await assign();
  await signIn();
  await nav("Access");
}

async function changeApproval({ page, click }, mode) {
  await click("Stage changes");
  await page.getByLabel("Policy action").selectOption("Change approval");
  await click("Continue");
  await page.getByLabel("Human approval").selectOption(mode);
  await click("Compare access");
  await click("Test sample");
}

test("policy samples distinguish approval from access in both directions", async ({
  operator,
}) => {
  const { page, click, calls } = operator;
  await openPolicy(operator);
  const output = page.getByRole("dialog").getByRole("status");
  const check = async (input, decision) => {
    await page.getByLabel("Arguments (JSON)").fill(input);
    await click("Check access");
    await expect(output).toHaveText(decision);
  };
  await changeApproval(operator, "Required");
  await check(
    args,
    "Live · Allow (Complete grant) → Draft · Require review (Complete grant)",
  );
  await check(
    args.replace("CORE", "OTHER"),
    "Live · Deny (Project mismatch) → Draft · Deny (Project mismatch)",
  );
  await click("Back to comparison");
  await click("Publish changes");
  await click("Done");
  await changeApproval(operator, "Off");
  await check(
    args,
    "Live · Require review (Complete grant) → Draft · Allow (Complete grant)",
  );
  expect(calls).toHaveLength(0);
});

test("rejected previews retain duplicate arguments and clear the previous result", async ({
  operator,
}) => {
  const { page, click, calls } = operator;
  await openPolicy(operator);
  const input = page.getByLabel("Arguments (JSON)");
  const dialog = page.getByRole("dialog");
  const output = dialog.getByRole("status");
  for (const draft of [false, true]) {
    if (draft) await changeApproval(operator, "Required");
    else await click("Test access");
    const action = draft ? "Check access" : "Check policy";
    await input.fill(args);
    await click(action);
    await expect(output).toContainText("Allow");
    const invalid = args.replace(
      '"project":',
      '"project":"OTHER","\\u0070roject":',
    );
    await input.fill(invalid);
    const response = page.waitForResponse(
      draft ? "**/api/drafts/*/test" : "**/api/preview",
    );
    await click(action);
    const reply = await response;
    expect(reply.status()).toBe(400);
    expect(reply.request().postData()).toContain(invalid);
    await expect(dialog).toContainText("duplicate properties");
    await expect(input).toHaveValue(invalid);
    await expect(output).toBeEmpty();
    await click("Cancel");
  }
  expect(calls).toHaveLength(0);
});

for (const draft of [false, true]) {
  test(
    "changes to a " +
      (draft ? "draft" : "live") +
      " sample discard old results and errors",
    async ({ operator }) => {
      const { page, click, request, calls } = operator;
      const headers = {
        Authorization: "Bearer " + process.env.SELUR_TEST_TOKEN,
      };
      const extra = await request.post("/api/services", {
        headers,
        data: {
          source: "zeta",
          key: operator.key,
          endpoint: operator.endpoint,
        },
      });
      expect(extra.ok()).toBeTruthy();
      const second = await request.post("/api/agents", {
        headers,
        data: { agent: "second" },
      });
      expect(second.ok()).toBeTruthy();
      await openPolicy(operator);
      if (draft) await changeApproval(operator, "Required");
      else await click("Test access");
      const dialog = page.getByRole("dialog");
      const input = dialog.getByLabel("Arguments (JSON)");
      const action = draft ? "Check access" : "Check policy";
      const output = dialog.getByRole("status");
      await dialog.getByLabel("Agent").selectOption("dev");
      await dialog.getByLabel("Tool").selectOption("jira__transition");
      const error = dialog.locator(".error");
      const path = draft ? "**/api/drafts/*/test" : "**/api/preview";
      const denied = args.replace("CORE", "OTHER");
      for (const text of [args, '{"project":"CORE","project":"OTHER"}']) {
        let release;
        const pending = new Promise((resolve) => (release = resolve));
        await page.route(
          path,
          async (route) => {
            const response = await route.fetch();
            await pending;
            await route.fulfill({ response });
          },
          { times: 1 },
        );
        await input.fill(text);
        const sent = page.waitForRequest(path);
        await click(action);
        await sent;
        await input.fill(denied);
        release();
        await expect(
          dialog.getByRole("button", { name: action }),
        ).toBeEnabled();
        await expect(output).toBeEmpty();
        await expect(error).toBeEmpty();
      }
      await click(action);
      await expect(output).toContainText("Project mismatch");
      await input.fill(args);
      await expect(output).toBeEmpty();
      await click(action);
      await expect(output).toContainText("Allow");
      await dialog.getByLabel("Agent").selectOption("second");
      await expect(output).toBeEmpty();
      await input.fill("[]");
      await click(action);
      await expect(error).toContainText("JSON object");
      await dialog.getByLabel("Tool").selectOption("zeta__transition");
      await expect(error).toBeEmpty();
      expect(calls).toHaveLength(0);
    },
  );
}

test("an unchanged approval stays editable and does not offer publication", async ({
  operator,
}) => {
  await openPolicy(operator);
  const { page, click } = operator;
  await click("Stage changes");
  await page.getByLabel("Policy action").selectOption("Change approval");
  await click("Continue");
  const mode = page.getByLabel("Human approval");
  await mode.selectOption("Off");
  await click("Compare access");
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("No policy changes");
  await expect(mode).toBeEnabled();
  await expect(
    dialog.getByRole("button", { name: "Publish changes" }),
  ).toHaveCount(0);
  await mode.selectOption("Required");
  await click("Compare access");
  await expect(dialog).toContainText("Enable review/jira__transition");
  await click("Cancel");
});
