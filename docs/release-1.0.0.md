# Selur MCP Gateway 1.0.0

Selur exposes one Streamable HTTP tool endpoint for trusted MCP services. This release supports a single
self-hosted instance on Windows x64 or Linux x64 with .NET 10 and a local SQLite database.

## What changed since v0.2.1

- Operators can suspend agents and services, rotate credentials and preview catalog changes. Named
  administrators, reviewers and observers can use individual revocable credentials.
- Policies support UTC deadlines, typed scalar checks and a no-dispatch preview. Reviewers can authorize
  one exact retry of a sensitive call. Agent budgets and destination capacity are checked before dispatch.
- Result projection releases selected top-level scalar fields. Operators can distinguish local denials,
  withheld responses and uncertain writes. Correlation IDs connect dispatch attempts to audit history.
- The backoffice includes an approval inbox, operator history, service metrics and paged JSON export.
  A retention setting controls resolved history. The readiness probe checks the local registry.
- Versioned database upgrades, an offline recovery drill and a Windows/Linux verification workflow
  accompany the [installation instructions](../README.md#start-locally).

## Upgrade from v0.2.1 or v0.9.0

1. Stop traffic and follow the [backup procedure](recovery.md). Preserve the key ring, service identity
   and application discriminator. Use the same content root when keeping the default discriminator.
2. Start the new binary in a clean deployment directory with the correct storage and key settings.
   Confirm that `/version` and the backoffice display `v1.0.0`. Verify readiness and a known read.
3. Inspect **Services** for unsupported schemas. Previously accepted tools may now be closed if their
   constraints cannot be enforced. Rediscovery of a changed schema revokes its grants. Review before
   regranting. Confirm whether each service should return trusted text or only selected fields.
4. Existing agents, service keys and assignments migrate in place. Approval, quotas and retention start
   disabled on upgrades from v0.2.1. Existing v0.9.0 settings remain in effect. Issue individual operator
   credentials, test another administrator login and retire shared bootstrap access.
5. On rollback restore the pre-upgrade backup and previous binary. Reconcile remote changes first.
   Reverting only the binary is unsupported.

## Operating boundaries

The gateway trusts downstream project semantics. It cannot infer scope inside arbitrary query text.
The 4 MiB downstream HTTP limit and 64 KiB returned text limit apply even to trusted tools. Dispatch and
the remote transaction cannot commit atomically. Investigate interrupted or uncertain writes at the service
before retrying. Policy changes invalidate pending approvals. An already dispatched call may complete.

## Verification

The [second candidate](https://github.com/ntulenev/Selur.McpGateway/actions/runs/52088555742)
covers both supported hosts. The release keeps its application code unchanged. The
[Windows pilot](pilot.md#release-candidate-testing) records upgrade, rollback and performance results.
The [browser test](../tests/e2e/console.spec.js) checks the version on sign-in, in the console and at
`/version` against the version used to publish the gateway.

See the [1.x contract](compatibility.md), [client matrix and measurements](pilot.md) and
[roadmap](roadmap.md) for release evidence and deferred integrations.
