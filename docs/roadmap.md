# Roadmap to Selur 1.0.0

**Proposed scope** · One self-hosted gateway, one SQLite database and trusted Streamable HTTP MCP services.
An operator can connect a service, delegate limited access to Codex, Selkie or a custom agent, review sensitive
writes, revoke access and identify calls that need investigation after a failure. The first stable contract covers tools
with flat scalar inputs and text results.

The milestones below describe future work. Version numbers indicate delivery order. Each milestone needs
evidence from a running gateway before release. Deliver each feature through a separate `feature/*` branch,
merge into `main` and verify the SemVer tag against the published UI for each release.

## Starting point · v0.2.1

Selur already filters discovery, checks every call against current grants, separates service credentials
from agent tokens, and provides a [backoffice](../README.md#backoffice) for access and call history.
The [two-service experiment](experiments.md) is the regression baseline. Keep its reporting and development
agents, identical tool names on different services, key rotation and project substitution checks.

Start with recovery because [database initialization](../src/Persistence/Database.cs) only creates missing tables.
New persistent features need versioned upgrades and a tested way back to a working installation. Operators also
need to suspend access without deleting assignments. The next priority is audit reliability.
[Dispatch](../src/Logic/Gateway.cs) appends an audit record after execution. A crash after a remote write
can leave the operator unsure whether another attempt would duplicate the change.

## Delivery sequence

| Milestone | What operators gain | Required evidence |
| --- | --- | --- |
| [0.3.0](#030-recovery-and-emergency-controls) | Upgrade safely, suspend an agent and rotate its token | Restore a v0.2.1 installation and revoke access in a connected client |
| [0.4.0](#040-operator-identity-and-audit) | Identify who changed access and investigate interrupted calls | Recover an interrupted write without replaying it |
| [0.5.0](#050-temporary-access-and-policy-preview) | Grant time-limited access and test a decision before saving | Prove expiry and preview agree with live enforcement |
| [0.6.0](#060-human-approval-for-writes) | Review a sensitive operation before it reaches a service | One approval permits at most one matching dispatch |
| [0.7.0](#070-quotas-and-response-controls) | Limit usage and control what the agent receives | Verify concurrent limits and blocked output with synthetic data |
| [0.8.0](#080-service-operations) | Manage service changes, monitor failures and bound audit growth | Rehearse an outage and a schema change |
| [0.9.0](#090-compatibility-and-pilot) | Install, upgrade and diagnose the supported configuration | Publish client results and recovery measurements |
| [1.0.0](#100-release-checklist) | Rely on a documented compatibility policy | Pass the release checklist on a tagged candidate |

## 0.3.0 Recovery and emergency controls

Build these features in order. Each branch includes its tests and documentation.

1. **`feature/storage-migrations`** — Version the SQLite schema. Test a new installation, migration of a
   populated synthetic v0.2.1 database, repeated startup and an interrupted upgrade. Refuse an unknown newer
   schema without modifying it.
2. **`feature/restore-drill`** — Document how to stop the service, back up the database and Data Protection
   key ring together and restore them on a clean host. Verify existing tokens, grants, audit history and an
   authenticated downstream read. Exercise rollback using the pre-upgrade backup and previous binary.
3. **`feature/agent-lifecycle`** — Add **Suspend**, **Resume** and **Rotate token** to Agents. Show affected
   assignments before confirmation. Reveal the replacement once, invalidate the old token immediately and
   preserve assignments. A suspended agent stays suspended through rotation and restart.
4. **`feature/release-checks`** — Run the [development checks](../README.md#development) in CI on clean
   Windows and Linux workers. Verify the published version against the tag and retain test results for each build.

To verify the release, suspend the development agent while its client is connected. Its next call makes zero
downstream requests. Rotate and resume it. Only the replacement credential can perform its original permitted
action. The reporting agent remains unaffected.

## 0.4.0 Operator identity and audit

- Introduce individually revocable operator identities with administrator, reviewer and read-only permissions.
  Provide a migration path from the shared operator token and a documented recovery procedure.
- Record access changes with actor, target, time and a safe summary in the same transaction as the change.
  Add a correlation ID and durable pending record before dispatch. Show incomplete calls as **Outcome unknown**
  after recovery. Keep credentials and full payloads out of history.
- Verify that a read-only operator cannot mutate policy through the API. Simulate an audit store failure
  before dispatch and a crash after a synthetic remote write. The first blocks dispatch. The second leaves
  a traceable record and triggers no automatic retry.

## 0.5.0 Temporary access and policy preview

Add optional UTC expiry to assignments and grants. Show remaining time in **Effective access** and warn
before an edit removes access. Add a **Test access** form for an agent, tool, project and sample arguments.
The server must use the same domain rules for preview and execution. Preview never opens a downstream session.

Validate scalar types and supported schema constraints before dispatch. Flag incompatible tools in the catalog
and keep them closed. For example, a string containing `"true"` must fail when a tool requires a Boolean.

Use a controllable clock to check before, at and after expiry, including after restart. A cached tool name
cannot bypass expiry. Where a second valid grant exists, show the complete grant that still permits the call.
Never combine partial permissions across roles.

## 0.6.0 Human approval for writes

Mark selected tools as requiring review. Return a pending reference immediately and display a redacted
summary in an **Approvals** inbox. An authorized reviewer can approve or reject with a reason. Approval
permits a single matching retry by the same agent before a deadline. Bind it to the service, tool definition,
project, exact arguments and policy revision. Recheck current permissions when consuming it.

Test two concurrent retries, changed arguments, expiry, rejection, revocation and schema changes. Only one
unchanged, authorized retry may reach the service. An uncertain outcome needs investigation before a new write.

## 0.7.0 Quotas and response controls

- Configure per-agent request budgets and per-service concurrency caps. Display usage and retry timing.
  Under concurrent load, requests over the limit must stop locally. A slow service must leave capacity for others.
- Bound response size and allow operators to select approved fields from structured results before converting
  them to text. Withhold an unexpected result shape when a filter is required. Keep unrestricted free text
  an explicit decision for trusted tools.
- Test mixed text and structured responses, missing fields, oversized replies and synthetic secret markers.
  Distinguish **Response withheld** from **Call denied** so operators know whether a write may have run.

## 0.8.0 Service operations

Add service suspension and removal, last successful discovery, and a catalog diff showing affected grants.
Verify that a failed refresh preserves the last working registration and a changed tool stays closed until
reviewed. A disabled source must disappear from discovery and refuse direct calls.

Add readiness, per-service latency and failure metrics, paginated audit search beyond the current 200 calls,
redacted export and configurable retention. Simulate a service outage. Confirm that healthy services still
work, that the operator can identify the failing source, and that retention preserves unresolved operations.

## 0.9.0 Compatibility and pilot

- Freeze the proposed MCP subset, administration API, configuration keys, upgrade policy and supported hosts.
  Publish a tested version matrix for Codex, Selkie and an SDK client. Record any manual reconnect steps.
- Run a synthetic pilot on Windows and Linux with a fresh install and an upgrade. Include keyboard and
  narrow-screen backoffice flows, service key rotation, concurrent reads and writes, revocation and recovery.
- Repeat the [paired latency measurement](experiments.md#read-latency). Publish the hardware, concurrency,
  duration, p95 overhead, error rate and recovery time. Set the release performance budget before candidate
  testing using this pilot. The original serial loopback result alone cannot predict concurrent capacity.

## 1.0.0 Release checklist

Cut a `v1.0.0-rc.1` candidate from merged feature branches. Resolve any failed gate and repeat the affected
checks on the next candidate. Tag `v1.0.0` only after all of the following hold.

- [ ] CI passes the [build and test suite](../README.md#development), analyzer probes, cleanup safety checks,
      browser workflows and a clean publish on every supported host.
- [ ] All supported clients pass discovery, allowed calls and revocation. Hidden tools, wrong projects,
      expired grants and unapproved operations produce zero downstream requests.
- [ ] Reviewers have checked credential isolation and audit redaction. No known access bypass, credential
      disclosure, data loss or duplicate dispatch defect remains open.
- [ ] A second installation restores the previous release's backup, upgrades and completes a permitted call.
      A rollback drill restores the original installation.
- [ ] The pilot meets the recorded performance budget. Install, recovery, release notes, compatibility and
      breaking-change policies are published with synthetic examples.
- [ ] The published artifact reports the release tag at `/version`, on sign-in and in the backoffice.

## After 1.0

Keep **OpenAPI-to-MCP conversion** as a separate adapter experiment. It needs its own mapping for operation
names, authentication and project boundaries. Start with one read-only synthetic operation and rerun the same
denial tests before considering writes. Defer multi-instance coordination, tenant isolation, arbitrary nested
argument policies and a built-in OAuth authorization server until a deployment needs them.
