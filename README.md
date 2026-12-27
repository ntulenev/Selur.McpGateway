# Selur.McpGateway

Selur is a self-hosted .NET 10 gateway for AI agents. It publishes tools from multiple MCP servers at one Streamable HTTP endpoint. An operator connects services, grants tools to roles, assigns roles within projects, and reviews the outcome of each call.

- **Console** — `/`
- **Agent endpoint** — `/mcp`
- **Build version** — `/version`, also visible on the sign-in screen and in the console
- **Liveness** — `/health`

## Start locally

Install the .NET 10 SDK. From the repository root, run these commands in PowerShell 7.

```powershell
dotnet restore src
$env:Operator__Token = [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$env:Operator__Token | Set-Clipboard
dotnet run --project src/Selur.McpGateway --no-restore -- --urls http://127.0.0.1:5080
```

Open [the console](http://127.0.0.1:5080/) and paste the operator token. Clear the clipboard after signing in. The console keeps the token in memory until sign-out or reload. The startup command creates a new operator token each time. For a durable installation, supply a stable random token from your deployment secret store.

The database starts empty. For a self-contained exercise with two synthetic servers, run the [integration tests](docs/experiments.md). No external accounts or keys are required for the tests.

## Connect a client

1. Open **Services** and choose **Connect service**. Enter a permanent source prefix such as `jira`, the full HTTP MCP endpoint, and the service bearer key. Discovery must succeed before Selur saves anything. Use a separate service credential for each integration.
2. Open **Agents** and register a client. Save the agent token immediately. Selur keeps a SHA-256 digest and cannot show the token again. Remove the agent to invalidate its token and delete all of its assignments.
3. Choose **Assign role**. For example, assign `reporting` in project `CORE`. Role and project names are case-sensitive. A role is created by using its name in an assignment or a grant.
4. Open **Access** and choose **Grant tool**. Allow `jira__read` for `reporting`. For a development role, grant read separately and grant `jira__transition` with `status` restricted to `Done`. Every role starts without tools.
5. Copy the MCP URL from the toolbar. Configure the client for Streamable HTTP with the header `Authorization: Bearer <agent-token>`. Keep the operator token and service keys out of client configuration.
6. Revoke a role assignment or remove a tool grant on **Access**. The next call is evaluated against current policy, including calls from an existing client that cached the old list. Review the decision in **Audit log**.

### Example client configuration

For a client supporting a URL and bearer-token environment variable, define `SELUR_AGENT_TOKEN` in the client's environment. The [Codex MCP configuration](https://developers.openai.com/codex/mcp/) supports this TOML entry.

```toml
[mcp_servers.selur]
url = "http://127.0.0.1:5080/mcp"
bearer_token_env_var = "SELUR_AGENT_TOKEN"
```

A tool call from a client using the Jira example would carry this JSON-RPC payload.

```json
{
  "jsonrpc": "2.0",
  "id": 7,
  "method": "tools/call",
  "params": {
    "name": "jira__transition",
    "arguments": { "project": "CORE", "status": "Done" }
  }
}
```

## Access rules

| Condition | Behavior |
| --- | --- |
| New tool or no matching grant | Hidden from discovery. Direct calls are denied locally. |
| Two servers advertise `read` | Each has its own identity, such as `jira__read` and `wiki__read`. |
| Tool declares `project` | Every call needs the exact project string from a matching role assignment, even when the upstream schema marks it optional. |
| Tool has no `project` field | Only an explicit assignment in the reserved project `global` qualifies. Use this only for genuinely unscoped tools. |
| Additional fields | Operators explicitly allow each field. A blank allowed-values list permits any scalar. A nonempty list permits only exact strings. Objects, arrays, nulls and undeclared arguments are denied. |
| Multiple assignments | One assignment and grant must cover the whole request. Permissions on different roles are never combined to authorize individual fields. |
| Tool removed or schema changed on rediscovery | Selur removes the previous grants. The operator must review and approve the new definition. |

The console separates **Rediscover** from **Rotate key**. Both fetch the catalog before committing a change. Failed discovery leaves the previous registration intact. An unchanged schema keeps its grants. Agent tokens are independent of service key rotation. Refresh the catalog after upstream changes.

## Deployment and storage

| Setting | Default | Purpose |
| --- | --- | --- |
| `Operator__Token` | Required | High-entropy printable token of at least 32 characters. |
| `Storage__Path` | `.selur/gateway.db` | SQLite database path, relative to the process working directory unless absolute. |
| `Downstream__Timeout` | `00:00:15` | Timeout for downstream setup and execution, up to one minute. |
| `AllowedHosts` | Loopback hostnames | Set explicitly for the hostname used by operators and clients. |
| `ASPNETCORE_URLS` | Host default | Kestrel listener addresses. Configure a certificate for HTTPS. |

```powershell
dotnet publish src/Selur.McpGateway -c Release -o artifacts/publish
```

Run `dotnet Selur.McpGateway.dll` from the publish directory with an absolute, private storage path outside the web root. Give the service identity access to the database directory and a persistent ASP.NET Core Data Protection key ring. Back up both. Selur encrypts service keys with a separate protection purpose for each source. The key ring's location and protection at rest depend on the host. See [Data Protection defaults](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/default-settings?view=aspnetcore-10.0).

Use loopback for local HTTP. Configure HTTPS for non-loopback connections. If a reverse proxy terminates TLS, secure its hop to Kestrel, preserve the public host and scheme, and restrict direct access. Following the [MCP HTTP transport requirements](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports), Selur rejects mismatched browser origins and separates operator and agent bearer roles. Downstream endpoints accept HTTPS or loopback HTTP without URL credentials, queries or fragments. Redirects and cookie reuse are disabled. Restrict outbound access to trusted services and protect the operator token like an administrative password.

The server stores the agent, recognized tool, decision, outcome, UTC timestamp and duration for each authenticated call. Unrecognized names are recorded as unknown. The console shows the newest 200 entries. Plan retention for the underlying database. Keep request-body and authorization-header logging disabled on surrounding infrastructure.

## Scope of this release

This MVP targets a single self-hosted instance, manually provisioned bearer credentials, trusted MCP servers and flat scalar arguments. It forwards text results, with structured JSON rendered as text when no text block exists. It suppresses downstream error bodies and detects literal service-key echoes. It does not interpret project identifiers embedded in arbitrary queries or nested values. Only grant tools whose own project semantics match the gateway policy. Calls already dispatched may finish after a revocation.

General response filtering, approvals, temporary grants, quotas and OpenAPI conversion are future work. The service has no built-in OAuth authorization server, distributed policy cache or audit retention job.

## Development

See [architecture and build rules](docs/architecture.md) and [experiments and outcomes](docs/experiments.md).

```powershell
dotnet restore src
dotnet build src --no-restore
dotnet test src -c Release --no-restore
dotnet format src/Selur.McpGateway.slnx --verify-no-changes --no-restore
./build/Verify-Rules.ps1
npm ci
npm test
npx playwright install chromium
dotnet publish src/Selur.McpGateway -c Release -o artifacts/publish
npm run test:e2e
```

Node.js is needed only for browser tooling and JavaScript tests. The app serves native ES modules. The browser test starts the published app on loopback port 52739 with temporary credentials and an isolated database.

## License

[MIT](LICENSE)
