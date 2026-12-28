# Selur feature roadmap after 1.15.0

**Proposed · 1.16.0–1.20.0** · [Current maintenance release](releases-1.x.md#11512--concurrent-edits-and-preview-accuracy)

The 1.15 series is in maintenance. The milestones below describe possible future work.
For features available today, see the [operator guide](../README.md#backoffice).

Can a developer give Codex 30 minutes to read Jira issues in `CORE` without also handing it
the agent's access to `OTHER`, Wiki or status changes? Can an operator later tell exactly
which permissions the task used?

Today [discovery](../src/Logic/Gateway.cs) combines the tools available through all of an
agent's active assignments. The two credentials in a [planned handover](releases-1.x.md#190--planned-agent-token-rotation)
share that access. This sequence introduces an optional, narrower credential for one task.
Existing agents keep their current behavior. The version numbers indicate proposed order.

| Target | Backoffice workflow | Release check |
| --- | --- | --- |
| [1.16.0](#1160-client-setup-and-verification) | Connect a client and verify its inventory | Distinguish successful authentication, an empty list and an outdated list |
| [1.17.0](#1170-task-profiles) | Select and test a subset of one agent's access | A second role cannot fill a gap in the selected grant |
| [1.18.0](#1180-short-lived-task-tokens) | Issue a short-lived token and revoke it independently | A cached call fails after revocation while the ordinary client continues |
| [1.19.0](#1190-task-limits-and-activity) | Limit total dispatches and inspect one task's activity | Two requests for the last slot produce one dispatch |
| [1.20.0](#1200-change-impact-and-reviewed-replacement) | See which tasks a policy edit affects and review replacements | Replacing a role never silently widens an issued token |

## 1.16.0 Client setup and verification

**Start here.** An operator should be able to diagnose an empty tool list without asking
someone to send a token or run a write.

1. **`feature/client-setup`** — Add **Agents → Connect** with the gateway URL, a Codex
   configuration using an environment variable, Selkie setup steps and a generic Streamable
   HTTP example. Show the expected qualified tool names, contributing projects and earliest
   relevant expiry. Use the same effective bindings as discovery. Keep secrets out of
   generated examples, downloads, URLs and browser storage.
2. **`feature/discovery-activity`** — Show the last successful authentication separately
   from the last inventory Selur returned for each credential. Record the timestamp, policy
   revision, tool count and a bounded comparison with the current inventory. Distinguish
   never listed, listed zero tools and changed since listing. Selur cannot observe a client's
   private cache. Offer refresh instructions and links to the relevant grants.

**Exit check** · Connect Codex and Selkie with separate credentials during a planned handover.
Start with an unassigned agent and verify both lists are empty. Grant `jira__read` and refresh
only Selkie. The operator should see which credential listed the tool. Revoke the grant and
verify that Selkie's last list is flagged as stale and a direct call is denied locally.
Setup checks and discovery must cause zero downstream requests, approvals or quota charges.

## 1.17.0 Task profiles

1. **`feature/task-profiles`** — Let a named administrator save a versioned selection for
   one registered agent and one project. Start with up to 32 qualified tools. Select one
   complete assignment and grant per tool. Show exact field restrictions, review requirements,
   output controls and deadlines. Include only MCP tools in the first pilot.
   Keep `global` separate from named projects. Pin the
   [registration and permission versions](../src/Models/Access/PolicyWorkspace.cs).
   Saving a profile changes no live permission and issues no credential.
2. **`feature/task-simulation`** — Compare the agent's ordinary inventory with the proposed
   selection. Run synthetic examples against both and show **Allow**, **Deny** or
   **Require review** with reasons. Reuse the [policy test cases](../src/Models/Access/PolicySuite.cs)
   with separate task expectations. Mark changed dependencies for fresh selection. Keep
   one-off arguments out of saved profiles and history.

**Exit check** · Give `reports` Jira and Wiki reads in `CORE` and a Jira read in `OTHER`.
Save only the `CORE` Jira read. Restart and verify the profile still excludes both alternatives.
For two overlapping transition grants, select the one allowing only `Done`. A separate role
permitting `Closed` must never authorize that value in the simulation. Verify no dispatch
and no change to the live policy revision.

## 1.18.0 Short-lived task tokens

1. **`feature/task-token-lifecycle`** — Let a named administrator issue a token from a
   freshly validated profile version. Show the secret once. Store a verifier and a separate
   public identifier. Cap its UTC deadline at the earlier of 24 hours from issue and the
   first selected permission expiry. Show the issuer, profile, expiry and last use. Allow
   revocation of one token or all task tokens for the agent. Keep issuance disabled until
   the enforcement checks below pass.
2. **`feature/task-token-enforcement`** — Carry the authenticated token identity through
   discovery, direct calls and [dispatch reservation](../src/Persistence/AuditTrail.cs).
   Require the selected binding to remain valid under current policy. Reject stale or
   re-created identities, replaced grants and changed tool contracts. A new role or grant
   cannot expand a token. Enforce existing agent budgets, service capacity, suspension,
   response controls and mandatory review. Bind each tool approval to the requesting task
   token and cap its deadline at token expiry.

**Lifecycle** · Use the token identifier to correlate activity without logging the secret.
A task token works only at `/mcp` and cannot mint another token. A scheduled handover of
ordinary credentials leaves task deadlines intact. Immediate agent rotation or removal
revokes all task tokens. Recheck revocation and expiry in the reservation transaction.
A dispatch already committed may finish. Ending a single task must leave unrelated approvals intact.

**Exit check** · Issue the read-only profile from 1.17.0. Verify that only `jira__read` is
listed, `CORE` succeeds and both `OTHER` and a direct Wiki call fail locally. Then issue two
tokens for the transition profile. An approval obtained with one cannot be consumed by the
other or by the ordinary credential. Revoke one token during a connected session. Repeat at
the exact UTC deadline and after restart. Verify zero downstream traffic for each blocked
call and a successful read by the ordinary client.

## 1.19.0 Task limits and activity

1. **`feature/task-dispatch-limits`** — Offer an optional positive lifetime dispatch limit
   at issuance. Reserve a slot atomically with the existing approval and audit checks.
   Denied, limited and waiting requests use no slots. A committed dispatch counts even
   after a timeout, withheld response or unknown outcome. Keep the counter independent
   of audit retention. Never reset it on reconnect or restart.
2. **`feature/task-activity`** — Open a token's activity from **Agents** or filter
   **Audit log** by its public identifier. Show remaining slots, permitted dispatches,
   local denials, approval references and unresolved outcomes. Link retained calls to the
   specific assignment and grant versions. Provide a redacted export and mark gaps in
   retained evidence. Never include a bearer value, verifier, call body or response.

**Exit check** · Set a limit of three. Complete one read and interrupt a second after
reservation. Restart, then race two reads for the remaining slot. Exactly one reaches Jira.
Purge eligible history and verify the limit remains exhausted, the report marks missing
evidence and the unresolved call remains available for investigation.

## 1.20.0 Change impact and reviewed replacement

1. **`feature/task-policy-impact`** — Extend draft comparisons, selective reversals and
   role corrections with affected profiles and active task counts. Explain which tools
   disappear or require a new selection. Show an alternative role as a suggestion only.
   Keep emergency revocation immediate. Link affected tasks to the resulting revision.
2. **`feature/task-profile-review`** — Let a named administrator propose a replacement
   profile with a side-by-side comparison and fresh task examples. Reuse **Change requests**
   for independent review of the exact version. Recheck both identities, dependencies
   and test versions at publication. Retire the superseded profile's tokens atomically.
   Issuing a replacement secret remains an explicit, separate action.

**Scope** · Peer review covers submitted replacements. Preserve immediate revocation and
existing direct administrative actions. Show this distinction before submission.

**Exit check** · Broaden the selected Jira grant while a narrower token is active. The old
token cannot use the broader grant. Reject self-review and a stale approval after a second
edit. Publish a corrected profile with a different administrator. Only a newly issued token
can use it. Verify the old token stays retired after restart and no tool call was approved.

## Delivery and release checks

- **Order** · Ship client diagnostics independently. Use the same selection logic for simulation
  and enforcement. Release issuance and enforcement together. Add durable counters before
  surfacing task activity, then reuse the profile versions for peer review.
- **Architecture** · Follow the [existing project boundaries](architecture.md). Keep typed
  identities, immutable selections and invariants in Models, use cases behind application
  interfaces in Logic, SQLite transactions in Persistence, wire contracts in Transport and
  DI in the host. Require administrator access to credential details. Preserve existing
  operator permissions and the [1.x contract](compatibility.md).
- **Verification** · Use the [two-service permission matrix](experiments.md#permission-matrix)
  and [client matrix](pilot.md#client-matrix). Exercise ordinary and scoped credentials,
  cached calls, exact deadlines, concurrent requests, restart and retention. Test fresh
  installs, upgrades from 1.0.0, 1.5.0, 1.10.0, 1.15.0 and the previous stable release, plus
  [rollback from backup](recovery.md). Revoke any task credentials restored from an older
  backup before reopening traffic. Measure discovery and task accounting separately
  against the [existing release budgets](roadmap-1.x.md#release-checks-for-every-minor-version).
- **Publication** · Deliver each numbered feature on its own `feature/*` branch with tests
  and English documentation. Merge into `main`, verify Windows and Linux CI, then push the
  annotated SemVer tag for that commit. Check both packages, `/version`, sign-in and the
  Backoffice at desktop and 390-pixel widths. Publish synthetic examples and recovery notes.

Keep 1.15.x available for fixes. Revisit [larger deployment decisions](roadmap-after-1.5.md#decisions-beyond-this-sequence)
when a deployment supplies the evidence described there.
