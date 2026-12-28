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
