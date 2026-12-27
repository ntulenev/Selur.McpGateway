// Run from the repository root after publishing both binaries. Only synthetic loopback traffic.
import { strict as assert } from "node:assert";
import { once } from "node:events";
import { createServer } from "node:http";
import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { mkdtemp, mkdir, cp, rm, realpath } from "node:fs/promises";
import { join, resolve, dirname } from "node:path";
import { tmpdir } from "node:os";
import { setTimeout as sleep } from "node:timers/promises";

const parent = await realpath(tmpdir());
const base = await mkdtemp(join(parent, "selur-pilot-"));
const operator = randomUUID(),
  key = randomUUID();
let port,
  app,
  bearer,
  calls = 0;
const service = createServer(async (req, res) => {
  if (req.headers.authorization !== "Bearer " + key) {
    res.writeHead(401).end();
    return;
  }
  let text = "";
  for await (const part of req) text += part;
  const { method, params, id } = JSON.parse(text);
  if (id == null) {
    res.writeHead(202).end();
    return;
  }
  let result;
  if (method === "initialize")
    result = {
      protocolVersion: "2025-11-25",
      capabilities: { tools: {} },
      serverInfo: { name: "synthetic", version: "1.0.0" },
    };
  if (method === "tools/list")
    result = {
      tools: ["read", "write"].map((name) => ({
        name,
        description: name,
        inputSchema: {
          type: "object",
          properties: { project: { type: "string" } },
          required: ["project"],
        },
      })),
    };
  if (method === "tools/call") {
    calls++;
    result = {
      content: [
        { type: "text", text: params.name + " " + params.arguments.project },
      ],
    };
  }
  res.writeHead(200, { "content-type": "application/json" }).end(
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
await new Promise((r) => service.listen(0, "127.0.0.1", r));
const url = () => "http://127.0.0.1:" + port;
async function start(build, folder) {
  const storage = join(base, folder);
  await mkdir(storage, { recursive: true });
  app = spawn(
    "dotnet",
    [resolve(build, "Selur.McpGateway.dll"), "--urls=http://127.0.0.1:0"],
    {
      cwd: base,
      windowsHide: true,
      env: {
        ...process.env,
        Operator__Token: operator,
        Operator__BootstrapEnabled: "true",
        Storage__Path: join(storage, "test.db"),
        Logging__LogLevel__Default: "Warning",
        "Logging__LogLevel__Microsoft.Hosting.Lifetime": "Information",
      },
    },
  );
  let logs = "";
  app.stdout.on("data", (s) => (logs += s));
  app.stderr.on("data", (s) => (logs += s));
  for (let i = 0; i < 200; i++) {
    const match = logs.match(/Now listening on: http:\/\/127.0.0.1:(\d+)/);
    if (match) {
      port = match[1];
      return;
    }
    if (app.exitCode != null) break;
    await sleep(100);
  }
  throw Error(
    "Pilot host failed to start. Check the build paths and environment.",
  );
}
async function stop() {
  if (app && app.exitCode == null && app.signalCode == null) {
    const closed = once(app, "exit");
    app.kill();
    await closed;
  }
}
async function admin(path, data) {
  const response = await fetch(url() + "/api/" + path, {
    method: data ? "POST" : "GET",
    headers: {
      authorization: "Bearer " + operator,
      "content-type": "application/json",
    },
    body: JSON.stringify(data),
  });
  assert.equal(response.ok, true, path + " HTTP " + response.status);
  return response.status === 204 ? null : response.json();
}
async function invoke(name = "read") {
  const response = await fetch(url() + "/mcp", {
    method: "POST",
    headers: {
      authorization: "Bearer " + bearer,
      accept: "application/json, text/event-stream",
      "content-type": "application/json",
      "mcp-protocol-version": "2025-11-25",
    },
    body: JSON.stringify({
      jsonrpc: "2.0",
      id: 1,
      method: "tools/call",
      params: { name: "jira__" + name, arguments: { project: "CORE" } },
    }),
  });
  assert.equal(response.status, 200);
  const text = await response.text();
  assert.ok(
    text.includes(name + " CORE") && !text.includes(key),
    "Unexpected upstream response",
  );
}
const bind = { agent: "pilot", project: "CORE", role: "development" };
const baselineVersion = process.argv[2] ?? "v0.2.1";
assert.match(baselineVersion, /^v(0\.(2\.1|9\.0)|1\.\d+\.\d+)$/);
const old =
    baselineVersion === "v0.2.1"
      ? "artifacts/pilot/legacy"
      : baselineVersion === "v0.9.0"
        ? "artifacts/pilot/v090"
        : "artifacts/pilot/" + baselineVersion,
  current = "artifacts/publish";
async function check() {
  const state = await admin("state");
  assert.equal(state.grants.length, 2);
  assert.equal(state.assignments.length, 1);
  assert.ok((await admin("audit")).length);
  await invoke();
}
try {
  await start(old, "original");
  assert.equal(await (await fetch(url() + "/version")).text(), baselineVersion);
  bearer = (await admin("agents", { agent: "pilot" })).token;
  await admin("services", {
    source: "jira",
    endpoint: "http://127.0.0.1:" + service.address().port + "/mcp",
    key,
  });
  await admin("assign", bind);
  for (const tool of ["read", "write"])
    await admin("grant", { source: "jira", tool, role: bind.role, rules: [] });
  await invoke();
  await stop();
  const restore = performance.now();
  await cp(join(base, "original"), join(base, "upgrade"), { recursive: true });
  await start(current, "upgrade");
  await check();
  console.log(
    "Upgrade and authenticated read ms",
    Math.round(performance.now() - restore),
  );
  const previousEntries = (await admin("audit")).length;
  const startTime = performance.now();
  const samples = [];
  const baseline = calls;
  await Promise.all(
    Array.from({ length: 4 }, async (_, worker) => {
      for (let i = 0; i < 25; i++) {
        const t = performance.now();
        await invoke((worker + i) % 2 ? "read" : "write");
        samples.push(performance.now() - t);
      }
    }),
  );
  assert.equal(calls - baseline, 100);
  const history = await admin("audit");
  assert.equal(history.length, previousEntries + samples.length);
  assert.equal(
    new Set(history.map((entry) => entry.correlation)).size,
    history.length,
  );
  assert.ok(history.every((entry) => entry.outcome === "Succeeded"));
  console.log(
    "100 calls, 4 workers, 0 errors. Duration ms",
    Math.round(performance.now() - startTime),
    "p95 ms",
    samples.sort((a, b) => a - b)[94].toFixed(2),
  );
  const report = await admin("access-review?days=1");
  const legacy =
    baselineVersion.startsWith("v0.") ||
    Number(baselineVersion.split(".")[1]) < 6;
  assert.equal(report.complete, false);
  assert.equal(report.hasUnattributed, legacy);
  const hits = (target) =>
    report.entries.find((row) => row.target === target).usage.count;
  const attributed = history.length - (legacy ? 1 : 0);
  assert.equal(hits("pilot/development/CORE"), attributed);
  assert.equal(hits("development/jira__write"), 50);
  assert.equal(hits("development/jira__read"), attributed - 50);
  console.log(
    "Access report verified",
    attributed,
    "attributed dispatches after",
    baselineVersion,
  );
  if (process.env.SELUR_CLIENT_PROBE === "1") {
    const { probe } = await import("./client-probe.mjs");
    const agentPath = "agents/" + bind.agent;
    const replacement = await admin(agentPath + "/handover", {
      until: new Date(Date.now() + 3600000).toISOString(),
    });
    await invoke();
    await probe({
      url: url() + "/mcp",
      bearer: replacement.token,
      base,
      admin,
      bind,
      calls: () => calls,
    });
    const pair = await admin(agentPath + "/credentials");
    assert.ok(pair.currentUsed && pair.previousUsed);
    await admin(agentPath + "/handover/" + pair.current + "/finish", {});
    const retired = await fetch(url() + "/mcp", {
      method: "POST",
      headers: { authorization: "Bearer " + bearer },
    });
    assert.equal(retired.status, 401);
    console.log(
      "Replacement used by both clients. Retired credential rejected.",
    );
  }
  await stop();
  const rollback = performance.now();
  await cp(join(base, "original"), join(base, "rollback"), { recursive: true });
  await start(old, "rollback");
  await check();
  console.log(
    "Rollback and authenticated read ms",
    Math.round(performance.now() - rollback),
  );
} finally {
  await stop();
  service.closeAllConnections();
  service.close();
  if (
    dirname(await realpath(base)) === parent &&
    (await realpath(base)) === base
  )
    await rm(base, {
      recursive: true,
      force: true,
      // Windows can still hold the isolated client directory after the last handle closes.
      maxRetries: 10,
      retryDelay: 250,
    });
}
