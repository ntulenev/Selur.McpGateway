using Selur.McpGateway.Hosting;

await Composition.RunAsync(
    "Read the project's open release blockers.",
    "CORE-42 blocks release. Its integration test is failing.");
