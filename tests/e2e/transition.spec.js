import { test, expect } from "@playwright/test";
import { createServer } from "node:http";
import { randomUUID } from "node:crypto";

test("a reviewer approves one transition and the administrator reconciles a lost reply", async ({
  page,
  request,
}) => {
  test.setTimeout(75000);
  const key = randomUUID();
  const source = "changes";
  const operator = process.env.SELUR_TEST_TOKEN;
  const calls = [];
  const rest = createServer(async (req, res) => {
    if (req.headers.authorization !== "Bearer " + key)
      return res.writeHead(401).end();
    if (req.method === "GET" && req.url === "/operations/" + calls[0]) {
      res
        .writeHead(200, { "content-type": "application/json" })
        .end(JSON.stringify({ reference: calls[0], outcome: "Applied" }));
      return;
    }
    if (req.method !== "POST" || req.url !== "/projects/CORE/transition")
      return res.writeHead(400).end();
    for await (const part of req) void part;
    calls.push(req.headers["idempotency-key"]);
    res.destroy();
  });
  await new Promise((resolve) => rest.listen(0, "127.0.0.1", resolve));
  const nav = (name) => page.getByRole("link", { name, exact: true }).click();
  const click = (name) =>
    page.getByRole("button", { name, exact: true }).click();
  const fill = (label, value) =>
    page.getByLabel(label).and(page.locator("form input")).fill(value);
  const admin = async (path, data) => {
    const reply = await request.post("/api/" + path, {
      data,
      headers: { Authorization: "Bearer " + operator },
    });
    expect(reply.ok()).toBe(true);
    if (reply.status() !== 204) return reply.json();
  };
  try {
    await page.goto("/");
    await fill("Operator token", operator);
    await page.getByRole("button", { name: /Open console/ }).click();
    await nav("Services");
    await click("Import OpenAPI");
    await page
      .getByLabel("OpenAPI definition")
      .setInputFiles("docs/examples/transition.json");
    await click("Inspect operations");
    await fill("Source prefix", source);
    await fill("Destination origin", "http://127.0.0.1:" + rest.address().port);
    await fill("Service bearer key", key);
    await page.getByRole("checkbox", { name: "status", exact: true }).check();
    await page
      .getByRole("checkbox", { name: /I verified independent lookup/ })
      .check();
    await click("Preview changes");
    await click("Import tool");
    await expect(
      page.getByText("changes__transition", { exact: true }),
    ).toBeVisible();
    const agent = "transition-bot",
      role = "status-editor";
    const { token } = await admin("agents", { agent });
    await admin("assign", { agent, role, project: "CORE" });
    await admin("grant", {
      role,
      source,
      tool: "transition",
      rules: [{ name: "status", values: ["Done"] }],
    });
    const call = async () =>
      (
        await request.post("/mcp", {
          headers: {
            authorization: "Bearer " + token,
            accept: "application/json, text/event-stream",
            "MCP-Protocol-Version": "2025-11-25",
          },
          data: {
            jsonrpc: "2.0",
            id: 1,
            method: "tools/call",
            params: {
              name: "changes__transition",
              arguments: { project: "CORE", status: "Done" },
            },
          },
        })
      ).text();
    expect(await call()).toContain("Approval required");
    await nav("Approvals");
    await click("Waiting · 1");
    await page
      .locator("tr")
      .filter({ hasText: agent })
      .getByRole("button", { name: "Review" })
      .click();
    await expect(page.getByRole("dialog")).toBeVisible();
    const [review] = await (
      await request.get("/api/approvals?expiring=false", {
        headers: { Authorization: "Bearer " + operator },
      })
    ).json();
    const link = "/#approvals?reference=" + review.id;
    // A signed-in hash change can consume the reference before a reload.
    await page.goto("about:blank");
    await page.goto(link);
    await expect(page).toHaveURL(link);
    await expect(page.getByLabel("Operator token")).toBeVisible();
    await expect(page.getByRole("dialog")).toBeHidden();
    await fill("Operator token", operator);
    await page.getByRole("button", { name: /Open console/ }).click();
    await expect(page.getByRole("dialog")).toBeVisible();
    await page.getByLabel("Decision").selectOption("Approve");
    await click("Record decision");
    await expect(page.getByRole("dialog")).toBeHidden();
    await page.goto(link);
    await expect(
      page.getByText("This operation no longer awaits a decision."),
    ).toBeVisible();
    await expect(page.getByRole("dialog")).toBeHidden();
    expect(await call()).toContain("Service unavailable");
    await nav("Audit log");
    await click("Unresolved");
    await page.getByRole("button", { name: calls[0], exact: true }).click();
    await click("Check destination");
    await expect(page.getByText("Destination · Applied")).toBeVisible();
    await click("Record finding");
    await page.getByLabel("Observed result").selectOption("Applied");
    await fill("Case reference", "OPS-71");
    await click("Save finding");
    await expect(page.getByRole("dialog")).toBeHidden();
    await page
      .getByRole("button", { name: "changes__transition", exact: true })
      .first()
      .click();
    await expect(page.getByRole("dialog")).toContainText("OPS-71");
    expect(calls).toHaveLength(1);
  } finally {
    rest.closeAllConnections();
    rest.close();
  }
});
