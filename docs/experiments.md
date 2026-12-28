# Experiments and outcomes · Selur v0.1.0

These measurements describe the original v0.1.0 experiment. Use the
[current pilot instructions](pilot.md#repeat-the-checks) to test a new build.
The commands below exercise the fixtures in your checkout.

## Question

Can reporting and development clients share one MCP endpoint while keeping service credentials separate, hiding unapproved tools and enforcing project and argument restrictions before any downstream HTTP request?

## Setup

The xUnit fixture starts Selur and two synthetic MCP servers on ephemeral Kestrel loopback ports. Both servers use the official C# SDK and distinct random bearer credentials. The client also uses the SDK. No live Jira project or external user data is involved.

Jira and Wiki both advertise `read`. Jira additionally advertises `transition`, which updates a synthetic task's status. The tests assign roles in `CORE`. The two servers increment counters in HTTP middleware before authentication and MCP dispatch, so even a handshake on a denied call would fail the check.

## Permission matrix

| Action | Reporting | Development | After revoking development |
| --- | --- | --- | --- |
| Discover `jira__read` | Listed | Listed | Hidden |
| Discover `wiki__read` | Listed | Listed | Hidden |
| Discover `jira__transition` | Hidden | Listed | Hidden |
| Change `CORE` to `Done` | Denied | Allowed | Denied |
| Change `OTHER` to `Done` | No grant | Denied | No grant |
| Change `CORE` to `Closed` | No grant | Denied | No grant |

The reporting client read both services successfully. The development client changed Jira from `Open` to `Done`. Direct use of the hidden name, a substituted project, an unapproved target status and the first call after revocation each produced **zero additional requests to both services**. The client remained connected during revocation. An unrecognized tool and a nested project payload were also denied locally.

## Credential and failure checks

- An invalid replacement key failed verification and the previous key remained usable. After a successful rotation, the original agent session continued to read the service.
- A simulated service returned its key as a success result and as an error. Selur withheld the success text and returned a generic error for the failed tool.
- The tests searched console API responses, captured gateway log messages, SQLite files and the audit history for generated credentials and a synthetic request marker. No tested secret or marker was present. This checks literal values in these fixtures. It does not prove that arbitrary upstream content is safe.
- Restarting the host preserved policy, audit history, token verification and access to the rotated credential. Removing an account invalidated its token. A changed input schema revoked its prior grants.
- An offline server and an exchange beyond the test deadline produced audited failures. The tests distinguish a permitted call that failed from a policy denial.
- The browser test started the published app, checked the version before and after authentication, registered a client, connected a synthetic service, granted a restricted tool, invoked it, revoked the assignment and checked both audit outcomes. It also checked the narrow-screen view.

## Read latency

Measured on 2026-12-27 on Windows, .NET SDK 10.0.404, Release configuration and local SQLite. The measurement ran separately from the other tests. No network outside the host was involved.

| Metric | p95 |
| --- | ---: |
| Direct SDK call | 3.163 ms |
| SDK call through Selur | 13.879 ms |
| Per-pair gateway overhead | 11.864 ms |

After 20 warm-up pairs the harness collected 200 serial pairs, alternating which path ran first. Both inbound clients stayed open. Each gateway call included a policy read, key resolution, an isolated downstream SDK session over pooled HTTP connections, dispatch and a durable audit write. Each distribution uses nearest-rank p95. The overhead distribution contains each gateway duration minus its paired direct duration. Its p95 is calculated independently of the two latency percentiles.

This is a local baseline. It does not predict production throughput, concurrent behavior or WAN latency.

## Reproduce

```powershell
dotnet test src -c Release
dotnet test src/Gateway.Integration.Tests -c Release --no-build --filter Category=Measurement --logger "console;verbosity=detailed"
npm ci
npm test
npx playwright install chromium
dotnet publish src/Selur.McpGateway -c Release -o artifacts/publish
npm run test:e2e
```

The [gateway integration tests](../src/Gateway.Integration.Tests/GatewayTests.cs), [credential checks](../src/Gateway.Integration.Tests/CredentialTests.cs), [measurement harness](../src/Gateway.Integration.Tests/LatencyTests.cs) and [browser test](../tests/e2e/console.spec.js) contain the assertions and fixtures.
