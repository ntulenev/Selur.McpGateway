# Selur 1.x compatibility contract

## Deployment

The supported profile is one .NET 10 ASP.NET Core process on Windows x64 or Linux x64, with a private local
SQLite database and a durable ASP.NET Core Data Protection key ring. Use HTTPS beyond loopback. Use a single
writer per database. A second process can mistake active dispatches for interrupted calls. The browser
acceptance target is Chromium on desktop and at 390 CSS pixels. Browser storage never holds the bearer token.

Public probes are `GET /health` (process), `GET /ready` (registry readable) and `GET /version` (plain text
`vMAJOR.MINOR.PATCH`, including a prerelease suffix when applicable). A ready gateway can have an offline
service. Use the operator metrics and call history to diagnose individual sources.

[Configuration and deployment](../README.md#deployment-and-storage) and [recovery](recovery.md) cover
startup, secret storage, upgrade and rollback. Config keys, defaults, API paths and required field meanings
are stable within 1.x. Minor versions may add endpoints, optional fields and outcome labels. Clients should
ignore unknown fields and treat unknown outcomes as requiring investigation. Breaking changes require a
major version with migration notes. Security fixes may close previously accepted unsafe inputs in any
release. Never downgrade a live database. Internal tables and browser modules are implementation details.

## MCP profile

Use Streamable HTTP at `/mcp` with an agent bearer token on every request. The supported operations are
initialization, tool discovery and tool calls. Refresh the client inventory after grants change. Revocations
are checked on the next request even with a cached inventory. Reconnect with the new token after rotation.
Tools use `source__name`. Only one complete grant can authorize a call. Projects and field names are
case-sensitive. The project parameter must be a string and exactly match an assignment. The reserved
`global` assignment is for tools without a project selector.

Inputs are flat objects containing strings, Booleans or decimal numbers. The schema subset includes
`type`, `properties`, `required`, Boolean `additionalProperties`, scalar `enum`, `minimum`, `maximum`,
`minLength` and `maxLength`. Unknown arguments are always denied. String allowlists use exact matches.
Output is text or projected structured JSON returned as text. Use only trusted upstream services.
Free text can include sensitive content. Field selection cannot anonymize information inside a selected value.

Clients should inspect the tool error indicator. A review reference means no dispatch has occurred.
After approval, retry the same operation once. A timeout, withheld result or a broken connection can follow
a successful remote write. Consult the service before another attempt. The gateway makes no exactly-once
guarantee across systems.

## Operator API

Use an operator bearer token and JSON under `/api`. All three permissions can inspect the following resources.
The response to an invalid credential is HTTP 401. Insufficient permission returns 403.

| Method and path | Contract |
| --- | --- |
| GET `/state` | Directory revision, observation time (`asOf`), agents, suspension, sources, tools, grants, assignments and usage |
| GET `/audit?before=123&query=jira__read` | Up to 200 rows, newest first. Both parameters are optional. Search agent, qualified tool or correlation ID. Use the last sequence as the exclusive next cursor. |
| GET `/metrics`, `/operators`, `/changes`, `/approvals` | Service aggregates, named operators, recent changes and redacted review records |
| GET `/audit?unresolved=true`, `/audit/{correlation}` | Open investigations and individual timelines |
| GET `/alerts`, `/approvals?expiring=true`, `/deliveries` | Actionable counts, expiring requests and current webhook delivery status. Use `expiring=false` for all waiting requests. |
| GET `/access-review?days=30` | Inspect unexpired assignments and grants with usage for 1–365 days. Incomplete history is marked explicitly. |
| POST `/preview` | Supply agent, qualified tool and arguments. Only the access policy is simulated. |

Reviewers and administrators can GET a waiting request at `/approvals/{id}` and POST `/approvals/{id}` with an `approve` Boolean and a reason from
`Verified`, `Scheduled change`, `Outside scope` or `Insufficient evidence`. The reference expires on
policy change, permission expiry or the ten-minute deadline, whichever comes first.

The remaining routes require Administrator. See the [request types](../src/Transport/Contracts) and
[endpoint definitions](../src/Selur.McpGateway/Routing/AdminEndpoints.cs) for the JSON contracts.

| Resource | Operations |
| --- | --- |
| Operators | POST `/operators` with name and permission (`Administrator`, `Reviewer`, `ReadOnly`). DELETE `/operators/{name}`. |
| Agents | POST `/agents`, `/agents/{agent}/rotate`, `/agents/{agent}/suspension/{bool}`, `/agents/{agent}/budget/{limit}`. DELETE `/agents/{agent}`. |
| Services | POST `/services`, `/refresh`, `/services/{source}/compare`, `/services/{source}/suspension/{bool}`, `/services/{source}/capacity/{limit}`. DELETE `/services/{source}`. |
| Policy | POST `/assign`, `/revoke`, `/grant`, `/deny` or `/review`. Use an ISO 8601 UTC timestamp for optional `expires`. Assignment and grant updates replace the prior rule. |
| OpenAPI | POST `/openapi/inspect`, `/openapi/preview` and `/openapi` for an explicitly selected operation. |
| Drafts | POST `/drafts`, `/drafts/{id}/test`, `/drafts/{id}/publish` and `/drafts/{id}/reverse`. |
| Agent handover | GET `/agents/{agent}/credentials`. POST `/agents/{agent}/handover` with `until`, then POST `/agents/{agent}/handover/{current}/finish` or `/cancel`. |
| MCP monitoring | GET `/services/{source}/monitor`. POST `/services/{source}/monitor/{minutes}`, `/services/{source}/catalog` or `/services/{source}/catalog/{confirmation}`. |
| Saved tests | GET and POST `/suites`. Supply the current version on update. Required failures block draft publication. |
| Policy history | GET `/policy-history` by actor, agent, tool, role, revision or permission version. POST `/policy-history/{revision}/reverse` with selected keys. |
| Named administrator proposals | GET `/proposals`, `/proposals/inbox` or `/proposals/{id}/{version}`. POST `/proposals/save/{draftId}`. Use the versioned URL for DELETE or POST subroutes `/rename`, `/resume`, `/submit`, `/review` and `/actions/{action}`. |
| Role templates | POST `/role-templates/export`, `/role-templates/inspect` or `/role-templates/import`. [Version 1 file format](releases-1.x.md#1140--portable-mcp-roles). |
| Role comparison | GET or POST `/baselines`. GET `/baselines/{name}/{version}` to compare. POST `/exceptions` or `/correct` under that version. |
| Standing access | POST `/access-review/drafts` with `revision`, `days`, `versions` and optional `until`. Use the usual draft endpoints for publication or reversal. |
| Investigations | POST `/audit/{correlation}/lookup` to check a transition or `/audit/{correlation}/findings` to append evidence. |

The [minor release notes](releases-1.x.md) include sample payloads, required permissions and retry limits.

Account creation and agent rotation return the token once. Keep tokens out of URLs and request logs.
An operator cannot revoke their own named identity. Use the [bootstrap recovery procedure](../README.md#named-operators)
to replace a lost administrator.

## Explicit policy decisions

| Request | Required Boolean |
| --- | --- |
| `POST /api/review` | `review`, even when only changing the output projection |
| `POST /api/approvals/{id}` | `approve`, alongside the decision reason |
| `POST /api/drafts` | `enabled` on each edit. For a review edit, the nested `review` flag must match it. |

Send either `true` or `false`. A missing decision returns HTTP 400 and leaves the existing
settings, waiting review or active draft intact. Clients that suppress default values
must include explicit `false` values on these requests.

Send the exact `reason` label with each approval decision. Selur accepts `Verified`,
`Scheduled change`, `Outside scope` and `Insufficient evidence`. Other values return
HTTP 400 and leave the request pending. The approval history and timeline return the
same label as a string, or `null` before a decision.

The tools in `GET /api/state` include `constraints` for the grant editor. Each
entry identifies a field and its scalar type, with string choices and length bounds
when declared. The optional `incompatible` flag on a stored grant indicates that
no allowed value can satisfy a required field. Existing rules remain readable.
An exact list containing a value outside the schema returns HTTP 400 on a new
grant or draft. Use an empty list only to allow every schema-valid scalar.

Finding responses still use `result` and `evidence` strings. A result of `Applied`
or `Not applied` closes the investigation. `Still unknown` keeps it open. Supply
a case reference such as `OPS-14` with 1–12 uppercase ASCII letters, a hyphen
and 1–12 digits.

When staging a draft, Selur skips unchanged targets. If every edit matches the stored
policy, the gateway returns HTTP 409 and keeps the previous comparison. A mixed draft
includes only changes in its preview, publication history and reversal. An empty
`impact` list can still accompany a real policy change, such as a grant to an unused role.

## Concurrent edits

Read the directory from `GET /api/state` and keep its `revision` with the form. Use the
following optional preconditions to match the backoffice. Older clients that omit them
can overwrite intervening changes.

| Operation | Precondition |
| --- | --- |
| Assign, revoke, grant, deny or edit tool controls | Include a [condition in the JSON body](architecture.md#immediate-policy-writes). |
| Remove an agent or service, suspend or resume, change a limit, rotate credentials or start handover | Send `?revision=42` on the [corresponding route](architecture.md#registration-changes). |
| Revoke an operator | Pass the opaque `registration` from `GET /api/operators` as a query parameter. |
| Change an MCP monitoring schedule | Send the directory revision and the `minutes` from `GET /api/services/{source}/monitor`. |

For example, to change a service from 5 to 30 minutes at directory revision 42, send
`POST /api/services/jira/monitor/30?revision=42&expectedMinutes=5`. The monitor's own
`revision` describes its last successful comparison. Use the directory revision for
the write. Set the interval to 0 to stop or to 5–1440 minutes to enable checks.

On HTTP 409, reload the relevant data and ask the operator to confirm again. Removing
an absent agent or service also returns 409. Repeating the current budget, capacity or
suspension state succeeds without advancing the revision after target and revision
validation. Changing the monitoring interval never advances the policy revision.

An unchanged OpenAPI import, confirmed MCP rediscovery or refresh without a key
change keeps the revision when the catalog matches. A stale revision or confirmation
still returns HTTP 409. Supplying a replacement key counts as a change even if the
tool definitions match. Reordering JSON object members alone does not count as a schema change.

## Saved policy tests

Send `name`, `version`, `required` and `cases` to `POST /api/suites`. For a new suite,
use version `0`. To edit one, keep the name and current version from `GET /api/suites`.
Supply `required` explicitly. Set it to `true` to block publication when a case fails
or `false` for advisory results. Every case needs `agent`, `tool`, an `arguments`
object and `expected`. Missing fields return HTTP 400 and leave the saved suite intact.

## Policy simulations

Send a JSON object with `agent`, `tool` and a flat `arguments` object. Repeated properties
return HTTP 400. Read `result` from `POST /api/preview` or `beforeResult` and `afterResult`
from `POST /api/drafts/{id}/test`. Each decision is `Allow`, `Deny` or `Require review`.
A matching grant alone does not establish that the call can proceed without approval.
