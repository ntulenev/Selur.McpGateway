import { defineConfig } from "@playwright/test";
import { randomUUID } from "node:crypto";
import { resolve } from "node:path";

const baseURL = "http://127.0.0.1:52739";
process.env.SELUR_TEST_TOKEN ??= randomUUID();
export default defineConfig({
  testDir: "./tests/e2e",
  workers: 1,
  use: { baseURL, browserName: "chromium" },
  webServer: {
    command: "dotnet Selur.McpGateway.dll",
    cwd: resolve("artifacts/publish"),
    env: {
      ASPNETCORE_URLS: baseURL,
      Operator__Token: process.env.SELUR_TEST_TOKEN,
      Storage__Path: resolve("test-results", randomUUID() + ".db"),
    },
    url: baseURL + "/health",
    reuseExistingServer: false,
  },
});
