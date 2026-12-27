# Selur feature roadmap after 1.0.0

**Proposal** · Start with one read-only OpenAPI operation. A reporting agent should be able to read a
project summary from a service that has no MCP server, using its existing Selur connection and role.
Keep the first experiment small enough to discard if project boundaries cannot be enforced.

[1.0.0](release-1.0.0.md) already includes temporary grants, human approval, quotas and response
filtering. The next releases reuse those controls. Version numbers indicate the proposed order.
If the OpenAPI experiment stops, move call investigation forward. Notifications can ship as soon as
the investigation workflow is available.

| Target | Operator outcome | Decision before release |
| --- | --- | --- |
| [1.1.0](#110-read-only-openapi-tools) | Connect a read-only REST operation from **Services** | Do REST tools enforce the same access rules as MCP tools? |
| [1.2.0](#120-call-investigation-and-reconciliation) | Follow an approval through dispatch and resolve uncertain writes | Can an operator resolve an incident without replaying the call? |
| [1.3.0](#130-policy-change-review) | See who gains or loses access before publishing a change | Does the preview match the permissions after publication? |
| [1.4.0](#140-approved-openapi-writes) | Enable a reviewed write on one supported API | Can the destination prevent duplicate effects and report the outcome? |
| [1.5.0](#150-operator-notifications) | Receive timely alerts for reviews and unresolved calls | Can alerts reach operators without exposing call data or delaying dispatch? |

Keep **1.0.x** for compatible fixes and maintenance as needed. A fix for data loss, unintended access,
credential exposure or duplicate dispatch takes precedence over planned features.

## 1.1.0 Read-only OpenAPI tools

**First experiment** · Use a synthetic service with `GET /projects/{project}/summary`. Expose it as
`tracker__summary` alongside the existing Jira and Wiki tools. Give the reporting agent access to
`CORE` and return only `project` and `openCount`. Count all HTTP requests at the service boundary.

1. **`feature/openapi-read-spike`** — Map one local OpenAPI fixture to a flat tool definition. Implement
   the adapter behind [IToolServer](../src/Abstractions/Ports/IToolServer.cs). Use the existing
   [gateway](../src/Logic/Gateway.cs) for policy, reservations, credentials and audit. Prove one allowed
   read and zero requests for denied calls before building the import UI.
2. **`feature/openapi-import`** — Let an administrator upload a bounded JSON definition, select an
   eligible GET operation and explicitly bind its project field, destination and response fields.
   Show why unsupported operations are excluded. Reject external references, ambiguous names and
   mappings that let input select a host. Never send credentials during document parsing.
3. **`feature/openapi-catalog`** — Preview the resulting tools and affected grants in **Services**.
   New tools start closed. A change to the method, route, project binding, input constraints or output
   selection requires fresh grants even when the tool name and input schema stay the same.
   A failed import preserves the working catalog. Existing MCP registrations keep their behavior.

| Pilot action | Expected result | Additional requests to the REST service |
| --- | --- | ---: |
| List tools | Only permitted tools appear in discovery | 0 |
| Test access to another project | Preview shows a denial | 0 |
| Read the assigned project | Return the two selected fields | 1 |
| Call a hidden operation or substitute another project | Deny locally | 0 |
| Revoke the grant, then call the cached name | Deny locally | 0 |
| Read a response missing a selected field | Record **Response withheld** | 1 |
| Change only the route, then call under the old grant | Deny until reviewed | 0 |

Rotate the service credential without changing the agent configuration. Check that synthetic keys and
unselected values never appear in agent output, audit exports or logs. If a safe mapping requires
interpreting free-form query text, leave that operation unsupported.

## 1.2.0 Call investigation and reconciliation

An approved status change times out. Today an operator must compare the [audit record](../src/Persistence/AuditTrail.cs)
with the destination manually. Make that investigation traceable for existing MCP services even if the
OpenAPI pilot stops.

- **`feature/call-timeline`** — Link the review reference, decision, dispatch correlation ID, service
  and outcome in **Audit log**. Distinguish a local denial, an upstream failure, a withheld response
  and an interrupted dispatch. Show only recorded evidence for older calls.
- **`feature/outcome-reconciliation`** — Add an unresolved queue. After checking the destination,
  an administrator can append a finding of **Applied**, **Not applied** or **Still unknown**, with a
  constrained evidence reference, actor and timestamp. Preserve the original outcome. Keep unresolved
  records through retention. Recording a finding never calls a tool or restores a consumed approval.

**Release check** · Extend the [interruption test](../src/Gateway.Tests/AuditTests.cs). Stop after a
synthetic service commits a change, restart Selur, record the finding and restart again. Verify one
remote change, the original event and the finding. Reject a read-only operator's attempt to resolve it.

## 1.3.0 Policy change review

An administrator wants to remove `jira__transition` from the development role without disrupting reporting.
Extend **Test access** beyond a single call against the live policy.

- **`feature/policy-drafts`** — Stage changes to assignments, grants, expiry and review requirements.
  Compare effective access by agent, project and tool. Show which pending approvals would expire.
  Evaluate sample calls against both revisions using the same domain rules, with no downstream traffic.
- **`feature/policy-publish`** — Publish the reviewed change and its audit entry in one transaction.
  Require a fresh comparison if the catalog or policy changed. Offer a reverse draft that the operator
  must review again. Never restore revoked credentials or silently reactivate expired permissions.

**Release check** · Use two administrators and two agents. Verify that a stale draft cannot overwrite
a concurrent revocation. After publication the affected agent's cached call must fail locally, the
reporting agent must still read and the actual permissions must match the preview after restart.

## 1.4.0 Approved OpenAPI writes

**Conditional on 1.1–1.3** · Pilot a single status transition only with a destination that supports
idempotency keys and an independent outcome lookup. Keep other imported operations read-only.

- **`feature/openapi-write-binding`** — Require an explicit mapping, a reviewed grant, a constrained
  target status and human approval. Bind the decision to the exact operation, project, arguments,
  mapping and policy revision. A mapping change invalidates the approval.
- **`feature/write-recovery`** — Persist the operation reference before dispatch. Let the operator
  check the same reference at the destination from the investigation screen. Never automatically
  retry an uncertain write. Document how long the destination retains its idempotency records.

**Release check** · Race two retries against one approval, drop the successful response and restart.
Verify one dispatch, one remote effect and a traceable outcome. A changed project, status or mapping
must produce zero dispatches under the old approval. If the destination cannot prove the outcome,
keep write support experimental and proceed with notifications independently.

## 1.5.0 Operator notifications

Reviewers should learn about pending approvals before the review window closes. Operators should
learn when an interrupted write still needs investigation. This work depends on the 1.2 timeline.

- **`feature/operator-alerts`** — Add counts for pending and expiring reviews to **Approvals** and
  unresolved calls to **Audit log**. Link to the relevant item and recheck permissions when opening it.
- **`feature/notification-delivery`** — Pilot one opt-in webhook destination configured by the host.
  Deliver a reference and event type through a durable queue. Exclude credentials, arguments and
  results. Require console sign-in for decisions. Bound retries and show delivery failures.

**Release check** · Disconnect the receiver during a review, restart Selur and reconnect it. Verify
that calls still complete, duplicate deliveries share one event ID and an expired or revoked review
cannot be approved from a stale notification.

## Decisions that need deployment evidence

| Request | Evidence needed before scheduling |
| --- | --- |
| Nested argument policies | A real operation whose scope cannot be expressed with flat fields, plus tests for missing, repeated and conflicting values. |
| External identity | A deployment that needs centralized sign-in or revocation. Pilot an existing identity provider before considering a built-in OAuth authorization server. |
| Multiple gateway instances | A measured availability or throughput requirement. First prove shared reservations, approval consumption and crash recovery across two hosts. |
| Tenant isolation | A deployment with independent administrators and data ownership. Define isolation for credentials, policy, audit, backup and restore before sharing storage. |

Keep the [1.x contract](compatibility.md) additive. A change that breaks existing clients, deployment
defaults or required API meanings needs a major-version proposal and migration plan.

## Release checks for every minor version

- Deliver each feature through its own `feature/*` branch with tests and English documentation.
  Merge into `main` and verify the release tag at `/version`, on sign-in and in the backoffice.
- Rehearse a fresh install, upgrade from 1.0.0 and the previous stable version, and
  [rollback from backup](recovery.md). Run Windows and Linux CI, desktop and narrow-screen browser
  workflows, and the [client matrix](pilot.md#client-matrix).
- Repeat the [two-service denial tests](experiments.md#permission-matrix) and [performance pilot](pilot.md).
  On the reference host require zero unexpected errors or extra dispatches, paired p95 overhead below
  50 ms, mixed p95 below 100 ms and recovery below 10 seconds. Measure new adapters separately.
- Publish synthetic examples, results, limitations and any migration steps alongside the release notes.
