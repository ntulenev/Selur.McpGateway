# Selur feature roadmap after 1.10.0

**Implemented through 1.15.0** · [Release notes and verification](releases-1.x.md#1110--policy-history-and-selective-reversal)

Continue with the [proposed 1.16.0–1.20.0 roadmap](roadmap-after-1.15.md) for client setup
and task-specific access.

Who gave the reporting agent access to `OTHER`? Can an administrator remove just that
permission without interrupting reports for `CORE`?

[1.10.0](releases-1.x.md#1100--standing-access-reviews) shows which grant authorized a call.
The [editor](../src/Logic/PolicyEditor.cs) now supports persistent proposals and versioned
history alongside temporary comparisons. Administrators can review a proposal together,
reuse a tested role on another installation and detect later differences.

| Target | Backoffice workflow | Release check |
| --- | --- | --- |
| [1.11.0](#1110-policy-history-and-selective-reversal) | Find a policy change and undo selected edits | An unrelated later grant survives the reversal |
| [1.12.0](#1120-saved-proposals) | Save unfinished work and resume it after restart | A stale proposal cannot overwrite a concurrent edit |
| [1.13.0](#1130-peer-review) | Ask a second administrator to review and publish a proposal | The author cannot sign off and two reviewers cannot publish twice |
| [1.14.0](#1140-portable-role-templates) | Import a tested role into an independent installation | An incompatible tool blocks import with zero downstream requests |
| [1.15.0](#1150-policy-drift-and-reconciliation) | Compare a role with an approved baseline | A local exception stays intact while a different permission is corrected |

The following sections preserve the scope and acceptance checks for each release.

## 1.11.0 Policy history and selective reversal

**First pilot** · Grant `jira__read` to `reporting` and assign that role to `reports` in `CORE`.
In one publication add the same membership in `OTHER` and a Wiki grant for a different role.
Restart Selur. From a permitted Jira call in `OTHER`, find the assignment change, preview
its removal and keep the Wiki grant.

1. **`feature/policy-history`** — Add **Operators → Policy history** with cursor paging and
   filters for actor, revision, agent, role and tool. Record before and after values for assignment,
   grant, expiry and human approval edits in the same transaction as the change. Cover immediate
   edits and draft publications. Link the affected permission versions, suite results and available
   access review evidence. Distinguish the revision evaluated by a call from the earlier change
   that created its grant. Show only surviving evidence for older or purged revisions.
2. **`feature/selective-reversal`** — Let an administrator select up to 32 recorded targets
   and stage their inverse through the [draft workflow](releases-1.x.md#130--policy-change-review).
   Match the recorded state after the change, including the version of each affected target.
   Track agent and service registrations so a re-created account or source cannot inherit
   old access by name. Block conflicting targets, expired permissions, changed schemas and
   mandatory review downgrades. Keep credentials, account deletion and catalog replacement
   outside reversal.

**Exit check** · Make a separate change to another role after the publication. Reverse only
`OTHER`. Verify one permitted `CORE` read, zero downstream traffic for `OTHER` and both
unrelated changes intact. Repeat after changing the selected assignment in another session.
The comparison must identify the conflict and leave live access unchanged.

## 1.12.0 Saved proposals

1. **`feature/saved-proposals`** — Add **Save proposal** to ordinary, access review and reverse
   drafts. Persist the intended edits, base revision, target versions, author and source references.
   Bind ownership to a stable operator identity that changes when an account is re-created.
   Give each named administrator a private list with open, rename and discard actions. Use a
   proposal version to prevent two tabs from overwriting each other. Bound abandoned drafts
   by count and age. Never persist one-off simulation inputs or a reusable publication token.
2. **`feature/proposal-comparison`** — On resume, show the original, current and proposed values
   side by side. Flag replacements and deletions. Require explicit resolution before comparing
   again. Recompute effective access, evidence, approval impact and saved tests from current state.
   Start a fresh comparison with the existing ten-minute maximum and earlier expiry rules.

**Exit check** · Save an access review, restart and let a second administrator shorten the
selected grant. Resume the proposal. The new deadline must be visible and preserved until the
author explicitly revises the proposal. Saving and discarding work must leave the live policy
revision, waiting calls and quota unchanged. Revoke and re-create the author's account under the
same name and verify it cannot inherit private proposals.

## 1.13.0 Peer review

1. **`feature/proposal-inbox`** — Let the author submit an immutable proposal version to
   **Access → Change requests**. A different named administrator can inspect the exact edits,
   effective access, examples and expiring call approvals, then request changes or decline.
   Allow the author to withdraw. Keep this inbox separate from **Approvals** for tool calls.
2. **`feature/reviewed-publication`** — Offer **Approve and publish** after a fresh comparison.
   In one transaction verify both operator identities and permissions, the
   submitted version, reviewed policy revision, catalog, suite versions, deadlines and pending
   approvals. Record the author, publisher and resulting revision together. A changed comparison
   requires resubmission. Record review activity separately from live policy edits.

**Scope** · Peer review applies to submitted proposals. Existing direct edits, emergency
revocation and personal drafts keep their 1.x behavior. Show that scope at submission.
The shared bootstrap identity, Reviewer and ReadOnly accounts cannot sign off on policy changes.

**Exit check** · Reject self-approval, a revoked reviewer and a changed required test. Have two
eligible administrators publish the same fresh request concurrently. Exactly one publication
and one revision must survive restart. No tool call is approved by this workflow.

## 1.14.0 Portable role templates

1. **`feature/role-template-export`** — Export one role's selected MCP grants as a versioned JSON
   file with qualified tool names, expected input contracts, field restrictions, absolute expiry,
   review requirements and output controls. Include a synthetic example. Show the exact file
   before download because allowlists can contain private values. Exclude credentials, URLs,
   agent assignments, operator identities, real calls, approvals and audit history.
2. **`feature/role-template-import`** — Start with up to 32 MCP grants per local file.
   Map sources to existing registrations and choose a local role. Reject duplicate targets,
   unsupported versions, expired grants and mismatched tool, review or output contracts.
   Treat tool controls as prerequisites because changing them would affect other roles.
   Show every affected local agent and project, including existing members of the chosen role.
   Stage selected edits as a proposal and run the destination's tests. Omitted grants stay
   untouched.

**Exit check** · Move a reporting template between two isolated installations with different
source names and credentials. Change the destination schema and verify that preview explains
the mismatch without network traffic or policy changes. Restore compatibility and publish
through peer review. Import the same file again and verify zero edits and unchanged grant
versions. An unassigned agent must still see no tools.

## 1.15.0 Policy drift and reconciliation

1. **`feature/role-baselines`** — Let an administrator pin a published local role as a named,
   versioned baseline, including the resolved template mappings when applicable. Compare current
   grants and control settings on demand. Distinguish added, removed, broadened, narrowed, expired
   and incompatible entries. Label mixed changes for manual inspection. Link retained changes
   to their authors. Keep upstream [catalog monitoring](releases-1.x.md#180--mcp-catalog-monitoring)
   separate from changes to local permissions.
2. **`feature/drift-reconciliation`** — In **Access → Role comparison**, select differences
   to correct through a tested proposal. Record a local exception with an owner, reason code and
   UTC review deadline against an exact baseline and observed permission version. A different
   change or elapsed deadline returns the item to review. Replacing a baseline requires explicit
   confirmation and preserves its history.

**Exit check** · Pin a role that permits only `Done` on the synthetic MCP tool `jira__transition`
and requires approval. Broaden the grant to any status and add a temporary Wiki grant.
Record an exception for the Wiki grant with a review deadline before the grant expires.
Correct only the transition. Verify that `Closed` is denied locally,
`Done` still requires human approval and the Wiki grant survives. Advance the clock past the
exception review deadline. The difference must reappear without extending or revoking access.
Never recreate a missing grant automatically after an emergency revocation or catalog change.

## Delivery and release checks

- **Sequence** · Start with history, then reuse the same version checks for proposals and peer
  review. Template import needs saved proposals. Baselines can also cover roles created locally.
  Keep 1.10.x available for fixes. Preserve the [deferred deployment decisions](roadmap-after-1.5.md#decisions-beyond-this-sequence)
  until a real deployment supplies the evidence described there.
- **Boundaries** · Follow the [architecture](architecture.md). Keep policy invariants in Models,
  use cases behind application interfaces, storage and migrations in Persistence, JSON contracts
  in Transport and DI in the host. Keep proposal bookkeeping separate from the
  [live revision](../src/Persistence/Sql.cs). Restrict detailed history, templates and proposals
  to authorized administrators. Retain the existing operator summaries. Exclude credentials,
  call bodies and results from new records. Apply retention to historical details and make
  missing evidence explicit. Preserve the [1.x contract](compatibility.md).
- **Verification** · Exercise fresh installs, upgrades from 1.0.0, 1.5.0, 1.10.0 and the previous
  stable version, plus [rollback from backup](recovery.md). Run Windows and Linux CI, desktop
  and 390-pixel Chromium workflows, the [client matrix](pilot.md#client-matrix) and the
  [two-service permission checks](experiments.md#permission-matrix). Measure history growth and
  comparison latency separately from the [dispatch budgets](roadmap-1.x.md#release-checks-for-every-minor-version).
- **Publication** · Deliver each numbered feature on its own `feature/*` branch with tests and
  English documentation. Merge into `main`, verify both operating systems, then push the annotated
  SemVer tag for that commit. Check both packages, `/version`, sign-in and the Backoffice.
  Publish synthetic examples, screenshots, measured results and recovery notes with each release.
