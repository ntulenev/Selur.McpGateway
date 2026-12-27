using Selur.McpGateway.Hosting;

var app = Composition.Build(args);
await app.RunAsync();
