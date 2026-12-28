import test from "node:test";
import assert from "node:assert/strict";
import {
  parsePolicyJson,
  previewBody,
} from "../src/Selur.McpGateway/wwwroot/policy-json.js";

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

test("preview transport preserves repeated keys and raw numbers for the strict server reader", () => {
  const sample = (text) =>
    previewBody({ agent: "reports", tool: "jira__read", arguments: text });
  const args = '{"n":9007199254740993,"status":"Open","\\u0073tatus":"Done"}';
  const encoded = new TextDecoder().decode(sample(args));
  assert.equal(
    encoded,
    '{"agent":"reports","tool":"jira__read","arguments":' + args + "}",
  );
  for (const invalid of ["null", "[]", "false", "{},{}", "{} trailing"]) {
    assert.throws(() => sample(invalid));
  }
});
