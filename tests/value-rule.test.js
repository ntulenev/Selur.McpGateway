import { test } from "node:test";
import assert from "node:assert/strict";
import { exactValues } from "../src/Selur.McpGateway/wwwroot/value-rule.js";

test("exact strings are lossless and unrestricted access requires a separate choice", () => {
  const values = ["a,b", " ", "  padded  ", "line\nbreak", 'a"b'];
  assert.deepEqual(exactValues(JSON.stringify(values)), values);
  for (const invalid of ["", "[]", '[""]', "[null]", "[1]", "Done", "{}"])
    assert.throws(() => exactValues(invalid));
});
