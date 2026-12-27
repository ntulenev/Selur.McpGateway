# Selur 1.x release notes

Follow [backup and recovery](recovery.md) before upgrading. Keep the original application discriminator,
database and key ring. Follow the [compatibility contract](compatibility.md) for host and client requirements.
Cumulative upgrade checks use `./build/Test-Pilot.ps1 -FromVersion v1.0.0 -Selkie ../Selkie`.
Repeat with the previous stable tag. Omit the Selkie path for the portable workload alone.

## 1.1.0 · Read-only OpenAPI

Administrators can [import a REST operation](../README.md#import-an-openapi-operation). Supply inline
OpenAPI 3.0 or 3.1 JSON up to 256 KiB and 100 operations. Use a unique operationId, a fixed origin and
a single required string path parameter on the GET operation. Supported input constraints are enum and
length limits. Define an application/json object response for HTTP 200. Select 1–32 scalar fields.
External references, additional request parameters and dynamic destinations are unsupported.
New tools start closed. Replacing a route, project binding, operation, input constraint or field selection
revokes old grants. Missing fields withhold the response. Existing MCP sources need no changes.

Use administrator POST requests under `/api`. Send an array containing one JSON document string to
`/openapi/inspect`. Use the [import request](../src/Transport/Contracts/ImportRequest.cs) with the revision
from `/state` for `/openapi/preview` and `/openapi`. Supply a key only for a new registration.
The database stores the selected binding and protected credential. The original document stays out of storage.

## 1.2.0 · Call investigation

Open a tool in **Audit log** or a reference in **Full history**. The timeline links retained review
decisions to their dispatch. Older entries display only the surviving evidence. **Unresolved** lists
permitted failures, cancellations, withheld responses and interrupted calls. After checking the service,
an administrator can append a finding using a case reference such as `OPS-14`. **Still unknown** keeps
the investigation open. **Applied** and **Not applied** close it without rewriting history or retrying.
Retention now preserves these open investigations, so review them regularly to control disk usage.

Use `GET /api/audit?unresolved=true`, `GET /api/audit/{correlation}` and administrator
`POST /api/audit/{correlation}/findings` with `{"result":"Applied","evidence":"OPS-14"}`.

## 1.3.0 · Policy change review

Use **Access → Stage changes** to compare assignment, grant, expiry and human approval edits.
Choose **Add change** to combine up to 32 distinct targets. **Test sample** evaluates both policies
without dispatch. Review affected agents, projects, tools and expiring approval references before
publication. The live policy and the change log commit together. Existing single-edit actions remain
immediate. Stage a reverse draft from the confirmation to compare it before publishing again.

Administrators can POST a [draft](../src/Transport/Contracts/DraftRequest.cs) to `/api/drafts`, followed by
`/api/drafts/{id}/test`, `/publish` or `/reverse` under that draft. Sample input matches `/api/preview`.
The server retains one in-memory comparison per operator. A newer comparison, restart, policy change,
expiry or ten-minute deadline requires a fresh review. Changes in outstanding review references also
block publication. Credentials stay outside drafts. Expired entries cannot be reactivated by reversal.

## 1.4.0 · Approved status transitions

The only supported OpenAPI write is the [status transition profile](examples/transition.json).
Verify the destination independently before checking the confirmation box (`confirmWrite` in the API).
It must enforce the required `Idempotency-Key` header for the declared `x-selur-idempotency-hours`
window (1–8760 hours, 24 in the fixture) and provide a separate `GET /operations/{reference}` lookup.
The document declares these capabilities. Only the destination can guarantee them. Test duplicate
suppression and lookup against a sandbox before use. Do not bind a service that lacks either.

Grant explicit values from the required status enum. Every transition requires approval. Selur stores
the dispatch reference before the POST and sends it as the idempotency key. A lost response can
follow a successful write. In **Audit log → Unresolved**, select the dispatch and choose **Check
destination**. Administrator `POST /api/audit/{correlation}/lookup` performs a read and returns only
a matching effect label. Missing or invalid responses mean **Still unknown**. Expired, suspended,
replaced or deleted mappings require manual investigation. Record a case finding separately.
A fresh approval creates a new operation reference. Never use a fresh request to check a prior outcome.

## 1.5.0 · Operator notifications

Navigation badges refresh every 30 seconds in the visible console. **Approvals → Waiting** lists
all active requests in deadline order. **Expiring** narrows the list to the final two minutes.
**Audit log → Unresolved** opens the investigation queue. Operators can read `GET /api/alerts` and
`GET /api/approvals?expiring=false` or `true`. Only reviewers and administrators can open an
individual waiting request with `GET /api/approvals/{reference}` or record a decision.

Link to `/#approvals?reference=<id>` or `/#audit?reference=<id>` using a 32-character lowercase
hexadecimal reference. The console requires sign-in. Opening a link makes no changes. The server
checks permission and the current review again on submission.
