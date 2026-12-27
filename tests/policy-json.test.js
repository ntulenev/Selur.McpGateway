import test from "node:test";
import assert from "node:assert/strict";
import { parsePolicyJson } from "../src/Selur.McpGateway/wwwroot/policy-json.js";

test("policy arguments and saved cases preserve exact JSON number tokens", () => {
  for (const token of [
    "1.0000000000000001",
    "9007199254740993",
    "1.0",
    "-0",
    "0.001",
    "1e-40",
    "1e500",
  ]) {
    const text = '{"cases":[{"arguments":{"amount":' + token + "}}]}";
    assert.equal(JSON.stringify(parsePolicyJson(text)), text);
  }
  assert.throws(() => parsePolicyJson('{"amount":NaN}'));
  assert.deepEqual(parsePolicyJson('{"version":3,"value":"12.34"}'), {
    version: 3,
    value: "12.34",
  });
});
