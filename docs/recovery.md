# Backup, upgrade and recovery

Use a single writer. Stop traffic and the gateway process before copying state. Record the current version,
working directory, service account, token source and Data Protection settings. Keep the previous binary.

1. For a new installation set `Storage__Path` and `Storage__KeyRing` to separate private absolute paths
   outside the web root and deployment tree. Give each installation a stable unique `Storage__ApplicationName`.
   A custom file key ring needs storage encryption and OS permissions. Restrict its backups equally.
2. On v0.2.1 the default key store belongs to the hosting identity. Preserve that identity, its ability to
   decrypt keys and the original content root (including its trailing separator). Keep the defaults for an
   in-place upgrade. To relocate, preserve the original application discriminator and key protection mechanism.
   A machine-bound key ring may require an in-place migration or re-entry of service credentials.
3. With the gateway stopped, copy the complete database directory including any WAL files, the complete
   key ring and configuration into protected backup storage. Keep secret values in the deployment secret store.
   Retain a read-only backup and record checksums.
4. Restore to **empty** private directories. Run the new binary with the restored paths, matching
   discriminator and key access. Startup applies pending migrations as one transaction. Verify `/version`,
   an operator login, existing assignments and call history, then list tools and exercise a known safe
   read with an existing agent. Check the downstream authentication and new audit event.
5. If verification fails, stop the new binary. Preserve the failed state separately. Restore the original
   backup into empty directories and start the previous binary with its original settings. Repeat the checks
   before restoring traffic. Reconcile remote writes and any revocations since the backup before resuming.
   Never open an upgraded database with the older binary.

Run `dotnet test src -c Release --filter FullyQualifiedName~RecoveryTests` for the offline restore drill.
It moves an isolated database and key ring to two clean host directories and performs authenticated reads.

## Backoffice verification after an upgrade

Deploy the entire publish directory, including `wwwroot`. Confirm that the sign-in screen
and sidebar match `GET /version`. Reload any open tabs and reopen management forms
against the restored directory. Check **Services → Monitor** for each scheduled source.
The interval belongs to the service and is independent of policy revision history.

For a local rehearsal with synthetic data, see the [upgrade drill](pilot.md#repeat-the-checks).

## Policy workspaces from 1.11.0

A pre-upgrade change can have a summary without reversible details. After restoring, verify
the pinned role versions and exception deadlines in **Access → Role comparison**. Verify private
proposals using the original named account. Revocation removes its proposals. Re-creating a name
does not transfer work. Reopen saved proposals for fresh checks. Temporary comparisons and
publication handles end on restart. Withdraw and resubmit expired peer reviews. A role template
contains selected grants only and cannot restore a database, key ring or assignment.
