import { test as base, expect } from "@playwright/test";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { createInterface } from "node:readline";
import { resolve } from "node:path";
import { startCatalog } from "./mcp-fixture.js";

// Each workflow has its own policy, audit history and loopback service.
async function address(host) {
  const lines = createInterface({ input: host.stdout });
  for await (const line of lines) {
    const endpoint = line.match(
      /Now listening on: (http:\/\/127\.0\.0\.1:\d+)/,
    );
    if (endpoint) return endpoint[1];
  }
  throw new Error("The test gateway exited before binding a loopback port.");
}

export const test = base.extend({
  gateway: [
    async ({}, use, info) => {
      const host = spawn("dotnet", ["Selur.McpGateway.dll"], {
        cwd: resolve("artifacts/publish"),
        stdio: ["ignore", "pipe", "inherit"],
        windowsHide: true,
        env: {
          ...process.env,
          ASPNETCORE_URLS: "http://127.0.0.1:0",
          "Logging__LogLevel__Microsoft.Hosting.Lifetime": "Information",
          Operator__Token: process.env.SELUR_TEST_TOKEN,
          Storage__Path: info.outputPath("gateway.db"),
        },
      });
      const exited = once(host, "exit");
      try {
        const url = await address(host);
        host.stdout.resume();
        await use(url);
      } finally {
        host.kill();
        await exited;
      }
    },
    { timeout: 60000 },
  ],
  operator: async ({ browser, gateway }, use) => {
    const context = await browser.newContext({ baseURL: gateway });
    const page = await context.newPage();
    const request = context.request;
    const errors = [];
    page.on("pageerror", (error) => errors.push(error.message));
    const { server, key, calls } = await startCatalog();
    const endpoint = "http://127.0.0.1:" + server.address().port + "/mcp";
    const click = (name) =>
      page.getByRole("button", { name, exact: true }).click();
    const fill = (name, value) =>
      page.getByLabel(name).and(page.locator("form input")).fill(value);
    const nav = (name) => page.getByRole("link", { name, exact: true }).click();
    async function signIn() {
      await page.goto("/");
      await fill("Operator token", process.env.SELUR_TEST_TOKEN);
      await page.getByRole("button", { name: /Open console/ }).click();
      await expect(page.getByRole("heading", { name: "Agents" })).toBeVisible();
    }
    const post = async (path, data) => {
      const response = await request.post("/api/" + path, {
        headers: { Authorization: "Bearer " + process.env.SELUR_TEST_TOKEN },
        data,
      });
      expect(response.ok(), path).toBeTruthy();
      return response.status() === 204 ? null : response.json();
    };
    async function catalog() {
      await post("services", { source: "jira", key, endpoint });
      await post("grant", {
        role: "development",
        source: "jira",
        tool: "transition",
        rules: [{ name: "status", values: ["Done"] }],
      });
    }
    const register = async () => (await post("agents", { agent: "dev" })).token;
    const assign = (path = "assign") =>
      post(path, { agent: "dev", role: "development", project: "CORE" });
    const call = async (token) => {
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
    try {
      await use({
        page,
        request,
        key,
        calls,
        click,
        fill,
        nav,
        signIn,
        catalog,
        register,
        assign,
        endpoint,
        call,
      });
      expect(errors).toEqual([]);
    } finally {
      server.closeAllConnections();
      server.close();
      await context.close();
    }
  },
});
