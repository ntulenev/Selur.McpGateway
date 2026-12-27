import { test, expect } from "@playwright/test";
test("named administrator saves and reopens a private change", async ({
  page,
  request,
}) => {
  const bootstrap = process.env.SELUR_TEST_TOKEN;
  const post = async (path, data, token = bootstrap) => {
    const response = await request.post("/api/" + path, {
      data,
      headers: { Authorization: "Bearer " + token },
    });
    expect(response.ok()).toBeTruthy();
    return response.status() === 204 ? null : response.json();
  };
  const author = (
    await post("operators", { name: "author", permission: "Administrator" })
  ).token;
  await post("agents", { agent: "proposal-agent" });
  const click = (name) =>
    page.getByRole("button", { name, exact: true }).click();
  const login = async (token) => {
    await page.goto("/");
    await page.getByLabel("Operator token").fill(token);
    await page.getByRole("button", { name: /Open console/ }).click();
    await page.getByRole("link", { name: "Access", exact: true }).click();
  };
  await login(author);
  await click("Stage changes");
  await click("Continue");
  await page
    .getByRole("combobox", { name: "Agent", exact: true })
    .selectOption("proposal-agent");
  await page.locator("#editor input[name=role]").fill("author-role");
  await page.locator("#editor input[name=project]").fill("CORE");
  await click("Compare access");
  await click("Save proposal");
  await page.locator("#editor input[name=title]").fill("Reporting access");
  await click("Save");
  await click("Done");
  await page.reload();
  await login(author);
  await click("Proposals");
  await page.getByText("Reporting access · v1").click();
  await click("Open comparison");
  await expect(page.getByRole("dialog")).toContainText("Current revision");
  await click("Run checks");
  await expect(page.getByRole("dialog")).toContainText(
    "proposal-agent/author-role/CORE",
  );
  await click("Publish changes");
  await expect(page.getByRole("dialog")).toContainText("Policy published");
  await click("Done");
  await click("Proposals");
  await expect(page.getByRole("dialog")).toContainText("No saved proposals");
});
