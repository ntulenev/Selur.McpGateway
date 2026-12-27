import { test, expect } from "@playwright/test";
import { createServer } from "node:http";
import { randomUUID } from "node:crypto";
import { readFileSync } from "node:fs";

const version =
  "v" +
  readFileSync("src/Directory.Build.props", "utf8").match(
    /<Version>(.*?)<\/Version>/,
  )[1];
test("operator registers a client, connects a service, grants access and revokes it", async ({
  page,
  request,
}) => {
  test.setTimeout(75000);
  const errors = [];
  page.on("pageerror", (error) => errors.push(error.message));
  const key = randomUUID();
  const calls = [];
  const server = createServer(async (req, res) => {
    if (req.headers.authorization !== "Bearer " + key) {
      res.writeHead(401).end();
      return;
    }
    if (req.method !== "POST") {
      res.writeHead(405).end();
      return;
    }
    let body = "";
    for await (const chunk of req) body += chunk;
    const { id, method, params } = JSON.parse(body);
    if (id == null) {
      res.writeHead(202).end();
      return;
    }
    let result;
    if (method === "initialize")
      result = {
        protocolVersion: "2025-11-25",
        capabilities: { tools: {} },
        serverInfo: { name: "jira", version: "1.0.0" },
      };
    if (method === "tools/list")
      result = {
        tools: [
          {
            name: "transition",
            description: "Update status",
            inputSchema: {
              type: "object",
              properties: {
                project: { type: "string" },
                status: { type: "string" },
              },
              required: ["project", "status"],
            },
          },
        ],
      };
    if (method === "tools/call") {
      calls.push(params);
      result = { content: [{ type: "text", text: "Done" }] };
    }
    res.writeHead(200, { "Content-Type": "application/json" }).end(
      JSON.stringify(
        result
          ? { jsonrpc: "2.0", id, result }
          : {
              jsonrpc: "2.0",
              id,
              error: { code: -32601, message: "Method not found" },
            },
      ),
    );
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  try {
    const click = (name) =>
      page.getByRole("button", { name, exact: true }).click();
    const fill = (name, value) =>
      page.getByLabel(name).and(page.locator("form input")).fill(value);
    const nav = (name) => page.getByRole("link", { name, exact: true }).click();
    expect(await (await request.get("/version")).text()).toBe(version);
    await page.goto("/");
    await expect(page.locator("#login .version")).toHaveText(version);
    await fill("Operator token", "incorrect");
    await page.getByRole("button", { name: /Open console/ }).click();
    await expect(page.getByRole("alert")).toContainText("not accepted");
    await fill("Operator token", process.env.SELUR_TEST_TOKEN);
    await page.getByRole("button", { name: /Open console/ }).click();
    await expect(page.locator("aside .version")).toHaveText(version);
    await click("+ Register agent");
    await fill("Agent name", "dev");
    await click("Register");
    const output = page.locator("output");
    await expect(output).toHaveText(/^[0-9A-F]{64}$/);
    const token = await output.innerText();
    await click("Done");
    await expect(output).toHaveCount(0);
    await click("Assign role");
    await fill("Role", "development");
    await fill("Project", "CORE");
    await click("Assign");
    await expect(page.locator("tbody")).toContainText("development / CORE");
    await nav("Services");
    await click("+ Connect service");
    await fill("Source prefix", "jira");
    await fill(
      "MCP endpoint",
      "http://127.0.0.1:" + server.address().port + "/mcp",
    );
    await fill("Service bearer key", key);
    await click("Connect");
    await expect(page.getByText("Closed", { exact: true })).toBeVisible();
    await click("Grant access");
    await fill("Role", "development");
    await page.getByLabel("Allowed values for status").fill('["Done"]');
    await click("Save grant");
    await expect(
      page.getByRole("cell", { name: "development", exact: true }),
    ).toBeVisible();
    await page.getByLabel("Sources").selectOption("jira");
    await page.getByRole("searchbox").fill("missing");
    await expect(page.getByText("No matches")).toBeVisible();
    await click("Reset");
    await nav("Agents");
    await click("Inspect dev · 1 tool");
    const preview = page.getByRole("dialog");
    await expect(preview).toContainText("jira__transition");
    await expect(preview).toContainText('status = ["Done"]');
    await expect(preview).toContainText("CORE");
    await page.keyboard.press("Escape");
    await expect(preview).toBeHidden();
    await page.keyboard.press("/");
    await expect(page.getByRole("searchbox")).toBeFocused();
    await nav("Access");
    await expect(page.getByText('status = ["Done"]')).toBeVisible();
    const call = async () => {
      const response = await request.post("/mcp", {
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
            name: "jira__transition",
            arguments: { project: "CORE", status: "Done" },
          },
        },
      });
      expect(response.status()).toBe(200);
      return response.text();
    };
    expect(await call()).toContain("Done");
    await page.screenshot({ path: "artifacts/access.png" });
    await click("Revoke");
    await page.locator("#submit").click();
    await expect(page.getByText("No role assignments")).toBeVisible();
    await nav("Agents");
    await expect(
      page.getByRole("button", { name: "Inspect dev · No tools" }),
    ).toBeVisible();
    expect(await call()).toContain("Access denied.");
    expect(calls).toHaveLength(1);
    await nav("Audit log");
    await expect(page.locator("tbody tr")).toHaveCount(2);
    await expect(page.locator("tbody tr").first()).toContainText("Denied");
    await expect(page.locator("tbody tr").last()).toContainText("Succeeded");
    await page.getByLabel("Outcomes").selectOption("Denied");
    await expect(page.locator("tbody tr")).toHaveCount(1);
    await expect(page.locator("tbody tr")).toContainText("Denied");
    await click("Refresh");
    await expect(page.getByText("Refreshed.", { exact: true })).toBeVisible();
    await expect(page.getByLabel("Outcomes")).toHaveValue("Denied");
    await click("Reset");
    await expect(page.locator("tbody tr")).toHaveCount(2);
    await expect(page.locator("body")).not.toContainText(key);
    await click("Full history");
    await expect(
      page.getByRole("button", { name: "Export page" }),
    ).toBeVisible();
    await nav("Agents");
    await click("Manage");
    await click("Credentials");
    await click("Start handover");
    await expect(page.locator("output")).toBeVisible();
    await click("Done");
    await click("Manage");
    await click("Credentials");
    await expect(page.getByRole("dialog")).toContainText("Retiring");
    await page.getByLabel("Handover action").selectOption("Cancel handover");
    await click("Cancel handover");
    await expect(page.getByRole("dialog")).toBeHidden();
    await click("Manage");
    await click("Suspend");
    await expect(page.getByText("Suspended", { exact: true })).toBeVisible();
    await click("Manage");
    await click("Resume");
    await click("Budget");
    await page.getByRole("spinbutton").fill("20");
    await click("Save limit");
    await expect(
      page.getByRole("button", { name: /Budget .*20/ }),
    ).toBeVisible();
    await nav("Services");
    await click("Monitor");
    await page.getByLabel("Check interval (minutes)").fill("60");
    await click("Save schedule");
    await expect(page.getByRole("dialog")).toBeHidden();
    await click("Monitor");
    await expect(page.getByLabel("Check interval (minutes)")).toHaveValue("60");
    await page.getByLabel("Check interval (minutes)").fill("0");
    await click("Save schedule");
    await expect(page.getByRole("dialog")).toBeHidden();
    await click("Rediscover");
    await expect(page.getByText("No changes detected.")).toBeVisible();
    await click("Cancel");
    await click("Controls");
    await page.getByLabel("Human approval").selectOption("Required");
    await click("Save controls");
    await expect(page.getByText("Approval on")).toBeVisible();
    await nav("Access");
    await click("Assign role");
    await fill("Role", "development");
    await fill("Project", "CORE");
    await click("Assign");
    await click("Test access");
    await page
      .getByLabel("Arguments (JSON)")
      .fill('{"project":"CORE","status":"Done"}');
    await click("Check policy");
    await expect(
      page.getByText("Granted by development in CORE."),
    ).toBeVisible();
    await click("Cancel");
    await click("Review access");
    await page.getByLabel("Review period (days)").selectOption("7");
    await expect(page.getByRole("dialog")).toContainText("Incomplete history");
    await page.getByLabel("Select development/jira__transition").check();
    await page.getByLabel("Filter permissions").fill("unrelated");
    await expect(page.getByRole("dialog")).toContainText(
      "1 of 2 permissions · 1 selected",
    );
    await click("Compare selected");
    await expect(page.getByRole("dialog")).toContainText(
      "Access review evidence",
    );
    await expect(page.getByRole("dialog")).toContainText("Loses");
    await click("Cancel");
    expect(await call()).toContain("Approval required");
    await nav("Approvals");
    await click("Review");
    await page.getByLabel("Decision").selectOption("Approve");
    await click("Record decision");
    await expect(page.getByText(/Approved · @bootstrap/)).toBeVisible();
    expect(await call()).toContain("Done");
    expect(calls).toHaveLength(2);
    await nav("Audit log");
    await page
      .locator("tbody tr")
      .first()
      .getByRole("button", { name: "jira__transition" })
      .click();
    await expect(page.getByRole("dialog")).toContainText(
      "Consumed · @bootstrap · Verified",
    );
    await expect(page.getByRole("dialog")).toContainText("Complete grant");
    await click("Test current access");
    await expect(page.getByLabel("Arguments (JSON)")).toHaveValue("{}");
    await page
      .getByLabel("Arguments (JSON)")
      .fill('{"project":"OTHER","status":"Done"}');
    await click("Check policy");
    await expect(page.getByRole("dialog")).toContainText("Project mismatch");
    expect(calls).toHaveLength(2);
    await click("Cancel");
    await nav("Metrics");
    await expect(page.locator("tbody")).toContainText("jira");
    await nav("Operators");
    await click("Policy history");
    await page.getByLabel("Agent", { exact: true }).fill("dev");
    await click("Search");
    const history = page.getByRole("dialog");
    await history.locator("summary").first().click();
    await history.getByRole("checkbox").first().check();
    await click("Compare reversal");
    await expect(history).toContainText("Review reverse draft");
    await click("Cancel");

    await nav("Access");
    await click("Role templates");
    await click("Export role");
    await page.locator("select[name=sourceRole]").selectOption("development");
    await click("Select grants");
    await click("Preview file");
    await expect(page.locator("pre")).toContainText("schemaSha256");
    const download = page.waitForEvent("download");
    await click("Download JSON");
    const path = await (await download).path();
    await click("Role templates");
    await click("Import role");
    await page.locator("input[type=file]").setInputFiles(path);
    await click("Map sources");
    await page.locator("select[name=source0]").selectOption("jira");
    await click("Compare role");
    await expect(page.getByRole("dialog")).toContainText("No edits");
    await click("Done");
    await click("Role comparison");
    await click("Pin role");
    await page.locator("#editor input[name=name]").fill("approved");
    await page.locator("#editor select[name=role]").selectOption("development");
    await click("Pin baseline");
    await expect(page.getByRole("dialog")).toContainText("All grants match.");
    await click("Close");
    await page.setViewportSize({ width: 390, height: 844 });
    await click("Role comparison");
    await click("Compare");
    await expect(page.getByRole("dialog")).toContainText("Pinned grants");
    await page.getByText("Pinned grants", { exact: false }).first().click();
    await expect(page.getByRole("dialog")).toContainText("jira__transition");
    expect(
      await page
        .getByRole("dialog")
        .evaluate((node) => node.scrollWidth <= node.clientWidth),
    ).toBe(true);
    await click("Close");
    await page.setViewportSize({ width: 1360, height: 850 });
    await nav("Operators");
    await click("+ Add operator");
    await fill("Operator name", "auditor");
    await click("Issue token");
    const viewer = await page.locator("output").innerText();
    await click("Done");
    await click("Sign out");
    await fill("Operator token", viewer);
    await page.getByRole("button", { name: /Open console/ }).click();
    await expect(
      page.getByText("auditor", { exact: true }).first(),
    ).toBeVisible();
    await expect(
      page.getByRole("button", { name: "+ Add operator" }),
    ).toHaveCount(0);
    await nav("Access");
    await click("Review access");
    await expect(page.getByRole("dialog")).toContainText(
      "development/jira__transition",
    );
    await expect(page.getByRole("dialog").getByRole("checkbox")).toHaveCount(0);
    await expect(
      page.getByRole("button", { name: "Compare selected" }),
    ).toHaveCount(0);
    await click("Close");
    await nav("Audit log");
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.locator("aside .version")).toBeVisible();
    await expect(page.locator("tbody .status").first()).toBeInViewport();
    await page.screenshot({
      path: "artifacts/mobile.png",
      animations: "disabled",
    });
    await click("Sign out");
    await expect(
      page.getByLabel("Operator token", { exact: true }),
    ).toBeVisible();
    await page.setViewportSize({ width: 1360, height: 850 });
    await checkExactGrantReview(page, request, click, nav);
    expect(errors).toEqual([]);
  } finally {
    server.closeAllConnections();
    server.close();
  }
});

// Exercise the real gateway with the loopback Jira catalog from the walkthrough.
async function checkExactGrantReview(page, request, click, nav) {
  const account = await request.post("/api/operators", {
    data: { name: "exact-review", permission: "Administrator" },
    headers: { Authorization: "Bearer " + process.env.SELUR_TEST_TOKEN },
  });
  expect(account.ok()).toBeTruthy();
  const { token } = await account.json();
  const headers = { Authorization: "Bearer " + token };
  const state = await (await request.get("/api/state", { headers })).json();
  const change = (role, values) => ({
    kind: "grant",
    enabled: true,
    grant: {
      role,
      source: "jira",
      tool: "transition",
      rules: [{ name: "status", values }],
    },
  });
  const result = await request.post("/api/drafts", {
    headers,
    data: {
      revision: state.revision,
      edits: [
        change("literal", ["Open or Done"]),
        change("alternatives", ["Open", "Done"]),
      ],
    },
  });
  expect(result.ok()).toBeTruthy();
  const draft = await result.json();
  const saved = await request.post("/api/proposals/save/" + draft.id, {
    headers,
    data: { title: "Exact values" },
  });
  expect(saved.ok()).toBeTruthy();

  await page.getByLabel("Operator token", { exact: true }).fill(token);
  await page.getByRole("button", { name: /Open console/ }).click();
  await nav("Access");
  const dialog = page.getByRole("dialog");
  const checkChoices = async () => {
    for (const summary of [
      'status = ["Open or Done"]',
      'status = ["Open","Done"]',
    ]) {
      await expect(
        dialog.locator("p").filter({ hasText: summary }).first(),
      ).toBeVisible();
    }
  };
  await click("Proposals");
  await page.getByText("Exact values · v1").click();
  await checkChoices();
  await click("Open comparison");
  await click("Run checks");
  await checkChoices();
  await click("Publish changes");
  await expect(dialog).toContainText("Policy published");
  await click("Done");
  await nav("Operators");
  await click("Policy history");
  await dialog.locator("summary").first().click();
  await checkChoices();
  await click("Close");
  await click("Sign out");
}
