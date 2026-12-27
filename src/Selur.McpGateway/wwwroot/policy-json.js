// Keep the source token when a round trip through Number would change it.
// Raw numeric tokens stay intact through suite editing and JSON.stringify.
export function parsePolicyJson(text) {
  return JSON.parse(text, (_key, value, context) => {
    if (typeof value !== "number") return value;
    if (context?.source === undefined || typeof JSON.rawJSON !== "function")
      throw new Error(
        "Use a browser with lossless JSON support to edit numeric values.",
      );
    return String(value) === context.source
      ? value
      : JSON.rawJSON(context.source);
  });
}
