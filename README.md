# <img src="src/Selur.McpGateway/wwwroot/mark.svg" width="44" alt=""> Selur.McpGateway

Selur is a self-hosted .NET 10 gateway for AI agents. It publishes tools from multiple MCP servers and selected OpenAPI operations at one Streamable HTTP endpoint. An operator connects services, grants tools to roles, assigns roles within projects, and reviews the outcome of each call.

- **Console** — `/`
- **Agent endpoint** — `/mcp`
- **Build version** — `/version`, also visible on the sign-in screen and in the console
- **Liveness** — `/health`
- **Readiness** — `/ready` reads the local registry without contacting upstream services.

[Current release](docs/releases-1.x.md#11516--catalog-comparison-and-grant-validation) · [Try the agent demo](#try-the-agent-demo) · [Start locally](#start-locally) · [Connect a client](#connect-a-client) · [Request flow](#how-selur-handles-requests) · [Access rules](#access-rules) · [Deployment](#deployment-and-storage) · [Compatibility](docs/compatibility.md) · [1.x release notes](docs/releases-1.x.md) · [Feature roadmap](docs/roadmap-after-1.15.md)

## Try the agent demo

**Can CORE ship?** The [release agent](src/Demo/ReleaseAgent) asks for open blockers and the next release window. Both servers publish a tool called `read`. The agent discovers two qualified names through a single Selur connection.

[**Follow the demo in the backoffice**](docs/demo.md) to connect both MCP servers, authorize the agent for `CORE` and trace successful and denied calls. The walkthrough includes screenshots of the setup, agent output, server logs and Selur audit timelines.

```mermaid
flowchart LR
    accTitle: ReleaseAgent checks whether CORE can ship
    accDescr: The agent uses offline replies or the OpenAI Responses API and calls both MCP servers through Selur.
    Model("Offline replay or<br/>OpenAI Responses API") <--> Agent["ReleaseAgent"]
    Agent --> Gateway[["Selur /mcp"]]
    Gateway -->|issues__read| Issues["Issues /mcp<br/>CORE-42 blocks release"]
    Gateway -->|releases__read| Releases["Releases /mcp<br/>14 May, 16:00 UTC"]
```

From the repository root, use the .NET 10 SDK and PowerShell 7.4 or newer. The first build may download packages. The default run uses scripted model replies and real local MCP traffic. It requires no API key, Codex installation or Selkie checkout.

```powershell
./demo/Start-Demo.ps1
```

For a live report, set `OPENAI_API_KEY` in the current shell and opt in with `-Live`. The agent makes up to three billable [Responses API requests](https://developers.openai.com/api/docs/guides/function-calling) with `store: false`. OpenAI receives the synthetic question, function definitions and tool results. The local MCP endpoints and bearer credentials stay on your machine.

```powershell
# Skip this line if your key is already set.
$env:OPENAI_API_KEY = Read-Host 'OpenAI API key' -MaskInput
./demo/Start-Demo.ps1 -Live -Model gpt-4.1-mini
```

The [runner](demo/Start-Demo.ps1) launches [Issues](src/Demo/Issues), [Releases](src/Demo/Releases) and a private Selur instance on random loopback ports. The [setup script](demo/Initialize-Selur.ps1) registers each service with a separate key, grants both reads to `reporting` and assigns that role to `reporter` for `CORE`. Only the agent's scoped token and Selur endpoint are needed for MCP.

Add `-Inspect` to pause after the report. Use the temporary operator token printed to your private terminal to inspect **Services**, **Access** and **Audit log** in the backoffice. Press Enter to continue without changing the policy.

The offline run ends with these lines.

```text
Hold the 14 May 16:00 UTC release until CORE-42 is resolved.
Denied issues__read in OTHER.
Denied releases__read in CORE.
Verified two successful reads, two denials and zero upstream requests for denied calls.
```

The final checks try another project, revoke the assignment and retry a previously discovered name. The runner checks Selur's audit records and both servers' request counters, then stops the processes and deletes the temporary database and key ring. Build outputs remain available for `-NoBuild`. The [pilot guide](docs/pilot.md) covers the test boundaries and upgrade checks.

## Backoffice

Open `/` and sign in with the operator token. The examples below use synthetic data. Select a screenshot to open it at full size.

**Agents** lets you register clients, issue a token once, assign roles by project and remove accounts. Choose **Manage** to suspend or resume an account, replace a token or remove the account. For a planned rotation, **Manage → Credentials** issues a replacement and tracks the last authentication with each credential for up to 24 hours. Finish early or cancel before the deadline. Immediate rotation retires both credentials and preserves suspension and assignments. Search by agent, role or project, or choose **No tools** to find clients that have no effective grants. Select the tool count to inspect an agent's access. When an assignment or grant expires, the counts, filters and open inspector update automatically.

[![Agents with project assignments, distinct tool counts and account actions](docs/backoffice/agents.png)](docs/backoffice/agents.png)

| Screen | What you can manage |
| --- | --- |
| [![Effective access for release-bot in APP and CORE](docs/backoffice/effective-access.png)](docs/backoffice/effective-access.png) | **Effective access** shows which tools each role grants in each project and which argument values are allowed. For example, `release-bot` can change issue status in `APP` but can only read issues in `CORE`. [View the mobile layout](docs/backoffice/mobile-preview.png). |
| [![Connected services and tool catalog with a closed publishing tool](docs/backoffice/services.png)](docs/backoffice/services.png) | **Services** lets you connect MCP servers, refresh their catalogs and rotate service keys. **Monitor** schedules [optional comparisons](#schedule-catalog-checks). **Rediscover** shows affected roles and policy tests and checks the catalog again before applying changes. Administrators can [import an OpenAPI operation](#import-an-openapi-operation) and preview affected grants. Filter by source or search descriptions and roles. A tool marked **Closed** has no grants. Select **Grant access** to approve it for a role. |
| [![Development assignments and grants with permitted input values](docs/backoffice/access.png)](docs/backoffice/access.png) | **Access** lets you assign or revoke roles and edit or remove tool grants. Filter by role to review affected agents alongside their permissions. Save synthetic examples under **Policy tests**. Use **Review access** to inspect observed use and stage withdrawals or earlier expiry. **Stage changes** compares drafts against live policy. Test a sample to see whether each policy allows the call, denies it or requires review. Required tests apply to drafts and reversals. Immediate edits check the revision you opened. If another operator changed the policy, compare your unsaved inputs with the latest settings before reopening the editor. |
| [![Peer review of a submitted permission](docs/backoffice/change-requests.png)](docs/backoffice/change-requests.png) | **Change requests** shows the submitted edits, affected projects, policy tests and approval deadline. Review the live comparison before publishing. |
| [![Inspecting a broadened grant](docs/backoffice/role-comparison.png)](docs/backoffice/role-comparison.png) | **Role comparison** shows what changed since a role was pinned. Select individual corrections or record an exception with a review deadline. |
| [![Standing access with dispatch counts and coverage](docs/backoffice/standing-access.png)](docs/backoffice/standing-access.png) | **Review access** shows which assignment and grant versions authorized calls, when they were last used and where history is incomplete. Filter by agent, role, project or tool. Selected rows remain visible as you refine the search. |
| [![Audit log showing permitted calls, denials, failures and durations](docs/backoffice/audit.png)](docs/backoffice/audit.png) | **Audit log** opens on the newest 200 calls. Use **Full history** to search older pages and export redacted JSON. Search by agent or tool, filter by outcome, or sort by duration. **Denied** means Selur blocked the call locally. **Unresolved** lists calls that need investigation. Open a timeline to see the recorded decision, policy revision, matched role and reservation outcome. Test current access or record a finding without repeating the call. |
| [![Named operators and changes](docs/backoffice/operators.png)](docs/backoffice/operators.png) | **Operators** lets administrators issue credentials, revoke access and see who changed a policy. Expand a published access review to inspect the selected versions, usage and alternative roles. |
| [![Sensitive operations awaiting a decision](docs/backoffice/approvals.png)](docs/backoffice/approvals.png) | **Approvals** shows waiting requests and those due within two minutes. Reviewers and administrators can check a reference and record a reason for approval or rejection. |
| [![Service failures and response times](docs/backoffice/metrics.png)](docs/backoffice/metrics.png) | **Metrics** compares dispatch counts, failure rates and average latency by service. It also shows [notification delivery](#operator-notifications) and exhausted retries. |

Press `/` to focus the current search field. **Reset** clears the current view's filters. Searches and filters survive navigation and **Refresh** until you sign out or reload the page.

## Start locally

Install the .NET 10 SDK. From the repository root, run these commands in PowerShell 7.

```powershell
dotnet restore src
$env:Operator__Token = [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$env:Operator__Token | Set-Clipboard
dotnet run --project src/Selur.McpGateway --no-restore -- --urls http://127.0.0.1:5080
```

Open [the console](http://127.0.0.1:5080/) and paste the operator token. Clear the clipboard after signing in. The console keeps the token in memory until sign-out or reload. The startup command creates a new operator token each time. For a durable installation, supply a stable random token from your deployment secret store.

The database starts empty. To try two synthetic servers without external accounts or keys,
run the [offline demo](#try-the-agent-demo). It uses a separate temporary database.

### Review and reuse a policy

1. **Operators → Policy history** links retained edits to their authors. Select individual edits
   to compare a reversal against today's policy. An unrelated later grant stays in place.
   History shows the recorded output fields. Reversing an approval change preserves the current
   fields. Edit output settings separately to change them.
2. **Access → Proposals** lets a named administrator reopen saved work after restart, compare
   versions and resolve conflicts. Choose **Submit for review** to share a version. A different
   named administrator can request changes, decline or publish it in **Change requests**.
3. **Access → Role templates** exports selected MCP grants. Inspect the JSON before sharing
   it. Selur checks the original file for duplicate properties before you map sources.
   Review the affected members and tests before publishing. See the
   [synthetic file](docs/examples/reporting-role.json).
4. **Access → Role comparison** pins a role and compares it with a named baseline.
   Record a temporary exception or stage selected compatible corrections. Removed grants
   require a separate manual decision.

## Named operators

Use **Operators** to issue a personal bearer credential. Copy it when it appears. Selur shows it only once. Administrators manage the gateway.
Reviewers can inspect records and decide tool-call approvals. Only named administrators can
share and sign off on policy proposals. Direct changes remain available to administrators. ReadOnly operators can inspect records. Revocation applies
on the next request. The change log identifies the operator, action and target for each directory revision. Monitoring schedules and saved tests have separate lifecycles.

Migrate from the shared bootstrap token by creating an administrator and testing that login in another
browser. Then set `Operator__BootstrapEnabled=false`, remove `Operator__Token` and restart. For recovery,
restrict access to loopback, enable bootstrap with a new random token, issue a replacement administrator
and disable bootstrap again. Keep the token out of command history.

## Connect a client

1. Open **Services** and choose **Connect service**. Enter a permanent source prefix such as `jira`, the full HTTP MCP endpoint, and the service bearer key. Discovery must succeed before Selur saves anything. Use a separate service credential for each integration.
2. Open **Agents** and register a client. The token appears as soon as issuance succeeds. Save it before selecting **Done**, even if the account list fails to refresh. Use **Refresh** to retry the page after copying the token. Back and Forward within the console wait until you dismiss the token dialog. Selur keeps a SHA-256 digest and cannot show the token again. Use **Manage** to rotate or suspend the token. Removing the agent also deletes its assignments.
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

## How Selur handles requests

### Service registration and tool discovery

Selur contacts the MCP server when an operator connects or refreshes a service. When an
agent asks for tools, Selur filters the saved catalog locally. In this example, Jira
publishes `read` and the agent sees `jira__read`.

```mermaid
sequenceDiagram
    accTitle: Service registration and tool discovery
    accDescr: Selur discovers two Jira tools during registration. The agent's role grants access to one of them.
    participant Agent
    participant Admin as Backoffice
    participant Selur
    participant Jira as Jira MCP
    Admin->>Selur: Connect jira with service key
    Selur->>Jira: tools/list
    Jira-->>Selur: read, transition
    Selur->>Selur: Save catalog and protected key
    Admin->>Selur: Grant jira__read to reporting
    Admin->>Selur: Assign reporting in CORE
    Agent->>Selur: tools/list with agent token
    Selur->>Selur: Filter by effective grants
    Selur-->>Agent: jira__read
```

### Tool calls and denials

A cached tool name can outlive a grant. Selur checks each call against the current
policy. If the agent above asks for `OTHER`, the denial appears in the audit log
and Jira receives no request. A read in `CORE` can proceed under the same grant.

```mermaid
sequenceDiagram
    accTitle: A denied read and a successful read
    accDescr: Selur records a denial locally for OTHER. For CORE it reserves the call, invokes Jira and records the outcome.
    participant Agent
    participant Selur
    participant DB as SQLite
    participant Jira as Jira MCP
    Agent->>Selur: tools/call jira__read
    Selur->>DB: Read current policy
    DB-->>Selur: Catalog, assignments and grants
    alt OTHER is outside the assignment
        Selur->>DB: Record denial
        Selur-->>Agent: Access denied
    else CORE is in scope
        Selur->>DB: Recheck policy, expiry and limits
        DB-->>Selur: Pending call committed
        Selur->>Jira: tools/call read for CORE
        Jira-->>Selur: Tool result
        Selur->>Selur: Apply output controls
        Selur->>DB: Record outcome and duration
        Selur-->>Agent: Permitted result
    end
```

The successful path assumes capacity is available and the tool needs no review.
See [human approval](#human-approval) for a call that needs a decision before dispatch
and [gateway architecture](docs/architecture.md#how-a-call-reaches-a-service) for transaction boundaries.

## Import an OpenAPI operation

In **Services → Import OpenAPI**, upload the [synthetic tracker definition](docs/examples/tracker.json).
Choose the source `tracker`, the trusted API origin, an independent bearer credential and the
`summary` operation. Confirm the project path parameter and select only `project` and `openCount`.
Preview and import. The tool starts closed. Grant `tracker__summary` to reporting in `CORE` and use
**Test access** with `{"project":"CORE"}` before connecting an agent.

One imported source binds one operation. Use **Reimport** to review changes and affected grants.
REST keys are used on dispatch. Import and rotation make no verification request to the destination.
Check the [release notes](docs/releases-1.x.md) for the supported subset and operating limits.

For writes, use only a [verified status transition](docs/examples/transition.json). The destination
must enforce idempotency keys and return the effect of an earlier request through an independent
lookup. Grant specific target values. Every write needs human approval. After a lost reply, use
**Audit log → Unresolved → Check destination** before recording a finding. See the
[write profile and recovery limits](docs/releases-1.x.md#140--approved-status-transitions).

## Access rules

| Condition | Behavior |
| --- | --- |
| New tool or no matching grant | Hidden from discovery. Direct calls are denied locally. |
| Two servers advertise `read` | Each has its own identity, such as `jira__read` and `wiki__read`. |
| Tool declares `project` | Every call needs the exact project string from a matching role assignment, even when the upstream schema marks it optional. |
| Tool has no `project` field | Only an explicit assignment in the reserved project `global` qualifies. Use this only for genuinely unscoped tools. |
| Additional fields | Operators explicitly allow each field. Select **Allow any scalar** explicitly to permit unrestricted values. Enter exact strings as a JSON array, for example `["Open", "Waiting, pending"]`. A nonempty list permits only exact strings. Objects, arrays, nulls and undeclared arguments are denied. |
| Multiple assignments | One assignment and grant must cover the whole request. Permissions on different roles are never combined to authorize individual fields. |
| Tool removed or schema changed on rediscovery | Selur removes the previous grants. The operator must review and approve the new definition. |

Use **Services → Manage** to suspend, resume or permanently remove a service. Removal also deletes the
credential, definitions and grants. **Rediscover** previews catalog changes and affected roles. Applying
fetches the catalog again and records the last successful discovery time.
If the definitions are identical, applying the result keeps the directory revision,
approvals and drafts intact. The same applies to importing an unchanged OpenAPI
mapping. Changing only the order of properties in a JSON object preserves the
published schema. Selur compares array order and constraint values. A description
change keeps the grants and advances the revision. Rotating a service key still
advances the revision. Resume a suspended service before using **Rediscover**.

For MCP services, the console separates **Rediscover** from **Rotate key**. Both fetch the catalog before committing a change. Failed discovery leaves the previous registration intact. An unchanged schema keeps its grants. Agent tokens are independent of service key rotation. Refresh the catalog after upstream changes.

### Schedule catalog checks

Open **Services → Monitor** for an MCP service. Enter 5–1440 minutes, or 0 to turn checks
off. A check compares the remote catalog with the registered version. It does not publish
changes or call a tool. Use **Rediscover** to review and apply differences.

If another administrator changes the interval while the form is open, close it and reopen
**Monitor** before saving. If the directory changed, refresh **Services** first.
[API clients](docs/compatibility.md#concurrent-edits) can send the same preconditions.

### Temporary permissions and preview

Review exact grant values as JSON arrays. `["Open or Done"]` allows one literal.
`["Open", "Done"]` allows two choices. **Any scalar** means that the rule accepts
every value permitted by the tool schema. Duplicate choices count once.

Exact values must be strings that satisfy the field's enum and length constraints.
For integer, number and Boolean fields, explicitly select **Allow any scalar** or
leave the optional field disabled. The tool schema still limits allowed values.
If an older grant is marked **Needs review**, a required field cannot match any
stored choice. Selur excludes that grant from effective access. Review the intended
scope under **Access** before editing or removing it.

Roles and tool grants accept independent UTC deadlines with millisecond precision.
Selur rejects deadlines with finer precision. At the deadline the permission expires, even in a
connected session. Use **Access → Test access** to check an agent, tool and JSON arguments against the current
rules without dispatch. The result shows **Allow**, **Deny** or **Require review**.
For a matching grant it names the role and project. A simulation neither grants an approval
nor reserves capacity. The catalog flags unsupported schemas. Supported scalar constraints include exact type,
enumerated values, numeric bounds and string length. Unsupported constraints keep a tool closed.

**Test access** and **Test sample** send the original JSON arguments to Selur. Duplicate
properties are rejected. Editing the agent, tool or arguments clears the previous result
and error. Run the check again for the new inputs. For example, after a successful check
for `CORE`, change the project to one outside the agent's assignments and confirm **Deny**.

When editing saved **Policy tests** with numeric arguments, use a browser that supports
JSON source text in the `JSON.parse` reviver and `JSON.rawJSON`. This preserves exact
numbers when reopening and saving a suite.

Use **Stage changes → Add change** to combine edits started in the editor. Only supported
tools appear in the grant selector. Review and publish imported grants and baseline
corrections separately to retain their original checks.

Selur skips settings that already match the live policy. If every setting matches,
the editor keeps the form open so you can revise it. Existing approvals stay valid.

Use **Stage changes** to compare affected agents, tools, projects and
outstanding reviews. Test examples against both policies before publishing. Comparisons are private
to the administrator and expire within ten minutes or on restart. A reverse draft requires a new
review. See [policy change review](docs/releases-1.x.md#130--policy-change-review).

### Human approval

Enable **Services → Controls → Human approval** for a tool. Suppose the agent also has a
grant for `jira__transition` with `status` restricted to `Done`. The first eligible call
returns a reference. Approval alone never sends the request to Jira.

```mermaid
sequenceDiagram
    accTitle: One-time approval for a Jira transition
    accDescr: A reviewer decides in the backoffice. The agent must repeat the exact call before Selur can dispatch it.
    participant Agent
    participant Selur
    participant Reviewer
    participant Jira as Jira MCP
    Agent->>Selur: jira__transition for CORE
    Selur-->>Agent: Approval required with reference
    Reviewer->>Selur: Open Approvals
    Selur-->>Reviewer: Reference, project and field names
    Reviewer->>Selur: Record decision and reason
    Agent->>Selur: Retry the exact call
    Selur->>Selur: Recheck access and limits
    alt Approved and still eligible
        Selur->>Selur: Reserve call and consume approval
        Selur->>Jira: tools/call transition
        Jira-->>Selur: Tool result
        Selur-->>Agent: Permitted result
    else Rejected within the review window
        Selur-->>Agent: Review rejected
    end
```

In **Approvals**, a reviewer or administrator uses the reference to verify the operation
with the requester. The inbox hides argument values. Approval covers one dispatch and
expires after ten minutes or when the permission expires, whichever comes first.
Policy edits invalidate outstanding approvals. Rejected calls stay blocked until the
review window ends. Check the audit record before considering a new write.

### Operator notifications

Navigation badges show waiting reviews and unresolved calls. To enable one optional webhook, set
`Notifications__Endpoint` to a trusted HTTPS receiver and restart the host. Leave it unset to keep
delivery off. The queue sends only an event ID, event type and reference. Opening the corresponding
console link requires sign-in. Check **Metrics → Notification delivery** for failures. See the
[receiver contract and retry policy](docs/releases-1.x.md#150--operator-notifications).

### Usage limits

Use **Agents → Budget** for a rolling minute of permitted dispatches. **Services → Capacity** caps concurrent
dispatches to that destination. Both show current usage when refreshed. Zero disables a limit. Excess calls
return a retry interval without using a pending approval or opening a downstream connection.
Saving the current limit again preserves approvals, staged drafts and change history.
A different limit advances the directory revision. Review outstanding approvals before
changing limits.

### Response controls

Choose **Services → Controls → Selected fields** to release only named top-level scalars from structured
results. Mixed responses ignore text in this mode. Missing or nested fields cause **Response withheld** after
execution. Existing integrations default to **Trusted text**. Only grant that mode to reviewed services.
Selur buffers a maximum of 4 MiB per downstream HTTP response and returns up to 64 KiB of UTF-8 result text.
Use servers that complete the response within the configured deadline. A transport failure can mean that
a write ran without returning a result. Check the source before retrying.

## Deployment and storage

| Setting | Default | Purpose |
| --- | --- | --- |
| `Operator__BootstrapEnabled` | `true` | Enable the shared setup credential. Disable it after verifying a named administrator login. |
| `Operator__Token` | Required with bootstrap | High-entropy printable token of at least 32 characters. |
| `Storage__Path` | `.selur/gateway.db` | SQLite database path, relative to the process working directory unless absolute. |
| `Storage__KeyRing` | Host default | Absolute private directory for Data Protection keys. Preserve it together with the database. |
| `Storage__ApplicationName` | Host default | Stable application discriminator for decrypting stored keys after relocation. |
| `Storage__RetentionDays` | `0` | Keep all history. A positive value up to 36500 purges older resolved entries daily. |
| `Downstream__Timeout` | `00:00:15` | Timeout for downstream setup and execution, up to one minute. |
| `Notifications__Endpoint` | Unset | Optional webhook receiver. Use HTTPS or loopback HTTP without credentials, a query or a fragment. |
| `AllowedHosts` | Loopback hostnames | Set explicitly for the hostname used by operators and clients. |
| `ASPNETCORE_URLS` | Host default | Kestrel listener addresses. Configure a certificate for HTTPS. |

```powershell
dotnet publish src/Selur.McpGateway -c Release -o artifacts/publish
```

Run `dotnet Selur.McpGateway.dll` from the publish directory with an absolute, private storage path outside the web root. Give the service identity access to the database directory and a persistent ASP.NET Core Data Protection key ring. Back up both. Selur encrypts service keys with a separate protection purpose for each source. The key ring's location and protection at rest depend on the host. See [Data Protection defaults](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/default-settings?view=aspnetcore-10.0).

Use loopback for local HTTP. Configure HTTPS for non-loopback connections. If a reverse proxy terminates TLS, secure its hop to Kestrel, preserve the public host and scheme, and restrict direct access. Following the [MCP HTTP transport requirements](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports), Selur rejects mismatched browser origins and separates operator and agent bearer roles. Downstream endpoints accept HTTPS or loopback HTTP without URL credentials, queries or fragments. Redirects and cookie reuse are disabled. Restrict outbound access to trusted services and protect the operator token like an administrative password.

The server stores the agent, recognized tool, decision, outcome, UTC timestamp and duration for each authenticated call. Unrecognized names are recorded as unknown. **Audit log → Full history** searches by agent, tool and correlation ID, paginates 200 calls at a time and exports the current redacted page as JSON. **Metrics** reports retained service call counts, failures and mean duration. Retention keeps unresolved calls and the latest policy revision. Keep request-body and authorization-header logging disabled on surrounding infrastructure.

See [backup, upgrade and recovery](docs/recovery.md) before changing versions or moving the gateway.

## Scope of this release

This release supports a single self-hosted instance, manually provisioned bearer credentials, trusted MCP servers, narrowly mapped REST services and flat scalar arguments. It forwards text results, with structured JSON rendered as text when no text block exists. It suppresses downstream error bodies and detects literal service-key echoes. It does not interpret project identifiers embedded in arbitrary queries or nested values. Only grant tools whose own project semantics match the gateway policy. Calls already dispatched may finish after a revocation.

See the [1.x release notes](docs/releases-1.x.md) for upgrade steps, limitations and pilot results,
including the [standalone pilot in 1.15.1](docs/releases-1.x.md#1151--standalone-agent-pilot)
and the [1.15.19 Persistence and Host tests](docs/releases-1.x.md#11519--persistence-and-host-coverage).
When upgrading, replace the entire published folder so the backoffice loads all browser modules.
Check the version in the sidebar or request `/version`.

## Feature roadmap

The [proposed 1.16.0–1.20.0 roadmap](docs/roadmap-after-1.15.md) focuses on limiting access for
one task. Client inventory checks, task profiles, short-lived task tokens, task limits and
reviewed replacements remain proposals. The current 1.15 series is in maintenance.

The [1.11.0–1.15.0 roadmap](docs/roadmap-after-1.10.md) covers the delivered change history,
saved proposals, peer review, MCP templates and role comparison workflows.

Earlier plans cover [1.6.0–1.10.0](docs/roadmap-after-1.5.md), [1.1.0–1.5.0](docs/roadmap-1.x.md)
and the [original checklist](docs/roadmap.md#100-release-checklist) for the
[1.0.0 release](docs/release-1.0.0.md).

## Development

[Continuous integration](.github/workflows/verify.yml) runs on Windows and Linux for pull requests, main and version tags. Each tag must match the published version. Successful tag builds retain a framework-dependent publish directory alongside test reports.

See [architecture and build rules](docs/architecture.md), [experiments and outcomes](docs/experiments.md) and [client compatibility tests](docs/pilot.md).

```powershell
dotnet restore src
dotnet build src -c Release --no-restore
dotnet test src -c Release --no-build
dotnet format src/Selur.McpGateway.slnx --verify-no-changes --no-restore
./build/Verify-Rules.ps1
./build/Test-Clean.ps1
npm ci
./build/Test-Pilot.ps1 -FromVersion v1.15.18
./demo/Start-Demo.ps1
npm test
npx playwright install chromium
dotnet publish src/Selur.McpGateway -c Release -o artifacts/publish
npm run test:e2e
```

Use Node.js 24 to match CI. The upgrade drill needs the previous tag in the local Git checkout.
Fetch it with `git fetch origin tag v1.15.18` if needed. The app serves native ES modules. The browser test starts the published app on loopback port 52739 with temporary credentials and an isolated database.

### Test coverage

After the Release build, run either suite independently or run both with coverage from the repository root.

```powershell
dotnet test src/Gateway.Unit.Tests -c Release --no-build
dotnet test src/Gateway.Integration.Tests -c Release --no-build
./build/Test-CoverageThresholds.ps1
./build/Coverage.ps1
```

The [unit project](src/Gateway.Unit.Tests) tests all six runtime assemblies with in-memory
dependencies and static examples. It exercises host registration and request delegates without
starting a listener. Worker tests advance a controlled clock. Persistence tests supply rows and
affected counts in memory to verify mappings, transaction decisions and failure handling.
The [integration project](src/Gateway.Integration.Tests) executes SQL against SQLite and checks
migrations, rollback, loopback HTTP, host restarts and latency.

| Metric | CI minimum |
| --- | ---: |
| Abstractions unit lines | 100% |
| Models unit lines | 98% |
| Logic unit lines | 98% |
| Transport unit lines | 95% |
| Persistence unit lines | 93% |
| Host unit lines | 95% |
| Unit branches across all six runtime assemblies | 83% |
| Persistence lines covered by either suite | 97% |
| Branches covered by either suite across all six runtime assemblies | 88% |

[Coverage.ps1](build/Coverage.ps1) restores pinned local tools and runs each .NET suite once.
It merges hits from both runs before evaluating the combined branch rate. The demo, build analyzers,
test code, JavaScript and Playwright runs are outside these .NET percentages.
Each run prints its directory under `artifacts/test/`. Open `unit/html/index.html` or
`combined/html/index.html` there to inspect uncovered lines. Each Windows and Linux CI run
publishes both reports, Cobertura XML, test results and a threshold summary in its checks artifact.

To refresh the screenshots after publishing, run `npx playwright test guide.spec.js`. The [guide test](tests/e2e/guide.spec.js) supplies synthetic directory and audit responses to the published UI. Review the PNGs in `artifacts/backoffice/` before copying them into `docs/backoffice/`.

### Reclaim build space

Stop the app, tests and active builds. In PowerShell 7, preview the paths and their sizes before applying cleanup.

```powershell
./build/Clean.ps1
./build/Clean.ps1 -Apply
dotnet restore src
```

[Clean.ps1](build/Clean.ps1) reads the solution files (`.slnx`) at the repository root and in `src/`.
It removes only the `bin` and `obj` directories beside listed .NET projects, across all build configurations.
It checks for links, paths outside the checkout and Git-tracked files before deleting anything.
Published builds in `artifacts/`, the default `.selur/` database and `node_modules/` stay intact.
Restore packages before the next build that uses `--no-restore`.
The [cleanup tests](build/Test-Clean.ps1) use a disposable Git checkout.

## License

[MIT](LICENSE)
