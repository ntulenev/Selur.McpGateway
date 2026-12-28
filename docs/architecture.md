# Gateway architecture

Selur runs as a single ASP.NET Core process. Kestrel serves the operator console, the administration API and the Streamable HTTP MCP endpoint. SDK-specific types stop at the transport boundary.

| Project | Responsibility | Dependencies within the solution |
| --- | --- | --- |
| Models | Account and project identifiers, tool definitions, grant invariants, audit events | None |
| Abstractions | Application operations and infrastructure ports | Models |
| Logic | Account issuance, service registration, catalog filtering, dispatch and audit | Abstractions, Models |
| Persistence | SQLite transactions, token lookup, protected service secrets, audit storage | Abstractions, Models |
| Transport | Administration contracts, MCP wire conversion and downstream SDK client | Abstractions, Models |
| Selur.McpGateway | Authentication, options validation, DI composition, routes, static browser modules | All runtime projects |
| Analyzers | Error-level source rules for the compiler and IDE | Roslyn only |
| Gateway.Unit.Tests | Domain rules, application behavior, wire contracts, storage boundaries, host registration and request handlers | All six runtime assemblies, with in-memory dependencies |
| Gateway.Integration.Tests | Storage, loopback HTTP, restart and latency checks | Gateway host and runtime projects |

## Backoffice modules

The console composes the directory and editor in the browser. The directory owns common
table helpers. Its resource, permission, audit and review modules render the relevant
views. Audit search state belongs to the active history view so late responses cannot
replace the current export. Account, service and policy editors share one dialog. Closing it
clears the fields and submit handler before the next operation. Token issuance defers
in-page history navigation until dismissal. The one-time token can be copied while
the account list refreshes. A failed refresh leaves the token visible and removes
stale controls until the operator reloads. Sign-out clears the editor immediately.
The gateway enforces access rules and decisions on every request.

The [sample editor](../src/Selur.McpGateway/wwwroot/policy-sample.js) tracks changes
to the inputs within a single live or draft test. A response can update the form only
while both the dialog and submitted inputs are current. The agent inspector clears its
details on dismissal so a queued close event cannot erase a newly opened agent.

## HTTP and storage compatibility

The operator routes map domain values to explicit transport records. The API preserves
the existing property names and nulls, including string registration and version tokens.
`PolicyPoint` distinguishes a registration from a permission version and a tool control
version. SQLite reads those identifiers as typed values. The persistence-only
`PolicyJson` converters keep them as strings in stored proposals, journal entries,
baselines and exceptions. `ApprovalId` identifies a reviewed call and `CredentialId`
identifies an agent credential. Their distinct types prevent accidental substitution
when deciding a review or closing a handover. Both keep the existing 32 hexadecimal
digits in storage and HTTP responses. No database conversion is needed.

## Use-case boundaries

The gateway reads policy through `IRegistry`. Direct edits, identity management, catalog administration,
approvals and evidence queries each have a separate application interface. The authentication handler
uses the account service and the catalog worker uses the catalog service. Both resolve the same
singleton instances as the corresponding administration routes.

`AccountStore`, `CatalogStore`, `ApprovalStore` and `AccessReportReader` own their SQL and map
database rows to domain values. `SnapshotReader` materializes the directory at one instant.
`IRegistryWriter` coordinates audited account, catalog and policy changes. It runs the
mutation, change journal, history capture and proposal consumption in one transaction.
The access report reads a snapshot and usage in the same read transaction. All adapters
share one `IDatabase` instance and writer lock.

`DraftId` identifies a preview and `ProposalId` identifies a saved proposal. The host
maps route GUIDs to these types. Assignments, grants, audit evidence and access reports
share `PermissionVersion`. The persistence converters retain the existing textual IDs.
Role import reads the same versioned file contract used for export, then maps the
declared controls to domain values before comparing them with local tools.

## How a call reaches a service

1. The host checks transport and browser origin. Authentication compares an operator credential or resolves an agent token digest. Policies admit only agent identities to MCP and only the operator to the administration API.
2. The SDK request handler reads the caller from the authenticated identity. The codec creates immutable scalar arguments. Invalid fields and unsupported shapes yield a denied invocation.
3. The application reads a consistent snapshot of service definitions, grants and assignments. Discovery uses only this local catalog. Dispatch resolves a qualified tool name and asks the domain to validate the entire argument set against one matching assignment.
4. A single SQLite transaction rechecks the policy revision and deadline, enforces capacity, consumes any matching approval and records dispatch intent. Only a permitted invocation retrieves the protected key. For MCP services, the adapter opens an isolated SDK session with pooled HTTP connections, sends the unqualified tool name and approved fields, and projects the result into text. It never forwards the inbound authorization header or arbitrary client metadata.
5. The gateway records denied calls locally and finalizes each dispatched call on completion, timeout or cancellation. The timer covers policy evaluation and service execution. The benchmark separately measures full client round trips, including the audit write.

A revocation takes effect for later policy reads. An update does not cancel an in-flight call. Selur commits a correlated pending record before dispatch. If this fails it stops locally. It updates that record after dispatch and marks any remaining pending records as **Outcome unknown** on restart. Operators must reconcile uncertain writes with the source. The gateway does not automatically retry writes.

The single database instance admits one local writer at a time. Each writer holds its lock only for
connection setup and the short SQLite transaction. Readers use deferred transactions. A downstream
exchange runs after the dispatch reservation has committed and released the lock. A busy service cannot
hold the writer while it waits on the network.

Stores use `IStorageTransaction` to materialize query results and apply mutations within the same
transaction. `SqliteSession` owns the connection for store operations. During startup and calls to
the public `IRegistryWriter.Write` API it borrows the caller's transaction. The caller then disposes
the transaction and connection. The unit suite supplies rows and affected counts in memory.
The integration suite checks SQL, migrations and rollback against SQLite.

The host supplies the same `TimeProvider` to catalog polling, webhook delivery and audit retention.
Worker tests advance individual delays explicitly to check retries and cancellation.

## Durable state and trust

The SQLite schema is upgraded transactionally at startup using `PRAGMA user_version`. Unversioned v0.2.1 installations retain their data. Unsupported newer schemas stop startup. Unique keys distinguish accounts, assignments, grants and source-local tool names. Deleting an agent cascades to its assignments. Losing a tool definition cascades to its grants. Updating a grant verifies the current schema in the same transaction. Credentials and catalog changes commit together after successful discovery.

Service credentials live in a dedicated table as ASP.NET Core Data Protection ciphertext bound to the source ID. The key ring is outside the database. Its protection and lifetime are deployment responsibilities. The secret store checks both the source ID and the endpoint before releasing a credential. Discovery
updates verify the observed policy revision before committing. A second administrator's concurrent change
requires a fresh discovery. The administrator chooses trusted downstream destinations. Restrict network egress and protect console access accordingly.

Catalog comparison, confirmation and persistence use the same domain comparison
for JSON schemas. It sorts object members recursively with ordinal ordering,
retains array order and numeric tokens, and falls back to exact text for ambiguous
JSON. Equivalent schemas keep their original bytes so existing template fingerprints
remain valid.

An unchanged registration still needs a current snapshot. The catalog store verifies
the directory revision and registration identity inside the writer transaction. For
a confirmed comparison it also checks the policy suite versions. An identical MCP
catalog updates only the discovery time. Reapplying an identical REST mapping changes
nothing. Neither operation resets monitoring, writes secrets or invalidates reviews.

Only the source, local name, description, schema and input field names are cached from discovery. Operators can schedule read-only catalog comparisons for MCP services. A comparison reports drift and leaves the published catalog and grants unchanged. Review the impact and refresh the service to apply changes. Granting a tool assumes that its implementation respects the declared scope. Operators should avoid unrestricted query parameters for scoped roles.

## Imported services, reviews and delivery

The transport layer reads inline OpenAPI JSON and constructs a validated `RestBinding`. Persistence
stores only the selected definition, destination and protected key. The same gateway and reservation
rules apply to MCP and REST. A write uses the dispatch correlation as its idempotency key. A separate
lookup checks the original registration identity and the destination's declared retention window.
Findings append evidence to the timeline and leave the underlying call outcome intact.

A policy draft compares two domain snapshots. Applying an edit that leaves the target
unchanged returns the original snapshot. The draft keeps only actual changes and their
inverse edits. It rejects a comparison with no changes before replacing the active draft.
An unused role can still change even when no agent gains or loses access.

The writer checks the revision, affected approvals and deadlines inside the publication
transaction. The database commits the new policy and its change record together.
Active permission deadlines must round-trip exactly through Unix milliseconds. The same
domain rule runs for role templates, comparisons and transactions. A reverse draft reuses
the same validation path. Control history records output fields when available. Only a
change in the approval flag can produce a reverse edit for a tool control. This rule
also applies to older entries without recorded fields. Active comparisons are local to
the administrator and host process.

`PolicyWorkspace` captures the revision, registration identities and target generations together.
`PolicyJournal` stores before and after points with the policy change. Saved intent and peer review
events live outside the change sequence. The request owner is bound to the operator registration.
The writer rechecks submitted versions, reviewers, tests, approvals, exceptions and deadlines before
commit. Rollback restores both the request and its policy. MCP template comparison uses approved
local schemas and controls. A baseline pins grant values and source mappings independently of the
monitor that checks upstream catalogs.

When a receiver is enabled, SQLite triggers write notifications inside the approval or outcome
transaction, including interrupted calls recovered at startup. A background worker reserves one attempt,
commits and releases the writer before sending HTTP. The queue checks the destination fingerprint and
current review or investigation state before each attempt. Acknowledgement removes the event. An
interruption can cause duplicate delivery with the same event ID. See the
[receiver contract](releases-1.x.md#150--operator-notifications).

## Build and verification

`src/Directory.Build.props` centralizes the target, version, nullability, warnings and XML documentation. `Directory.Packages.props` pins package versions. `Directory.Build.targets` attaches a netstandard2.0 Roslyn analyzer, exposes the evaluated test flag and clears documentation output for test projects. The analyzer also compiles its own sources through the rule set.

| Error | Enforced boundary |
| --- | --- |
| SEL001 | XML documentation, layout, summary or inherited contract and exact parameter coverage |
| SEL002 | Constructors and methods precede fields |
| SEL003 | Required loggers and guards, including local functions and anonymous functions, and rejection of null logger substitutes |
| SEL004 | Configuration reads confined to composition and DI registration |
| SEL005 | Name nontrivial numbers, including literals inside local calculations. Test data is exempt. |
| SEL006 | One handwritten type per file, including tests |
| SEL007 | Handler dependencies are application interfaces or transport contracts, including local delegates, arrays and generics |
| SEL008 | Public transport contract properties and fields cannot contain domain types, including nested records, collections and child namespaces |
| SEL009 | Check delegate results, direct object returns in mapped lambdas and ASP.NET Core result payloads |
| SEL010 | Require explicit Boolean decisions in transport contracts |
| SEL011 | Keep approval reasons typed in review decisions and audit records |
| SEL012 | Require typed investigation outcomes and evidence references |

SEL012 checks `RecordFinding`, the result and evidence on `Finding`, and the return
type of destination lookups. `FindingOutcome` determines whether an investigation
closes. `EvidenceReference` validates the case identifier before persistence.

SEL011 checks the reason parameter of `Decide` methods that take an `ApprovalId`
first and the `Reason` properties on `Approval` and `Timeline`. The domain value
`ApprovalReason` validates the label. HTTP and SQLite still use strings.

SEL010 checks writable public `bool` properties named `Approve`, `Review` or `Enabled`
in transport contracts, excluding types ending in `Response`. Use `[property: JsonRequired]`
on a positional record parameter or a `required` property. A nullable Boolean can
represent an omitted value when the operation supports that distinction.

SEL009 follows anonymous members, array elements, collection expressions, values
passed to implicit `Add` calls in collection initializers and the argument to
`Task.FromResult` or `ValueTask.FromResult`. It checks return values in
synchronous and async mapped lambdas, including the branches of conditional, switch
and null-coalescing expressions. Reading a model to compute a scalar is allowed.

For local objects, delegates, anonymous types, arrays, generic collections and tasks,
the check follows the initializer when data flow shows no subsequent write in the
block. Reassigned variables, later mutations, custom untyped results and values
erased across arbitrary method calls still need review. JSON compatibility tests
cover access reports, usage, metrics and policy identifiers.

`build/Verify-Rules.ps1` inserts temporary source files and checks compiler diagnostics. Run it separately from normal compilation. Supply `-MSBuild` with the full path to Visual Studio MSBuild to repeat the checks there.

## Immediate policy writes

The backoffice reads `revision` and `asOf` from `GET /api/state`. The latter is the
server observation time for the directory. On `POST /api/assign`, `/api/revoke`,
`/api/grant`, `/api/deny` and `/api/review`, include a condition alongside the
usual fields. For example, an update to an existing permission could use
`"condition": {"revision": 42, "create": false}`. Use `create: true` only for
new assignments and grants. An unrelated policy revision can invalidate an edit.
On HTTP 409, read the current directory and compare the intended change before
submitting again. A client that omits the condition keeps the earlier API behavior
and can still overwrite a concurrent change.

The writer checks the revision and target inside the SQLite transaction before
comparing the requested change with the current permission. An unchanged direct
save leaves the revision, permission identity and recorded usage intact. A new
expiry is a change. Staged publication continues to use its own revision checks.

Control history records the effective field list from the REST binding or MCP
projection at the time of the change. Only an explicit `trustedText: true` records
trusted text. An old empty projection without that marker is inconclusive.

## Registration changes

When managing an agent or service, keep the `revision` from the directory you
displayed. The backoffice includes it as a query parameter, for example
`DELETE /api/agents/atlas?revision=42`. The following operations accept it.

| Target | Operations |
| --- | --- |
| `/api/agents/{agent}` | DELETE the agent or POST to `/suspension/{suspended}`, `/budget/{limit}`, `/rotate` or `/handover` under that path |
| `/api/services/{source}` | DELETE the service or POST to `/suspension/{disabled}`, `/capacity/{limit}` or `/monitor/{minutes}` under that path |
| `/api/refresh` | POST a service refresh with the replacement credential |

The writer checks the revision in the same transaction as the change. Refresh
also checks it before discovery. Finishing or cancelling a handover identifies
the current credential in the path. Operator accounts have a separate lifecycle.
Use the opaque `registration` returned by `GET /api/operators` when calling
`DELETE /api/operators/{name}?registration={registration}`.

These query parameters are optional for existing clients. Omitting them leaves
the operation vulnerable to changes made under the same name. On HTTP 409, load
the current record and ask for confirmation again. Removing a missing agent or
service also returns HTTP 409 and leaves the revision and history unchanged.

The writer checks the stored value after validating the revision and target in the
same transaction. Repeating the current budget, capacity or suspension state skips
the update and change record. Pending and approved calls and staged drafts remain valid.

Scheduling is independent of policy changes. The schedule editor also sends
`expectedMinutes` from the monitor response. Inside a single SQLite write transaction,
the catalog store checks the directory revision, the MCP registration and the original
interval. A missing schedule means zero minutes. An unchanged interval preserves the
worker's due time and any active check. Worker observations never change the interval.
See the [request example](compatibility.md#concurrent-edits).

## Releases

Update the single `Version` property in `src/Directory.Build.props` for each release. Build from the tested merge commit and tag it with `v` followed by that version. The host reads assembly informational version, omits build metadata and exposes the tag through `/version`. The console reads that endpoint. The browser test checks the displayed value against the build property.
