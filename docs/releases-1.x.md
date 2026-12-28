# Selur 1.x release notes

[Latest patch](#11516--catalog-comparison-and-grant-validation) · [Operator guide](../README.md#backoffice)

Follow [backup and recovery](recovery.md) before upgrading. Keep the original application discriminator,
database and key ring. Follow the [compatibility contract](compatibility.md) for host and client requirements.
Cumulative upgrade checks use `./build/Test-Pilot.ps1 -FromVersion v1.0.0`.
Repeat with the previous stable tag. Historical client checks are optional.

## 1.1.0 · Read-only OpenAPI

Administrators can [import a REST operation](../README.md#import-an-openapi-operation). Supply inline
OpenAPI 3.0 or 3.1 JSON up to 256 KiB and 100 operations. Use a unique operationId, a fixed origin and
a single required string path parameter on the GET operation. Supported input constraints are enum and
length limits. Define an application/json object response for HTTP 200. Select 1–32 scalar fields.
External references, additional request parameters and dynamic destinations are unsupported.
New tools start closed. Replacing a route, project binding, operation, input constraint or field selection
revokes old grants. Missing fields withhold the response. Existing MCP sources need no changes.

Use administrator POST requests under `/api`. Send an array containing one JSON document string to
`/openapi/inspect`. Use the [import request](../src/Transport/Contracts/ImportRequest.cs) with the revision
from `/state` for `/openapi/preview` and `/openapi`. Supply a key only for a new registration.
The database stores the selected binding and protected credential. The original document stays out of storage.

## 1.2.0 · Call investigation

Open a tool in **Audit log** or a reference in **Full history**. The timeline links retained review
decisions to their dispatch. Older entries display only the surviving evidence. **Unresolved** lists
permitted failures, cancellations, withheld responses and interrupted calls. After checking the service,
an administrator can append a finding using a case reference such as `OPS-14`. **Still unknown** keeps
the investigation open. **Applied** and **Not applied** close it without rewriting history or retrying.
Retention now preserves these open investigations, so review them regularly to control disk usage.

Use `GET /api/audit?unresolved=true`, `GET /api/audit/{correlation}` and administrator
`POST /api/audit/{correlation}/findings` with `{"result":"Applied","evidence":"OPS-14"}`.

## 1.3.0 · Policy change review

Use **Access → Stage changes** to compare assignment, grant, expiry and human approval edits.
Choose **Add change** to combine up to 32 distinct targets. **Test sample** evaluates both policies
without dispatch. Review affected agents, projects, tools and expiring approval references before
publication. The live policy and the change log commit together. Existing single-edit actions remain
immediate. Stage a reverse draft from the confirmation to compare it before publishing again.

Administrators can POST a [draft](../src/Transport/Contracts/DraftRequest.cs) to `/api/drafts`, followed by
`/api/drafts/{id}/test`, `/publish` or `/reverse` under that draft. Sample input matches `/api/preview`.
The server retains one in-memory comparison per operator. A newer comparison, restart, policy change,
expiry or ten-minute deadline requires a fresh review. Changes in outstanding review references also
block publication. Credentials stay outside drafts. Expired entries cannot be reactivated by reversal.

## 1.4.0 · Approved status transitions

The only supported OpenAPI write is the [status transition profile](examples/transition.json).
Verify the destination independently before checking the confirmation box (`confirmWrite` in the API).
It must enforce the required `Idempotency-Key` header for the declared `x-selur-idempotency-hours`
window (1–8760 hours, 24 in the fixture) and provide a separate `GET /operations/{reference}` lookup.
The document declares these capabilities. Only the destination can guarantee them. Test duplicate
suppression and lookup against a sandbox before use. Do not bind a service that lacks either.

Grant explicit values from the required status enum. Every transition requires approval. Selur stores
the dispatch reference before the POST and sends it as the idempotency key. A lost response can
follow a successful write. In **Audit log → Unresolved**, select the dispatch and choose **Check
destination**. Administrator `POST /api/audit/{correlation}/lookup` performs a read and returns only
a matching effect label. Missing or invalid responses mean **Still unknown**. Expired, suspended,
replaced or deleted mappings require manual investigation. Record a case finding separately.
A fresh approval creates a new operation reference. Never use a fresh request to check a prior outcome.

## 1.5.0 · Operator notifications

Navigation badges refresh every 30 seconds in the visible console. **Approvals → Waiting** lists
all active requests in deadline order. **Expiring** narrows the list to the final two minutes.
**Audit log → Unresolved** opens the investigation queue. Operators can read `GET /api/alerts` and
`GET /api/approvals?expiring=false` or `true`. Only reviewers and administrators can open an
individual waiting request with `GET /api/approvals/{reference}` or record a decision.

Link to `/#approvals?reference=<id>` or `/#audit?reference=<id>` using a 32-character lowercase
hexadecimal reference. The console requires sign-in. Opening a link makes no changes. The server
checks permission and the current review again on submission.

### Webhook receiver

Delivery is off by default. Configure `Notifications__Endpoint` on the host and restart. Use a trusted,
access-controlled HTTPS endpoint. HTTP is allowed only on loopback. URLs with credentials, queries
or fragments are rejected. Selur sends unsigned JSON POST requests without authorization headers,
cookies or redirects. Treat each notification as a prompt to inspect Selur. Never automate a decision
from this payload.

```json
{
  "eventId": "cd36f618280a4d6db601ff363fd883a7",
  "type": "review.pending",
  "reference": "607cc0f06a12404da2d892815bc04675"
}
```

| Event | When queued | Console route |
| --- | --- | --- |
| `review.pending` | A new request awaits a decision | `/#approvals?reference=<reference>` |
| `review.expiring` | Scheduled with the request, due two minutes before expiry | `/#approvals?reference=<reference>` |
| `call.unresolved` | A permitted call needs investigation, including after interrupted dispatch | `/#audit?reference=<reference>` |

Build links from the trusted console origin. A notification grants no access. Each event has its own
ID across retries and restarts. Deduplicate by `eventId` and return a 2xx response after acceptance.
Selur waits up to five seconds per attempt. It reserves at most five attempts with minimum intervals
of 2, 4, 8 and 16 seconds between starts. A crash can consume an attempt without a delivery.
A receiver outage cannot block dispatch on network I/O. Timely or exactly-once delivery is not guaranteed.

Only new events generated while enabled enter the queue. Changing the endpoint isolates earlier events.
Restoring the original endpoint resumes eligible retries. Expired, superseded or decided requests and
closed investigations are skipped. The receiver can still see an event already in flight.
**Metrics → Notification delivery** and `GET /api/deliveries` show scheduled, unconfirmed and exhausted
events for the active receiver while the underlying item needs attention. Reservations count before the
HTTP request, so a final attempt can appear exhausted until acknowledged. After five attempts, check
the receiver and use the console queues directly. Restarting does not reset attempts.

## Verification through 1.5.0

The [Windows reference host](pilot.md) ran the synthetic pilot for each minor release. Each mixed
workload issued 50 reads and 50 writes through four clients. Each upgrade and rollback included an
authenticated read. The recovery column shows the longest observed time for either direction across
the two baselines. All listed workloads completed without unexpected errors or extra dispatches.

| Release | Mixed p95 from previous stable | Mixed p95 from 1.0.0 | Paired MCP overhead p95 | Longest recovery |
| --- | ---: | ---: | ---: | ---: |
| 1.1.0 | 32.23 ms | Same baseline | 10.437 ms | 1,497 ms |
| 1.2.0 | 18.36 ms | 20.38 ms | 10.288 ms | 1,770 ms |
| 1.3.0 | 24.33 ms | 25.69 ms | 11.102 ms | 1,322 ms |
| 1.4.0 | 22.20 ms | 20.68 ms | 10.243 ms | 1,534 ms |
| 1.5.0 | 95.47 ms | 33.63 ms | 16.470 ms | 3,802 ms |

The 1.5.0 result from 1.4.0 approached the 100 ms mixed p95 budget. A repeat with the same binaries
measured 35.41 ms p95 with zero errors and no extra calls. These are local observations with synthetic destinations and the webhook disabled.
Use your own workload to size a deployment. The [client matrix](pilot.md#client-matrix) also checked
Codex app-server and Selkie inspector discovery, execution and denial after revocation.

Run `dotnet test src/Gateway.Integration.Tests -c Release --filter Category=Measurement --logger "console;verbosity=detailed"`
to repeat the [latency tests](../src/Gateway.Integration.Tests/LatencyTests.cs). The MCP overhead is the p95
of 200 paired differences after 20 warm-ups. On 1.5.0, separate loopback REST runs measured
12.673 ms p95 for a summary and 11.818 ms p95 for an approved transition. Each used 50 serial
dispatches after five warm-ups. Transition timing excludes the initial review request and decision.
Each approved call produced one distinct effect at the synthetic destination.

The [notification tests](../src/Gateway.Integration.Tests/NotificationTests.cs) disconnected a local HTTP receiver,
continued an independent read, restarted the gateway and checked the same ID on redelivery.
They also checked stale review rejection, destination isolation, payload fields and the retry ceiling.
The [transition test](../src/Gateway.Integration.Tests/TransitionTests.cs) raced two retries against one approval
and checked a lost response after restart. Verify real destination behavior before enabling these pilots.

## 1.6.0 · Access decisions

Open **Audit log → Call timeline** to see the policy revision, evaluation time, explanation and
matching permission versions. A later reservation refusal records review, quota, capacity or
policy changes separately. Older calls show **Reason unavailable**. Use **Test current access**
to enter synthetic arguments and compare against today's policy. No real request body is retained.
Agent denials remain generic. Operator previews and draft tests now include reasons.
A complete grant wins. Otherwise Selur checks visibility, input shape, expiry, project and values.
Two incomplete roles cannot jointly authorize a call.

## 1.7.0 · Reusable policy tests

Administrators can use **Access → Policy tests** or GET and POST `/api/suites`.
Paste a [synthetic example](examples/reporting-suite.json), adapt the case data and save version
zero to create a suite. For updates submit the current version. Use up to 20 names, 32 cases per
suite, 32 fields per case and 64 KiB per normalized suite. Use synthetic values only. SQLite
retains previous revisions with the editor and timestamp. Save an empty advisory suite to retire
its tests. Results distinguish **Deny**, **Allow** and **Require review** before runtime limits.

Compare live and proposed outcomes under **Stage changes**. Required failures block draft and
reverse-draft publication. Advisory results remain visible. Saving any new suite revision requires
a new comparison. The publication log records each suite version and result. Immediate edits
including emergency revocation remain available outside the draft workflow.

## 1.8.0 · MCP catalog monitoring

Use **Services → Monitor** for trusted MCP sources. Enter 5–1440 minutes or zero to stop
(the default). The worker polls every 30 seconds, scans one source at a time and respects the
downstream timeout. The next interval starts when a scan is reserved. Failures preserve the
last comparison. No scheduled operation runs an agent tool, publishes a catalog or alters a grant.
Suspended services are skipped. OpenAPI files remain manual imports.

Use **Rediscover** to review affected roles and synthetic test references. Confirmation repeats
discovery. Changes to the remote definition, local revision or test versions require another preview.
Applying a schema change drops grants for the changed tool. Existing direct refresh and key
rotation APIs remain immediate administrative actions. An observed schema cannot prove service behavior.
Administrator routes under `/api/services/{source}` include GET `/monitor`, POST `/monitor/{minutes}`,
POST `/catalog` and POST `/catalog/{confirmation}`.

## 1.9.0 · Planned agent token rotation

Open **Agents → Manage → Credentials**. Choose a future UTC deadline up to 24 hours away.
Save the replacement token immediately. During overlap, both credentials share one agent's
permissions, suspension, budget and approvals. Update the client's bearer token and reconnect.
Confirm the new credential's last successful authentication, then finish early or wait for expiry.
A timestamp records authentication even when the requested action is forbidden. Cancel before
the deadline to keep the original and invalidate the replacement. **Rotate token** immediately
replaces both. These administrative edits invalidate outstanding approvals.

Administrators can GET `/api/agents/{agent}/credentials`, POST `/api/agents/{agent}/handover`
with `{"until":"2030-01-01T10:00:00Z"}` adjusted to the next day, and POST
`/api/agents/{agent}/handover/{current}/finish` or `/cancel`. The current ID guards against
an obsolete dialog. Token verifiers and one-time values are excluded from activity responses.
Service keys and operator credentials are independent.

## 1.10.0 · Standing access reviews

Open **Access → Review access**. All operators can inspect unexpired assignments and tool grants.
Expand a target for its stable version. Inactive rows have no effective binding at the report time,
for example when the service is suspended. The 1–365 day window counts permitted reservations,
including ones with a failed or uncertain downstream outcome. Denials, waiting requests and
simulations do not count. A call credits only the assignment and grant versions that authorized it.
Replacing or re-creating a permission starts its own count. Other roles may still permit the same call.

**Incomplete history** means the window extends beyond the reliable attribution or retention
boundary, or includes permitted calls without version identifiers. Zero dispatches alone cannot
establish that a permission is safe to remove. Selur never automatically withdraws unused access.

Administrators can select up to 32 entries. Choose **Withdraw access** or **Shorten expiry** and
select **Compare selected**. The report refreshes for the comparison. Review alternative roles that
cover the same project, tool and allowed inputs, their deadlines, expiring approvals and saved tests.
A stale revision, a failed required check or changed pending approvals prevents publication.
The comparison is valid for at most ten minutes. Publication records the draft ID, selected versions,
observed usage and alternatives with the change in **Operators → Recent changes**. This aggregate
evidence remains in change history after call retention. A reverse draft needs its own review.

GET `/api/access-review?days=30`. To stage removal, POST the returned `revision`, the same
`days` and a list of selected `versions` to `/api/access-review/drafts`. Include `until` as a
future UTC timestamp earlier than every existing selected deadline to shorten access instead.
Use the normal draft test, publish and reverse routes. No live permissions change during comparison.

## Verification from 1.6.0 through 1.10.0

These are local [pilot](pilot.md) results on Windows with synthetic destinations, in milliseconds.
Each upgrade exercised 100 mixed calls from four workers, with zero errors and exactly 100
downstream invocations. Recovery includes startup and the first authenticated read. The final
column reports the slowest upgrade or rollback across the three baselines. For 1.6.0 the previous
stable release was 1.5.0, so its result appears in both columns.

| Release | Mixed p95 from previous | From 1.5.0 | From 1.0.0 | Paired MCP overhead p95 | REST summary p95 | REST transition p95 | Longest recovery |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1.6.0 | 25.03 | 25.03 | 25.48 | 10.627 | 7.350 | 13.390 | 1373 |
| 1.7.0 | 32.39 | 33.35 | 23.72 | 10.309 | 16.573 | 11.030 | 1795 |
| 1.8.0 | 25.69 | 39.72 | 26.13 | 9.447 | 10.690 | 12.979 | 1876 |
| 1.9.0 | 27.79 | 26.14 | 20.88 | 9.152 | 8.384 | 15.527 | 1683 |
| 1.10.0 | 31.64 | 29.86 | 45.27 | 11.505 | 13.453 | 14.235 | 1683 |

The MCP comparison used 200 pairs after 20 warm-ups. Each REST measurement used 50 calls after
five warm-ups. Ten successive catalog comparisons took 73.75 ms in 1.8.0, 51.70 ms in 1.9.0
and 66.56 ms in 1.10.0. The comparison test advances a synthetic clock between reservations.
It counted ten discovery requests and zero tool invocations. A separate failed check preserved
the existing comparison. An earlier 1.9.0 run measured 25.53 ms mixed p95 from 1.8.0 and passed
rollback before Windows blocked temporary directory cleanup. The table uses the complete rerun
after the probe began waiting for the child process to close.

The 1.10.0 upgrade from 1.9.0 attributed all 102 permitted calls, including the reads before and
after upgrade. Upgrades from 1.0.0 and 1.5.0 attributed 101 and flagged the legacy read.
The client probe used a fresh Codex app-server process and Selkie inspector calls with the
replacement credential. The retired token then received HTTP 401. Validate production traffic
and the actual downstream services separately.

## 1.11.0 · Policy history and selective reversal

Administrators can open **Operators → Policy history** or follow **Permission versions** from a
call timeline. Filter by actor, agent, role, qualified tool or revision. The call revision identifies
the evaluation. The linked change identifies where the permission was issued. Older events may have
only a summary. Retention removes details with their change. Detailed history begins at upgrade.

Select up to 32 entries in one revision and choose **Compare reversal**. The gateway checks current
registrations, tool controls and target versions, including intervening removals. A fresh comparison
runs policy tests and shows affected approvals before publication. Expired access cannot be restored.
Account removal, catalog replacement, credentials and output projection edits are outside reversal.
The administrator API provides GET `/api/policy-history` with an exclusive `before` cursor and pages
of 25 revisions. POST the selected edit keys as a JSON array to `/api/policy-history/{revision}/reverse`.

## 1.12.0 · Private proposals

Sign in with a named administrator account. Use **Save proposal** from a draft, reversal or
access review. Open **Access → Proposals** to compare original, current and proposed permissions.
Resolve conflicts or omit targets before **Run checks**. Replaced identities and changed controls
require a new edit. The proposal keeps the original change intent. It never grants authority to
publish. Saving a revised selection creates a separate copy. Successful publication consumes the
compared copy. Reopening an access review refreshes its usage window and checks every deadline.

Each named administrator may keep 40 proposals for 30 days after the last edit. Expired work is
removed on access. Revoking the operator removes their private proposals. A shared bootstrap login
can still use ordinary drafts. Under `/api/proposals`, POST `/save/{draftId}` with a title,
GET the list or `/{id}/{version}`, POST `/rename` or `/resume` under that version or DELETE it.
Resume sends the inspected live revision, accepted conflict keys in `apply` and skipped keys in
`omit`. Policy checks, approval impact and the publication deadline are calculated again.

## 1.13.0 · Peer review

In **Access → Proposals**, choose **Submit for review** to share an immutable version with
other named administrators. **Change requests** shows the author, exact edits, effects,
policy examples and affected call approvals. Request changes or decline to send it back.
Authors may withdraw a request, revise a copy and resubmit. Submissions do not change policy
or approve tool calls. Private drafts, direct edits and emergency revocation stay available.

Under `/api/proposals`, GET `/inbox` lists other authors' submissions. POST `/submit`,
`/actions/withdraw`, `/actions/return` or `/actions/decline` under `/{id}/{version}`.
Each transition advances the proposal version and records a separate review event.

Use **Review policy** (POST `/review` on the submitted version), then **Approve and publish**
through the ordinary draft endpoint. A second named administrator must complete review within
the original comparison deadline. A changed policy, expired comparison, new pending approval
or revised test requires resubmission. Publication atomically records the author, publisher and
revision and consumes the submitted version. Only a named administrator may sign off.

## 1.14.0 · Portable MCP roles

Use **Access → Role templates → Export role** to select up to 32 MCP grants from one role.
Review the exact JSON before sharing it. Field allowlists may contain confidential values.
The [example](examples/reporting-role.json) uses the synthetic reporting service. File version
1 records qualified names, SHA-256 fingerprints of the exact UTF-8 input schemas, required
approval and output settings, allowed fields and absolute UTC expiry. It leaves out endpoints,
operator and agent identities, credentials, assignments and usage. POST the role and selected
qualified names in `tools` to `/api/role-templates/export`.

Choose **Import role** to map each file source to a registered MCP service, select grants
and choose a local role. All contracts must match, even for omitted entries. Any difference in
serialized schema, approval requirement or output projection blocks the file. No discovery or
dispatch is performed. Inspect the destination memberships and checks before publishing, or
save the comparison for peer review. Identical grants keep their versions. The import API takes
`template`, `role`, `sources` (pairs of `from` and `to`) and `selected` qualified names at
POST `/api/role-templates/import`. The request limit is 1 MiB. A null comparison means no edits.

## 1.15.0 · Role comparison and reconciliation

Open **Access → Role comparison → Pin role**. Give a published role a baseline name and
confirm the displayed revision. Compare at any time without polling upstream catalogs.
The comparison lists pinned source mappings, current and expected grants, review settings,
output controls and surviving authors. Replace explicitly to pin another version of the same
role. Earlier versions remain available for inspection.

Select compatible added, broadened or narrowed grants and choose **Compare selected corrections**.
Review the tested draft, save it for a peer or publish it. Missing grants, expired access,
changed registrations, changed controls and mixed scope require manual review. Local exceptions
record the current operator, reason and UTC review deadline for one observed version. A different
permission or elapsed deadline returns it to review. Only the current baseline permits corrections.
No comparison, pin or exception changes policy or extends access.

Administrators can GET or POST `/api/baselines`. Pin with `name`, `role`, `revision` and
`replace` (zero to create, the current version to replace). GET `/{name}/{version}` below that
route to compare. POST `/exceptions` with `revision`, `key`, `reason` and `until`, or POST
`/correct` with `revision` and `keys` under that version. The publication transaction rechecks
the baseline, grant versions, active exceptions and all ordinary draft conditions.

## Verification from 1.11.0 through 1.15.0

Local Windows pilots used synthetic loopback services. Each mixed run used four workers and
100 calls after an upgrade. The first four timing columns identify the database used for the
upgrade. For 1.11.0 the previous tag was 1.10.0, so that run appears in both columns.
All times are milliseconds. Recovery is the slowest upgrade or rollback through an authenticated
read across the listed sources.

| Release | Previous p95 | 1.10 p95 | 1.5 p95 | 1.0 p95 | Paired overhead p95 | REST summary p95 | REST transition p95 | Recovery max | 10 catalog scans |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1.11.0 | 34.77 | 34.77 | 36.42 | 29.25 | 11.533 | 7.979 | 8.940 | 1882 | 92.36 |
| 1.12.0 | 31.26 | 30.12 | 28.50 | 42.15 | 10.476 | 15.535 | 10.383 | 1878 | 57.53 |
| 1.13.0 | 66.17 | 46.91 | 31.06 | 28.85 | 12.133 | 12.440 | 10.585 | 2732 | 100.58 |
| 1.14.0 | 49.14 | 77.52 | 26.60 | 52.59 | 12.843 | 11.040 | 11.822 | 3072 | 118.64 |
| 1.15.0 | 47.83 | 41.66 | 22.63 | 23.33 | 9.951 | 9.711 | 7.795 | 2352 | 69.04 |

All mixed runs completed without errors. Each paired comparison used 200 reads after 20
warmups. Each REST operation used 50 measured dispatches after five warmups. The client
pilot exercised Codex and Selkie, denied cached access after revocation, then checked token
handover and rejection of the retired credential.

In 1.15.0, 100 assignment edits and one grant removal added 103,168 bytes of serialized
history deltas, excluding database indexes and page overhead. Comparing the resulting role
against its pinned version took 1.010 ms at p95 over 100 in-process comparisons after five
warmups. The comparison made no downstream requests. Reproduce the local measurements with
`dotnet test src -c Release --filter Category=Measurement --logger "console;verbosity=detailed"`.

## 1.15.1 · Standalone agent pilot

Run the [release example](../README.md#try-the-agent-demo) with a fresh gateway and two independent MCP servers.
The standalone agent uses offline model responses in CI and supports opt-in OpenAI calls locally.
The demo projects are excluded from the gateway publish directory. Gateway APIs, permissions and storage
formats are unchanged. The backoffice and `/version` identify this patch.

Verification uses pinned GitHub Actions. Storage assertions inspect the database and write-ahead log
while holding the writer lock and skip SQLite's shared index on Windows and Linux.
Before production use, complete the [independent review](pilot.md#production-review).

## 1.15.2 · Grant editing and write reconciliation

The grant editor preserves commas and whitespace in exact values. Enter a JSON string array
or explicitly select **Allow any scalar**. The API continues to use an empty array for unrestricted
values. Immediate and staged changes reject already expired permissions. Revocation stays available.

Only HTTP 200 confirms an imported transition. Check **Audit log → Unresolved** after another
successful HTTP status, including 202 and 204. Reconcile the original dispatch before considering
a retry. The full history view and its export ignore late search results.

## 1.15.3 · Draft lifetime and dependency checks

Editor comparisons and reversal records expire at the review deadline. Each cache holds
up to 128 operator registrations. When full, it evicts the earliest deadline. A background
sweep releases expired snapshots even if the operator never returns. Published reversals
retain only the revision, comparison ID and inverse edits. Saved proposals stay in SQLite.

SEL007 now checks array elements and nested generic arguments in route parameters.

## 1.15.4 · Use-case boundaries

Account management, catalog discovery, approvals, audit queries and direct policy edits
now use separate application interfaces. Each route requests only the relevant service.
The SQLite adapters share a single transaction coordinator for revisions, activity and
policy history. The HTTP endpoints, key protection purpose and database format stay unchanged.
Projects compiling directly against the implementation assemblies must use the narrower
interfaces. The gateway distribution contains no client SDK.

## 1.15.5 · Policy identifiers and HTTP contracts

- Return explicit operator API records for access reviews, usage, metrics, history, proposals, templates, baselines, approvals and monitoring. Keep existing JSON names, nesting and null handling.
- Distinguish registrations, permission versions and tool controls when comparing policy snapshots. Existing SQLite records keep their string identifiers. Code that constructs a policy point in process must now supply the matching value objects.
- Share the field coverage rule across role comparison, template import and access review. Simplify the directory mapper and MCP dispatch.
- Reject domain types in transport fields and properties (SEL008) and in typed route results or HTTP payloads (SEL009). Negative compiler probes exercise the production rules and test exemptions.

## 1.15.6 · Backoffice modules and release checks

- Split the directory into agent and service listings, permissions, audit and metrics, and operator reviews. Separate account, service and policy dialogs while keeping shared form handling in one place.
- Keep the existing browser entry points, HTTP formats, version indicator and approval workflow. Deploy the complete application bundle including the new JavaScript files.
- Upgrade from 1.15.1 using the usual offline backup and restore procedure. No new configuration or schema migration is required for these maintenance releases.

The [maintenance pilot](pilot.md#1156-maintenance-checks) verified upgrade and rollback
against v1.15.1 and completed 100 mixed calls without errors. The standalone demo used
offline model responses and two loopback MCP services.

## 1.15.7 · Destination results and exact grant review

REST summaries and write lookups now require HTTP 200 and a valid response body. A
queued or partial lookup leaves the outcome unknown. Checking a destination never
replays the write.

The backoffice shows exact grant values as JSON arrays. For example, `["Open or Done"]`
allows one literal, while `["Open", "Done"]` allows two choices. **Any scalar** means
the rule has no value restriction. Editing a grant or assignment preserves milliseconds.
Direct grants, drafts and role files reject empty strings, keep whitespace and case,
and collapse exact duplicates. Reordering equivalent choices has no policy impact.

Role files use one explicit versioned contract for export and import. The gateway rejects
unknown fields, duplicate properties, nulls in required fields and incomplete controls.
Existing SQLite data stays readable. Review any legacy empty-string restrictions before
editing or transferring them. Replace them with explicit valid choices. An empty array
would allow any otherwise valid scalar.

No database migration or HTTP client update is required. In-process .NET consumers
should use `DraftId`, `ProposalId` and `PermissionVersion` at the policy boundaries.
The persistence adapters now share `IRegistryWriter` for audited changes.
Roslyn checks cover local route delegates, nested response types and child contract
namespaces. Regression coverage includes the previous storage representations.

## 1.15.8 · Policy editing and review accuracy

- Drafts started in the editor keep all edits when you choose **Add change**. Imported grants and baseline corrections keep their original comparison and publish separately. Grant staging requires a supported tool.
- The backoffice sends the original role file to the gateway for inspection before mapping sources. Duplicate properties fail validation. An explicit empty list still means any scalar.
- Access previews, draft samples and saved suites preserve long integers and decimal fractions. Browsers without JSON source text and raw JSON support reject numeric input.
- Policy history records output fields. An output-only change cannot be reversed. Reversing an approval change retains the current output settings.
- Permission deadlines must be representable in whole milliseconds. Clients sending finer precision should set the deadline explicitly to the desired millisecond before submitting.
- Compiler probes now cover logger guards in local functions, numeric literals in local calculations and domain responses hidden by single-assignment locals. Constructor documentation describes each dependency's role.

## 1.15.9 · Concurrent policy editing and access visibility

- The backoffice checks the revision and intended operation for direct changes to assignments, grants and tool controls. A conflict keeps unsaved fields visible for comparison. [API clients can opt in to the same guard](architecture.md#immediate-policy-writes).
- Identical direct saves keep the revision, approval decisions, usage history and pending drafts intact.
- Policy tests send the original JSON for strict validation. Repeated properties are rejected without changing a saved suite. A delayed suite list cannot replace a different editor.
- Control history retains the selected REST fields across reimports and restarts. Earlier empty snapshots with no output mode show **Not recorded**. Reversal still changes approval only.
- Agent counts, filters and inspection results follow grant and assignment deadlines using the server observation time. The Access page also updates expiry labels.
- SEL003 checks logger guards in anonymous functions. SEL009 checks mapped lambdas returning domain objects through single-assignment object variables. The browser suite separates registration, audit, credentials, catalog, approvals, history, role templates, operators and proposals into independent workflows.
- No database migration or configuration changes are required.

## 1.15.10 · Registration safeguards and policy previews

- The backoffice [checks the registration you opened](architecture.md#registration-changes) when removing an agent, service or operator. Agent and service management also checks the directory revision. Removing an absent agent or service returns HTTP 409 without invalidating pending drafts.
- Signing out clears the editor. Late responses from earlier sessions or tasks can no longer replace an open form or reopen a dismissed dialog.
- Draft samples show **Allow**, **Deny** and **Require review** for the live and proposed policies. Live and draft previews preserve numeric precision and reject duplicate JSON properties. Invalid samples clear the previous result.
- Agent access counts, filters and details account for time spent waiting for alerts.
- SEL009 follows asynchronous mapped lambdas and conditional, switch and null-coalescing return values. Compiler probes cover model responses and permitted scalar results.
- No database migration or configuration changes are required.

## 1.15.11 · Consecutive backoffice dialogs

- Closing a dialog now clears its state immediately. In 1.15.10, a delayed close event could discard the next dialog or hide an error when you reopened an approval link or switched tasks quickly.
- Browser tests cover both successful and conflicting responses arriving after the previous dialog closes. Escape clears a dismissed form and stays disabled while a submission is in progress.
- No database migration or configuration changes are required.

## 1.15.12 · Concurrent edits and preview accuracy

- Saving an unchanged agent budget or service capacity preserves the directory revision, change history, waiting and approved calls, and staged drafts. Stale revisions and missing targets still return HTTP 409.
- **Services → Monitor** checks the interval you opened. If another administrator changes it, reopen Monitor and review the current schedule. API clients can include [`expectedMinutes` and `revision`](compatibility.md#concurrent-edits). An unchanged interval leaves the next check and any active scan intact.
- Live and draft policy samples clear results on input changes and ignore late replies for older inputs. Rapidly reopening the agent inspector preserves the new agent's details.
- SEL009 detects domain values wrapped in anonymous object members, array and collection initializers, and task result factories. Compiler probes also check that scalar projections remain valid.
- No database migration or configuration changes are required from 1.15.11. Replace the complete publish directory so the backoffice loads the new policy sample module. Follow the [upgrade checks](recovery.md#backoffice-verification-after-an-upgrade).

## 1.15.13 · Policy suites and operator dialogs

- **New suite** accepts version zero. Use **Edit tests** for a saved suite. [Suite submissions](compatibility.md#saved-policy-tests) must include the version, required flag and complete cases. Missing fields return HTTP 400 without changing a publication check.
- During token rotation, the backoffice keeps credential inspection and other form actions disabled until the result arrives. A pending credential lookup also prevents rotation. Copy the replacement token before closing the result.
- OpenAPI review keeps the submitted operation and route together while the preview loads. Policy samples remain editable during a simulation.
- Repeating the current agent or service suspension state preserves the directory revision, change history, active approvals and drafts. Stale revisions and missing targets still return HTTP 409.
- Approval and credential identifiers now have distinct C# types. Stored proposals and HTTP responses retain their existing identifier format. SEL009 checks collection initializers and local lists for domain objects in route responses.
- No database migration or configuration changes are required from 1.15.12. Replace the complete publish directory and follow the [upgrade checks](recovery.md#backoffice-verification-after-an-upgrade).

## 1.15.14 · Explicit decisions and credential handover

- [Administrative requests](compatibility.md#explicit-policy-decisions) require explicit `review`, `approve` and draft `enabled` values. Include `false` when turning off approval, rejecting a call or removing access. Missing decisions return HTTP 400. Roslyn rule SEL010 checks these contracts at build time.
- The backoffice defers Back and Forward within the console while it issues or displays an agent, replacement or operator token. Copy the token and choose **Done** to continue. Leaving the page can still lose the token if you accept the browser warning or the browser suppresses it.
- A draft with no changes returns HTTP 409 before it can invalidate approvals. Mixed drafts omit unchanged targets from the comparison, policy history and reverse draft.
- No database migration or configuration changes are required from 1.15.13. Replace the complete publish directory and follow the [upgrade checks](recovery.md#backoffice-verification-after-an-upgrade).

## 1.15.15 · Catalog refresh and token delivery

- Identical OpenAPI imports and MCP refreshes preserve the directory revision, active approvals, grants, monitoring and staged drafts. Real catalog changes and explicit key rotations still create an audit entry and advance the revision.
- The backoffice displays new agent, handover and operator tokens immediately. Copy the token and choose **Done** even if the account list is slow or unavailable. Use **Refresh** to retry loading accounts.
- Approval decisions and audit records use the same validated reason in the domain. SEL011 guards this contract at build time. Existing HTTP labels and stored data remain compatible.
- No database migration or configuration changes are required from 1.15.14. Replace the complete publish directory and follow the [upgrade checks](recovery.md#backoffice-verification-after-an-upgrade).

## 1.15.16 · Catalog comparison and grant validation

- Reordering JSON object members in an MCP schema or OpenAPI mapping preserves grants, active approvals and drafts. Changes to constraints still require review.
- New grants and draft edits reject exact values that the field schema cannot accept. The backoffice shows string constraints and requires explicit consent for unrestricted scalar values. Older impossible grants stay visible for repair without granting access.
- The backoffice shows a retry message when navigation after token rotation fails. Rediscovery lists affected grants and remains disabled while the service is suspended.
- Audit findings use validated outcomes and case references internally. SEL012 enforces the typed contracts. HTTP and SQLite retain the same labels.
- No database migration or configuration changes are required from 1.15.15. Replace the complete publish directory and follow the [upgrade checks](recovery.md#backoffice-verification-after-an-upgrade).

## 1.15.17 · Test isolation and coverage gates

- Run isolated domain, application and transport checks in `Gateway.Unit.Tests`. Storage, HTTP, recovery and measurement fixtures live in `Gateway.Integration.Tests`. Update any local scripts that reference the previous test project.
- New regression tests cover policy deadlines, review evidence, version conflicts, dispatch outcomes, catalog reconciliation, MCP and REST contracts, and OpenAPI import limits.
- Windows and Linux CI publish unit and combined coverage reports and enforce the [coverage minimums](../README.md#test-coverage). The combined report includes the gateway host and persistence.
- No database migration or configuration changes are required from 1.15.16. Replace the complete publish directory and follow the [upgrade checks](recovery.md#backoffice-verification-after-an-upgrade).

## 1.15.18 · Unit coverage across all layers

- The unit suite now exercises all six runtime assemblies. New tests cover policy revisions, catalog comparisons, stored data compatibility, authorization, Backoffice request handling, webhook delivery and transport validation.
- Windows and Linux CI enforce [unit line minimums per assembly](../README.md#test-coverage), combined persistence line coverage and combined branch coverage. The unit report now includes the host and persistence. Compare individual assembly rates when reviewing older reports.
- Host registration can be exercised independently of startup. SQL execution, migrations, live HTTP and recovery remain integration tests.
- No database migration or configuration changes are required from 1.15.17. Replace the complete publish directory and follow the [upgrade checks](recovery.md#backoffice-verification-after-an-upgrade).

## 1.15.19 · Persistence and host coverage

- Isolated store tests cover transaction decisions, credential handovers, audit evidence, catalog changes, policy publication and approval queues. A SQLite integration test verifies rollback of both the mutation and its journal entry.
- Host tests exercise MCP identity and cancellation, Backoffice mutations and background worker recovery with controlled timers.
- CI raises the [line coverage minimums](../README.md#test-coverage) for Persistence and Host and checks unit branch coverage independently of the combined report.
- No database migration or configuration changes are required from 1.15.18. Replace the complete publish directory and follow the [upgrade checks](recovery.md#backoffice-verification-after-an-upgrade).
