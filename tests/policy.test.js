import test from "node:test";
import assert from "node:assert/strict";
import {
  agentAccess,
  auditRows,
  qualified,
  matches,
  parseValues,
} from "../src/Selur.McpGateway/wwwroot/policy.js";

test("the preview separates global access and counts a repeated tool just once", () => {
  const service = { source: "jira", role: "engineering" };
  const state = {
    assignments: ["CORE", "APP"].map((project) => ({
      agent: "dev",
      role: service.role,
      project,
    })),
    tools: [
      { ...service, tool: "read", parameters: ["project"] },
      { ...service, tool: "time", parameters: [] },
    ],
    grants: [
      { ...service, tool: "read", rules: [] },
      { ...service, tool: "time", rules: [] },
    ],
  };
  const view = agentAccess(state, "dev");
  assert.deepEqual([...view.tools], ["jira__read"]);
  assert.equal(view.bindings.length, 2);
  state.assignments.push({
    agent: "dev",
    role: service.role,
    project: "global",
  });
  assert.deepEqual(
    [...agentAccess(state, "dev").tools],
    ["jira__read", "jira__time"],
  );
  assert.equal(agentAccess(state, "other").tools.size, 0);
});

test("audit sorting preserves server order and separates denied from failed calls", () => {
  const rows = [
    { agent: "dev", tool: "jira__read", outcome: "Denied", milliseconds: 1 },
    { agent: "dev", tool: "jira__read", outcome: "Failed", milliseconds: 900 },
    { agent: "bot", tool: "wiki__read", outcome: "Succeeded", milliseconds: 4 },
  ];
  assert.deepEqual(
    auditRows(rows, () => true, "", "slowest"),
    [rows[1], rows[2], rows[0]],
  );
  assert.deepEqual(
    auditRows(rows, (agent) => agent === "dev", "", "oldest"),
    [rows[1], rows[0]],
  );
  assert.deepEqual(
    auditRows(rows, () => true, "Denied", ""),
    [rows[0]],
  );
  assert.equal(rows[0].outcome, "Denied");
});

test("qualified names and project scope agree with the catalog", () => {
  const policy = { source: "jira", tool: "read", role: "reporting" };
  const tools = [{ ...policy, parameters: ["project"] }];
  assert.equal(qualified(policy), "jira__read");
  assert.ok(matches({ role: "reporting", project: "CORE" }, policy, tools));
  assert.ok(!matches({ role: "reporting", project: "global" }, policy, tools));
  assert.ok(!matches({ role: "other", project: "CORE" }, policy, tools));
});
test("a trailing comma cannot accidentally open a value restriction", () => {
  assert.throws(() => parseValues("Open,"));
  assert.deepEqual(parseValues("Open, Done, Open"), ["Open", "Done"]);
  assert.deepEqual(parseValues("  "), []);
});
