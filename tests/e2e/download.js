import { test, expect } from "@playwright/test";

// Browser download completion can lag the event even for a small local Blob.
export async function downloadJson(page, button, filename) {
  const started = performance.now();
  const timings = {};
  const mark = (phase) => {
    timings[phase] = Math.round(performance.now() - started);
  };
  try {
    const pending = page
      .waitForEvent("download", { timeout: 15000 })
      .then((file) => {
        mark("downloadEventMs");
        return file;
      });
    const [download] = await Promise.all([
      pending,
      page.getByRole("button", { name: button, exact: true }).click(),
    ]);
    mark("clickAndEventMs");
    expect(download.suggestedFilename()).toBe(filename);
    return await test.step(
      "Read the downloaded JSON",
      async () => {
        const stream = await download.createReadStream();
        mark("streamOpenedMs");
        const chunks = [];
        for await (const chunk of stream) chunks.push(chunk);
        mark("streamFinishedMs");
        return Buffer.concat(chunks);
      },
      { timeout: 150000 },
    );
  } finally {
    await test.info().attach("export-timings.json", {
      contentType: "application/json",
      body: JSON.stringify(timings),
    });
  }
}
