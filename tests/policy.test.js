import test from "node:test";
import assert from "node:assert/strict";
import {
  qualified,
  matches,
  parseValues,
} from "../src/Selur.McpGateway/wwwroot/policy.js";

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
