# Connect two MCP servers to Selur and run ReleaseAgent

**Can CORE ship on 14 May?** In this walkthrough you connect Issues and Releases in the backoffice, give one agent read access to `CORE` and run it against Selur. Then you try another project and revoke the agent's role. The audit log explains both denials and the servers' counters show whether either request got through.

[Start the services](#1-start-three-local-processes) · [Connect the servers](#2-connect-issues-and-releases) · [Authorize the agent](#3-give-reporter-access-to-core) · [Run the agent](#4-run-releaseagent) · [Test denials](#5-try-two-prohibited-calls) · [Trace the calls](#6-trace-the-four-calls) · [Manage services](#7-manage-the-connections)

The screenshots come from one local run of Selur v1.15.12. [ReleaseAgent](../src/Demo/ReleaseAgent) uses offline model replies. The MCP requests, policy decisions and tool results are real. No OpenAI key is required. For the automated version, including the optional live model, see [Try the agent demo](../README.md#try-the-agent-demo).

## 1. Start three local processes

Use the .NET 10 SDK, PowerShell 7.4 or newer and a browser. Open four fresh PowerShell tabs at the repository root, named **Selur**, **Issues**, **Releases** and **Agent**. Use shells without existing Selur settings or API keys. Keep the three servers running throughout the exercise.

Create three different temporary random secrets in a password manager, one for the Selur operator and one for each service. Use 64 hexadecimal characters per secret. The prompts hide your input. Selur will issue a fourth credential for the agent later.

> Start with an empty gateway. Skip `Start-Demo.ps1` and `Initialize-Selur.ps1` for this walkthrough. They configure access automatically. Even with `-Inspect`, the runner pauses after the agent has run.

### Selur tab

Build once, then publish the gateway with its backoffice assets.

```powershell
dotnet build src -c Release
if ($LASTEXITCODE) { throw 'Build failed' }
dotnet publish src/Selur.McpGateway -c Release --no-build -o artifacts/publish
if ($LASTEXITCODE) { throw 'Publish failed' }
```

Start Selur with a separate database and key ring. Save the temporary directory path printed before startup for cleanup.

```powershell
$run = [IO.Directory]::CreateTempSubdirectory('selur-walkthrough-')
$env:Storage__Path = Join-Path $run.FullName 'demo.db'
$env:Storage__KeyRing = Join-Path $run.FullName 'keys'
$env:Storage__ApplicationName = $run.Name
$env:ASPNETCORE_URLS = 'http://127.0.0.1:0'
$env:Operator__BootstrapEnabled = 'true'
$env:Operator__Token = Read-Host 'Temporary operator token' -MaskInput
$run.FullName
Set-Location artifacts/publish
dotnet ./Selur.McpGateway.dll
```

Find **Now listening on** in the terminal. Open that exact `http://127.0.0.1:<port>/` in the browser, enter the operator token and select **Open console**. Use your own port throughout. The three processes pick different ports on each run.

![Selur operator sign-in form with the gateway address and version](demo/sign-in.png)

### Issues and Releases tabs

In **Issues**, set the service name.

```powershell
$name = 'Issues'
```

In **Releases**, set the other name.

```powershell
$name = 'Releases'
```

Run this same block in **each** tab. Enter the key for that service. The filter keeps the listening address, tool activity and common errors visible.

```powershell
$env:DemoService__Key = Read-Host "$name service key" -MaskInput
$env:Logging__Console__FormatterName = 'simple'
$env:Logging__Console__FormatterOptions__SingleLine = 'true'
$env:Logging__LogLevel__ModelContextProtocol = 'Information'
dotnet "./src/Demo/$name/bin/Release/net10.0/Selur.McpGateway.$name.dll" |
    Where-Object { $_ -match 'Now listening on|tools/list|tools/call|IsError|fail:|Unhandled' }
```

Record each **Now listening on** address next to its service name. If a server exits unexpectedly, run its `dotnet` command without the log filter to see the full error.

## 2. Connect Issues and Releases

In **Services → + Connect service**, enter the first row and select **Connect**. Repeat for the second row. Replace each port placeholder with the number from that server's terminal.

| Source prefix | MCP endpoint | Service bearer key |
| --- | --- | --- |
| `issues` | `http://127.0.0.1:<issues-port>/mcp` | Issues key |
| `releases` | `http://127.0.0.1:<releases-port>/mcp` | Releases key |

![Connect service dialog for the Issues endpoint with its bearer key masked](demo/connect.png)

Selur requests the tool list from each server. Both publish `read`. The prefix gives each tool a distinct name. Check for **1** tool per source and **Closed** on both rows. Closed means discovery succeeded and nobody has a grant yet.

![Services showing both endpoints and the closed issues__read and releases__read tools](demo/catalog.png)

## 3. Give reporter access to CORE

### Grant both tools to one role

1. In **Services → Tool catalog**, select **Grant access** beside `issues__read`.
2. Enter `reporting` for **Role**. Check **Tool**, leave **Expires (UTC)** blank for this temporary run and select **Save grant**.
3. Repeat for `releases__read` using the same role. Both tools should now list `reporting`.

![Grant tool access dialog for reporting and issues__read](demo/grant.png)

### Register the client and save its token

First run this command in **Agent**. Leave the masked prompt waiting so you can paste the token directly from the browser.

```powershell
$env:DemoAgent__Token = Read-Host 'Token for reporter' -MaskInput
```

1. Open **Agents → + Register agent**, type `reporter` and select **Register**.
2. Select **Copy token**, paste into the waiting **Agent** prompt and press Enter. The screenshot hides the value.
3. Select **Done** and clear the clipboard. Selur shows the token only once. If you lose it, run the prompt again, open **Agents → Manage**, choose **Rotate token** under **Account action**, then press **Rotate token** and copy the replacement.

| Register the agent | Save its token |
| --- | --- |
| ![Register agent form with reporter entered](demo/register.png) | ![One-time token dialog with the secret hidden for publication](demo/token.png) |

### Assign the project

In **Agents**, select **Assign role** beside `reporter`. Choose `reporting`, enter `CORE` exactly, leave the expiry blank and select **Assign**. The grants determine which tools the role can use. This assignment determines who can use them and for which project.

![Assign role dialog for reporter, reporting and CORE](demo/assign.png)

Select **2 tools** on the agent row. **Effective access** should group both reads under `CORE` and `reporting`.

![Effective access for reporter with both qualified tool names under CORE](demo/inspect.png)

Close the panel and open **Access**. Check for one role assignment and two tool grants. **No extra fields** means each call only needs `project`.

![Access showing the reporter assignment and two reporting grants](demo/access.png)

### Preview the boundary

Choose **Test access**, select `reporter` and `issues__read`, and run **Check policy** with `{"project":"CORE"}`. Expect **Allow**. Replace the arguments with `{"project":"OTHER"}` and check again. Expect **Project mismatch**. Close with **Cancel**. This preview contacts neither service and creates no tool call in the audit log.

![Test access denying an Issues read in OTHER because the project does not match](demo/preview.png)

## 4. Run ReleaseAgent

In the backoffice header, find **MCP endpoint**. In the **Agent** tab that holds the token, run the following block and enter the port from that header. The resulting URL must match Selur's full `http://127.0.0.1:<port>/mcp` address. The agent needs only that endpoint and its own token. Leave the service keys with the operator.

```powershell
[uint16]$port = Read-Host 'Selur port'
$env:DemoAgent__Endpoint = "http://127.0.0.1:$port/mcp"
$env:DemoAgent__Live = 'false'
dotnet ./src/Demo/ReleaseAgent/bin/Release/net10.0/Selur.McpGateway.ReleaseAgent.dll
```

ReleaseAgent discovers `issues__read` and `releases__read` through one connection. It calls both with `{"project":"CORE"}`. Issues reports a failing integration test for CORE-42. Releases reports the next window. The final recommendation is **Hold the 14 May 16:00 UTC release until CORE-42 is resolved.**

![ReleaseAgent terminal with both tool results and the decision to hold the release](demo/agent.png)

### Match the output to the MCP servers

Check each terminal for `tools/list` during connection and `tools/call` during the report. The server sees Selur as its client and receives the local tool name `read`. One handler start and its completion describe a single invocation. Look for `"read" completed. IsError = False.` in each log.

**Issues** received the request for blockers.

![Issues terminal showing its listening port, tool list and one successful read](demo/issues.png)

**Releases** received the request for the release window.

![Releases terminal showing a different port, tool list and one successful read](demo/releases.png)

### Record the counts before testing denials

Open a fifth **Diagnostics** PowerShell tab. Use the two service ports and their respective service keys. This tab reads the demo servers' authenticated `/stats` endpoints directly. Keep the keys out of **Agent**.

```powershell
$origins = @{}
$keys = @{}
foreach ($name in 'Issues', 'Releases') {
    [uint16]$port = Read-Host "$name port"
    $origins[$name] = "http://127.0.0.1:$port"
    $keys[$name] = Read-Host "$name service key" -MaskInput
}

function Get-DemoCounters {
    foreach ($name in 'Issues', 'Releases') {
        $origin = $origins[$name]
        $headers = @{ Authorization = "Bearer $($keys[$name])" }
        $stats = Invoke-RestMethod "$origin/stats" -Headers $headers -NoProxy -MaximumRedirection 0 -TimeoutSec 10 -ErrorAction Stop
        [pscustomobject]@{ Service = $name; Requests = $stats.requests; Calls = $stats.calls }
    }
}

$before = Get-DemoCounters
$before | Format-Table
```

Expect **one call per service**. `Requests` counts all messages to `/mcp`, including discovery. `Calls` counts tool invocations. Reading `/stats` increments neither counter. Leave monitoring off and avoid rediscovery or another agent run until you compare the counts.

## 5. Try two prohibited calls

The demo agent always asks about `CORE` and expects both tools. To test a different project and a cached tool name, send two explicit MCP requests from **Agent** with the same endpoint and token. This helper checks the MCP error in the response body. An HTTP success code alone does not mean the tool ran.

### Request a different project

In **Agent**, define this helper and make the first request while `reporter` still has its role.

```powershell
function Test-DeniedCall([string]$Tool, [string]$Project) {
    $request = @{
        Uri = $env:DemoAgent__Endpoint
        Method = 'Post'
        Headers = @{
            Authorization = "Bearer $env:DemoAgent__Token"
            Accept = 'application/json, text/event-stream'
            'MCP-Protocol-Version' = '2025-11-25'
        }
        Body = @{
            jsonrpc = '2.0'
            id = 1
            method = 'tools/call'
            params = @{ name = $Tool; arguments = @{ project = $Project } }
        } | ConvertTo-Json -Depth 4
        ContentType = 'application/json'
        NoProxy = $true
        MaximumRedirection = 0
        TimeoutSec = 10
    }
    $body = (Invoke-WebRequest @request -ErrorAction Stop).Content
    if ($body -is [byte[]]) { $body = [Text.Encoding]::UTF8.GetString($body) }
    if ($body -match '(?m)^data: *(.*)$') { $body = $Matches[1] }
    $result = ($body | ConvertFrom-Json).result
    if (!$result.isError -or $result.content[0].text -cne 'Access denied.') {
        throw "Expected a policy denial for $Tool in $Project."
    }
    "$Tool / $Project -> $($result.content[0].text)"
}

Test-DeniedCall issues__read OTHER
```

Expect `issues__read / OTHER -> Access denied.` The grant for `issues__read` still exists, but the only assignment covers `CORE`.

### Revoke the role and retry a known tool

1. In **Access → Role assignments**, find `reporter / reporting / CORE`.
2. Select **Revoke**, verify the three values and confirm **Revoke**. Leave both **Tool grants** in place.
3. Check that the assignment has disappeared. **Agents** should now show **No tools** for `reporter`.

![Revoke confirmation for the reporting role in CORE](demo/revoke.png)

Return to **Agent** and use the same token to request a tool that worked a moment ago.

```powershell
Test-DeniedCall releases__read CORE
```

Both requests return the same client-facing error. The second fails even though you know the tool name and requested the correct project.

![Agent terminal showing Access denied for OTHER and the previously allowed CORE read](demo/denials.png)

### Check whether either request reached a server

Run this in the original **Diagnostics** tab.

```powershell
$after = Get-DemoCounters
$after | Format-Table
if (Compare-Object $before $after -Property Service, Requests, Calls) {
    throw 'The upstream counters changed. Check for other traffic.'
}
'Both servers have unchanged request and call counts.'
```

The first table is the baseline. The second is the result after both denials. In this run each service stayed at **4 requests and 1 call**. The unchanged request counts show that neither rejected call reached an MCP server.

![Before and after counters confirming no additional upstream requests or calls](demo/counters.png)

## 6. Trace the four calls

Open **Audit log → Refresh**. Keep **All outcomes** selected and search for `reporter` if needed. The default order is newest first. Read from the bottom up to follow the run.

![Gateway audit log with two successful calls followed by two policy denials](demo/audit.png)

Select a tool name in a row to open **Call timeline**. Start with the successful `issues__read`. Expand **Permission versions** to identify the exact assignment and grant. The reference under **Recorded outcome** identifies this call in **Full history**.

![Successful Issues timeline showing the reporting role, permission versions and call reference](demo/allowed.png)

Open the two denied rows in turn. **Access decision** explains what the client could not see.

| `issues__read` in `OTHER` | `releases__read` in `CORE` after revocation |
| --- | --- |
| ![Denied call with Project mismatch at revision 6](demo/wrong-project.png) | ![Denied call with No applicable grant at revision 7](demo/revoked.png) |
| **Project mismatch** at revision 6. The assignment still existed for `CORE`. | **No applicable grant** at revision 7. Revocation removed the assignment. |

Revisions, timestamps and references vary by run. To compare a past success with the current policy, select **Test current access** on the successful row, enter `{"project":"CORE"}` and choose **Check policy**. After revocation, the preview should deny the same request. The recorded success stays in the timeline.

Open **Metrics**. Each service shows **1** completed call and **0** failures. The audit log records all four decisions. Metrics counts only the two calls Selur sent to the servers.

![Gateway metrics showing one completed call and zero failures per service](demo/metrics.png)

## 7. Manage the connections

Return to **Services**. Check the source, endpoint, discovery time and tool count before changing a service. To explore the dialogs without changing the demo, choose **Cancel**.

| Goal | Action in the backoffice |
| --- | --- |
| Pause a service | Select **Manage → Suspend → Confirm**. Use **Manage → Resume** to restore it. Suspension keeps the credential, tools and grants. |
| Check for schema changes | Select **Rediscover**. Review affected tools and roles before **Rediscover and apply**. A schema change or removal revokes the listed grants. Description edits keep them. Resume a suspended service before rediscovery. |
| Schedule checks | Open **Monitor**, set 5 to 1440 minutes and choose **Save schedule**. Use `0` to turn checks off. Checks compare catalogs without applying changes. |
| Replace a service key | Select **Rotate key**, enter the new service key and choose **Verify and rotate**. Selur requests the catalog to verify the replacement. The agent token stays the same. |
| Limit concurrent calls | Open **Capacity**, set the service limit and save. Use `0` for unlimited calls. |
| Change a tool's approval requirement | Open **Controls** on the tool row. Keep human approval off for this unattended demo. |
| Replace an endpoint | Record the grants first. **Manage → Remove** deletes the credential, tools and grants. Reconnect with the new URL and reapply the grants. |

| Manage a connection | Check catalog monitoring |
| --- | --- |
| ![Manage Issues with Suspend selected and a warning about removal](demo/manage.png) | ![Monitor dialog showing checks disabled and no previous attempts](demo/monitor.png) |

To repeat the successful run, use **Agents → Assign role** to restore `reporting` for `reporter` in `CORE`. The two tool grants survived revocation. Check **2 tools**, then rerun the agent command. Each run adds audit entries and increments the service counters.

## 8. Stop and clean up

Sign out of the backoffice. Press **Ctrl+C** in the three server tabs. Close the demo tabs to discard the session variables, clear the clipboard and discard the temporary credentials. Delete only the temporary `selur-walkthrough-…` directory printed in step 1 after verifying the path. It contains the demo database and key ring.

For a quick repeat with automated setup and cleanup, run [the demo script](../demo/Start-Demo.ps1) from the repository root. See the [pilot guide](pilot.md) for what the scenario covers and how to test an upgrade.
