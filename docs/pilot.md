# Compatibility pilot

The [pilot](../tests/pilot.mjs) starts a loopback MCP server with independent random credentials, restores
a populated v0.2.1 installation into a fresh directory, upgrades it, verifies an authenticated read and
issues 50 reads and 50 writes through four concurrent clients. It restores an untouched copy into a third
directory and verifies a read with the v0.2.1 binary. This uses the same service identity and application
discriminator. A separate [restore drill](../src/Gateway.Tests/RecoveryTests.cs) moves the key ring too.

## Windows baseline before release candidate testing

Windows x64 build 26300, Intel Core i7-1255U, 12 logical processors, .NET 10 Release build, SQLite on local
disk. These are local measurements with synthetic data. They are unsuitable for sizing a public deployment.

| Measurement | 0.9.0 pilot |
| --- | ---: |
| Direct SDK read p95, 200 pairs after 20 warm-ups | 1.860 ms |
| Mediated SDK read p95 | 11.876 ms |
| Paired overhead p95 | 10.461 ms |
| Mixed run duration, 100 calls | 832 ms |
| Mixed call p95 | 10.78 ms |
| Errors and extra dispatches | 0 |
| Restore, upgrade and authenticated read | 968 ms |
| Restore, rollback and authenticated read | 972 ms |

**Candidate budget** on the same host and workload, set before testing the candidate. Require zero unexpected
failures, exactly 100 downstream calls, paired overhead p95 below 50 ms, mixed call p95 below 100 ms and
each local recovery below 10 seconds. These thresholds allow for process startup and local scheduler variation.
Compare latency on the reference host. CI workers verify correctness independently.

The [Ubuntu CI pilot](https://github.com/ntulenev/Selur.McpGateway/actions/runs/52087145916/job/161057120770)
completed 100 mixed calls in 660 ms with zero errors and p95 of 20.93 ms. Upgrade took 986 ms and
rollback took 863 ms including the authenticated read. It used the hosted Linux runner and the same workload.

## Release candidate testing

A second upgrade path from v0.9.0 exposed intermittent write contention on the Windows reference host.
The first candidate exceeded the mixed p95 budget at 168 ms. SQLite can commit one writer at a time.
The second candidate serializes local write transactions and releases the lock before network I/O.
Four consecutive runs from v0.9.0 recorded p95 values of 19.3, 16.4, 17.2 and 18.6 ms with zero errors
and exactly 400 dispatches. The portable check now verifies that each call also has a distinct audit record.

Results for the tagged `v1.0.0-rc.2` build at `35dc628` on the same reference host follow. Each upgrade
ran four clients with 100 mixed calls, zero errors and zero extra dispatches. Recovery includes a read
authenticated with the original credentials.

| Source version | Mixed duration | Mixed p95 | Upgrade | Rollback |
| --- | ---: | ---: | ---: | ---: |
| v0.2.1 | 309 ms | 16.44 ms | 952 ms | 834 ms |
| v0.9.0 | 403 ms | 23.82 ms | 1,115 ms | 1,150 ms |

Across 200 paired reads after 20 warm-ups, direct p95 was 1.499 ms, mediated p95 was 11.121 ms and
p95 of the paired differences was 9.640 ms. Both upgrade paths passed the client checks below.

The hosted [Ubuntu job](https://github.com/ntulenev/Selur.McpGateway/actions/runs/52088555742/job/161061612032)
and [Windows job](https://github.com/ntulenev/Selur.McpGateway/actions/runs/52088555742/job/161061612406)
each verified 100 calls from a v0.2.1 upgrade, with no errors, extra dispatches or missing audit records.
Mixed p95 was 20.34 ms on Ubuntu and 63.66 ms on Windows. The optional Codex and Selkie probes ran on
the reference host only.

## Client matrix

| Client tested on Windows | Verified behavior |
| --- | --- |
| Codex CLI 0.180.0-alpha.5.1 | App-server inventory and direct MCP call with an ephemeral thread. Revoking the assignment blocked the cached call without contacting the source. No model turn was requested. |
| Selkie 10.9.8 at `aa57351` | The unmodified LocalInspector and SavedRequest sources listed and invoked a tool. After revocation a fresh list was empty. Tested the actual inspector transport, excluding the desktop shell. |
| C# MCP SDK 2.5.0 | Two-service discovery, invocation, denial, rotation and revocation on a connected client. |

## Repeat the checks

From the repository root with the v0.2.1 and v0.9.0 Git tags, PowerShell 7, .NET 10 and Node.js installed, run the
following. Omit the optional Selkie path to run only the portable upgrade and mixed workload.

```powershell
./build/Test-Pilot.ps1 -Selkie ../Selkie
./build/Test-Pilot.ps1 -FromVersion v0.9.0 -Selkie ../Selkie
dotnet test src/Gateway.Tests -c Release --filter Category=Measurement --logger "console;verbosity=detailed"
```

The optional check requires Codex CLI on PATH. It creates a temporary local Codex home and uses the
Selkie source checkout only for the two inspector files. All calls use synthetic services.
The [verification workflow](../.github/workflows/verify.yml) runs the portable pilot and SDK tests
on both Windows and Ubuntu.

## Planned credential handover

From 1.9.0 the optional client probe starts a one-hour handover after the mixed run. The old
credential makes one last read. A new Codex app-server process and new Selkie inspector calls
load the replacement through the environment. The probe checks activity on both credentials,
finishes early and expects HTTP 401 on the next old-token request. Restart the Codex process
with the updated environment and reopen the connection in clients that cache the bearer token.
The inspector test supplies the new token for each call. It does not exercise a running desktop UI.
