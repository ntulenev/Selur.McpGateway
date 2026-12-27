# Selur feature roadmap after 1.5.0

**Proposal for 1.6.0–1.10.0** · Why could the development agent read a Jira issue but fail
to change its status? Today's [timeline](../src/Models/Audit/Timeline.cs) can show a denial
and a reviewer's decision, but it does not identify which access rule blocked the call.
Capture the reason at the time of the decision, then let an administrator test a correction
before publishing it. Keep the agent's response and the downstream request count unchanged.

The [1.5.0 baseline](releases-1.x.md) includes policy drafts, temporary grants, human review,
MCP and selected REST tools, investigation timelines and operator notifications. The milestones
below are proposed in priority order. They carry no calendar commitments.

| Target | Backoffice outcome | Release check |
| --- | --- | --- |
| [1.6.0](#160-explain-access-decisions) | Explain a denial even after the policy changes | The historical reason survives a restart and stays private to operators |
| [1.7.0](#170-test-policy-changes) | Check a draft against saved examples | A change that opens another project fails a required check before publication |
| [1.8.0](#180-detect-catalog-changes) | Spot a changed MCP tool before refreshing its catalog | A scheduled comparison changes no grants and calls no tools |
| [1.9.0](#190-rotate-agent-credentials-in-stages) | Move a client to a new token without a coordinated restart | The old token stops working at the deadline, including after a gateway restart |
| [1.10.0](#1100-review-standing-access) | Review long-lived assignments and withdraw selected access | A reviewer can trace each proposed removal to evidence and a tested draft |

## 1.6.0 Explain access decisions

**First pilot** · Give the development agent access to `jira__transition` in `CORE` for `Done`.
Attempt `Closed`. Open **Audit log → Timeline** and compare the recorded decision with
**Access → Test access** after granting `Closed`. The original denial should remain visible
beside the new permission. Show the policy revision and evaluation time for each result.

1. **`feature/access-reasons`** — Return a typed decision from the existing
   [policy evaluation](../src/Models/Access/DirectorySnapshot.cs). Reuse it for live calls,
   previews and drafts. Distinguish suspension, expiry, missing grants, project mismatch,
   invalid input and disallowed values. Define a consistent reason when several grants fail.
   One complete grant must still cover the entire call.
2. **`feature/decision-history`** — Save the evaluated revision and a controlled reason code with
   the audit event. On a match, retain stable identifiers for the assignment and grant versions
   that authorized the call. Identify a later reservation refusal separately, including a changed policy,
   quota or pending review. Show the recorded evidence and a link to a fresh simulation.
   Leave older rows marked **Reason unavailable**. Never reconstruct their cause from live policy.

Use the [two-service fixture](experiments.md#permission-matrix) with an independent starting policy
for each row. For the split-grant case, give one role permission for `Done` in `CORE` and another
for `Closed` in `OTHER`. Neither role permits `Closed` in `CORE`.

| Synthetic attempt | Operator sees | Additional HTTP requests to Jira and Wiki combined |
| --- | --- | ---: |
| Reporting agent calls the hidden transition | No applicable grant | 0 |
| Development agent substitutes `OTHER` | Project mismatch | 0 |
| Development agent requests `Closed` | Value outside grant | 0 |
| Agent with split grants requests `Closed` in `CORE` | No complete grant | 0 |
| Development agent requests `Done` with review enabled | Awaiting review | 0 |

**Exit check** · Approve the final request and retry it once. Verify one Jira tool invocation,
the exact authorizing grant and zero Wiki traffic. Repeat the matrix after restart.
Keep hidden tools and unknown names indistinguishable to agents. Check that raw arguments,
rejected values, unknown tool names and credentials stay out of new records, exports, logs and
notifications. Simulations must create no approvals, consume no quota and send no downstream requests.

## 1.7.0 Test policy changes

Today an administrator can [test a single sample](releases-1.x.md#130--policy-change-review).
Make the reporting and development examples repeatable each time someone edits a role.

1. **`feature/policy-test-suites`** — Let administrators maintain versioned sets of synthetic
   examples in **Access**. Each case names an agent, qualified tool, project, flat test inputs
   and expected policy result of **Deny**, **Allow** or **Require review**. Offer a bounded
   JSON format with a checked-in example. Keep the fixtures separate from real call bodies.
2. **`feature/draft-checks`** — Run the same suite against the active and proposed revisions.
   Show changed results and the 1.6 reasons. Allow an administrator to mark a suite as required
   for draft publication. Run both revisions at the same instant without reserving a call.
   Recheck the suite version, policy revision, catalog and deadlines when committing.
   Record the suite version and result with the change.

**Exit check** · Require the reporting agent to read `CORE` and deny it a read in `OTHER`.
Add an unintended `OTHER` assignment. The required denial now fails, publication
stops and the live revision stays unchanged. Correct the draft, publish and compare the real
client results with the preview. Change a case from another session and reject the stale result.
Run the same checks for reverse drafts. Existing immediate edits and emergency revocation stay
available. Make the scope of required checks explicit in the UI.

## 1.8.0 Detect catalog changes

An upstream MCP service can change between manual discoveries. Extend the existing
[catalog comparison](../src/Logic/Administration.cs) so operators can see when the published
definition was last checked and which roles a refresh would affect.

1. **`feature/catalog-monitor`** — Offer an opt-in schedule per trusted MCP source. Bound
   concurrency, timeouts and retry frequency. Track the last attempt and last successful
   comparison separately. Skip disabled services. Store observations outside the policy revision
   so a scan cannot expire pending approvals. Keep OpenAPI imports local and manual.
2. **`feature/catalog-review`** — In **Services**, show added, removed and changed tools,
   affected roles and the 1.7 cases that reference them. Group repeated observations of the
   same change. Require an administrator to confirm the exact comparison. Fetch again before
   applying and stop if the definition or local revision changed.

**Exit check** · Change a synthetic tool schema, repeat the scan and take the source offline.
Show one outstanding difference and a separate failed check. Count discovery requests separately
from tool invocations. Verify zero tool calls, unchanged grants and no automatic publication.
Restore the service, then change the schema between preview and confirmation. Reject the stale
preview. After a fresh confirmation, changed tools require new grants and unrelated tools retain theirs.
An observation alone cannot guarantee that a remote implementation still behaves as advertised.

## 1.9.0 Rotate agent credentials in stages

The current [rotation operation](../src/Persistence/Registry.cs) replaces the agent token immediately.
Keep that action for urgent revocation. Add an optional handover for planned client updates.

1. **`feature/agent-token-handover`** — Allow an administrator to issue one replacement token
   with a bounded overlap and explicit UTC deadline. Reveal it once. Persist only verifiers,
   opaque credential IDs and lifecycle metadata. Both credentials resolve to the same agent,
   assignments, suspension state, quota and approval rules.
2. **`feature/credential-activity`** — Show the last successful use of each credential under
   **Agents → Manage**. Let the administrator finish early or cancel before the deadline.
   Audit each action. Immediate rotation invalidates both prior credentials. Once retired, an old
   token cannot be reactivated by cancellation. Leave operator and downstream keys out of scope.

**Exit check** · Update one of two synthetic clients, restart midway and advance the policy clock
to the deadline. The old token must fail on the next authenticated request. The replacement keeps
the same permissions. Race both clients against one approved write and verify a single dispatch.
Repeat with suspension and emergency rotation. Check the [client matrix](pilot.md#client-matrix)
and document which clients require a reconnect to load the new token.

## 1.10.0 Review standing access

An administrator wants to remove an old assignment without interrupting reporting. Use recorded
decisions and the draft checks to show what could change before any permissions are withdrawn.

1. **`feature/access-review-report`** — Show active assignments, grants, expiry and the last
   observed permitted dispatch in a selected period. Count usage against the actual matching
   assignment and grant revision. Keep overlapping grants and re-created identities distinct.
   Distinguish the matching grant from other grants that could also have allowed the request.
   Label incomplete history, including calls recorded before attribution and gaps from retention.
2. **`feature/access-review-drafts`** — Let an administrator select removals or shorter deadlines
   and stage them through the existing draft workflow. Show alternative grants that preserve access,
   affected pending reviews and the 1.7 test results. Keep evidence and publication history linked.
   Never revoke automatically because usage is missing.

**Exit check** · Give one agent two ways to read `CORE`. Removing one role preserves the read.
Removing the other fails a required reporting case. Purge old history and verify that missing
evidence is labelled. A concurrent role edit must force a fresh comparison. A read-only operator
can inspect the report and cannot publish changes.

## Sequencing and release checks

- **Dependencies** — Build 1.7 on the 1.6 decision model. The scheduled scan can proceed independently,
  while the review screen reuses the saved cases. Token handover is independent of catalog work.
  Start standing-access reviews only when attribution and retention coverage can be demonstrated.
- **Maintenance** — Reserve 1.5.x for compatible fixes. Include the
  [signed-out review link test](../tests/e2e/transition.spec.js) from
  [verified main](https://github.com/ntulenev/Selur.McpGateway/actions/runs/52106749611) in the next
  release. Verify both operating systems on the release commit before tagging and confirm both
  packages afterward. Keep the published 1.5.0 tag intact.
- **Delivery** — Use separate `feature/*` branches and the existing [architecture](architecture.md).
  Keep policy decisions in Models, use cases in Logic, SQLite in Persistence and DI in the host.
  Merge into `main`, push annotated SemVer tags and verify the version at `/version`, on sign-in
  and in the Backoffice. Publish English documentation, synthetic examples and test results.
- **Compatibility** — Repeat the [minor release checks](roadmap-1.x.md#release-checks-for-every-minor-version).
  Include fresh installation, upgrades from 1.0.0, 1.5.0 and the previous stable release, and
  [rollback from backup](recovery.md). Run Windows and Linux CI, desktop and narrow-screen browser
  workflows and the two-service denial matrix. Use the [pilot budgets](pilot.md) and report
  repeated measurements, including slow runs. Measure scheduled discovery separately.

## Decisions beyond this sequence

Keep the [1.x compatibility contract](compatibility.md). Revisit the following proposals when
there is evidence from a deployment. A breaking change needs a separate major-version proposal
with migration and rollback steps.

| Proposal | Evidence that would move it forward |
| --- | --- |
| Signed webhooks or multiple receivers | A receiver contract that needs sender verification or routing, with a plan for key rotation and duplicate deliveries |
| Nested argument policies | A real operation whose project boundary cannot be represented by flat fields and fixtures for missing, repeated and conflicting values |
| External identity | A deployment that needs centralized sign-in or revocation and an existing provider available for a pilot |
| Multiple gateway instances | A measured availability or throughput gap and a two-host proof of shared reservations, single approval consumption and crash recovery |
| Tenant isolation | Independent administrators with documented ownership boundaries for credentials, policy, audit and recovery |
