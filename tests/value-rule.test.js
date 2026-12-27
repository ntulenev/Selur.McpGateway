import { test } from "node:test";
import assert from "node:assert/strict";
import { restrictions } from "../src/Selur.McpGateway/wwwroot/policy.js";
import { exactValues } from "../src/Selur.McpGateway/wwwroot/value-rule.js";

test("exact strings are lossless and unrestricted access requires a separate choice", () => {
  const values = ["a,b", " ", "  padded  ", "line\nbreak", 'a"b'];
  assert.deepEqual(exactValues(JSON.stringify(values)), values);
  for (const invalid of ["", "[]", '[""]', "[null]", "[1]", "Done", "{}"])
    assert.throws(() => exactValues(invalid));
});

test("summaries distinguish exact values from alternatives and unrestricted access", () => {
  const format = (values) =>
    restrictions({ rules: [{ name: "status", values }] });
  assert.equal(format(["Open or Done"]), 'status = ["Open or Done"]');
  assert.equal(format(["Open", "Done"]), 'status = ["Open","Done"]');
  assert.notEqual(format(["any scalar"]), format([]));
  assert.deepEqual(exactValues('["Done","Done","done"," "]'), [
    "Done",
    "done",
    " ",
  ]);
});
