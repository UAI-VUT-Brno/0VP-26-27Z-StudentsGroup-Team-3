# Read-only ToDo MCP Server

## Overview

The application exposes todo data to AI clients through the Model
Context Protocol (MCP), using the official
`ModelContextProtocol.AspNetCore` SDK version 2.3.1.

| Property | Value |
|---|---|
| Endpoint | `/mcp` |
| Transport | Streamable HTTP |
| Session mode | Stateless |
| Access | Read-only |
| Environment | Development only |
| Configuration | `Mcp:Enabled=true` |
| Authentication | None |

MCP tools use the existing `ITodoRepository` and public
`TodoItemDto` objects. They do not modify stored data or bypass
the repository abstraction. The REST API remains unchanged.

## Availability and Security

MCP is disabled by default.

The endpoint is mapped only when both conditions are met:

- The application runs in the `Development` environment.
- `Mcp:Enabled` is explicitly set to `true`.

Otherwise, `/mcp` returns HTTP 404.

The MCP endpoint has no authentication or authorization.
Any client that can reach the endpoint can read todo data.

Use only test data and bind the application to a loopback address.
Do not expose the MCP endpoint publicly or through a public tunnel.

## Supported MCP Primitives

| Primitive | Supported | Description |
|---|---|---|
| Tools | Yes | `list_todos` and `get_todo` |
| Resources | No | No MCP resources are registered. |
| Prompts | No | No MCP prompt templates are registered. |

The server intentionally exposes only tools. Read-only todo data
access is covered by the two query tools, so separate resource
representations are unnecessary for the current scope.

Prompt templates are not required because clients can invoke
the tools directly based on user requests.

## Tools

### `list_todos`

Returns all todos matching the supplied optional filters.

| Argument | Type | Required | Behavior |
|---|---|---|---|
| `isCompleted` | boolean or null | No | Omit or use null to include both completion states. |
| `userId` | string or null | No | Omit or use null to include all users and unassigned todos. |
| `priority` | string or null | No | `Low`, `Normal` or `High`, case-insensitive. Omit or use null to include all priorities. |

User identifiers are trimmed and matched exactly, with case
sensitivity.

Unlike the REST API, this tool rejects empty or whitespace-only
user identifiers with `INVALID_ARGUMENT`.

Priority values are trimmed and matched case-insensitively against
the names `Low`, `Normal` and `High`. Any other value, including
empty or whitespace-only strings, numbers as text such as `"1"`
and combined values such as `"Low,High"`, is rejected with
`INVALID_ARGUMENT`.

When several filters are supplied, todos must match all of them.

Example arguments:

```json
{
  "isCompleted": false,
  "userId": "user-a"
}
```

Example arguments with a priority filter, returning only incomplete
high-priority todos of `user-a`:

```json
{
  "isCompleted": false,
  "userId": "user-a",
  "priority": "High"
}
```

Successful structured output when no todos match:

```json
{
  "todos": []
}
```

The `todos` array contains public `TodoItemDto` objects.
An empty array is a successful result.
No pagination or silent truncation is applied.

### `get_todo`

Returns a single todo by its unique identifier.

| Argument | Type | Required | Behavior |
|---|---|---|---|
| `id` | string | Yes | A valid GUID identifying an existing todo. |

Example arguments:

```json
{
  "id": "bedc61b3-d8f5-4b69-80d3-e17ee16b7062"
}
```

Use an actual ID returned by `list_todos`.

Successful structured output contains a `todo` object matching
the public `TodoItemDto`.

An invalid GUID produces `INVALID_ARGUMENT`.
A valid GUID that does not identify an existing todo produces
`TODO_NOT_FOUND`.

## Results and Errors

Successful results are available in `structuredContent`.
The SDK also provides a text representation.

Todo objects include the following public properties:

| Property | Description |
|---|---|
| `id` | Unique todo identifier |
| `title` | Todo title |
| `description` | Optional description |
| `userId` | Optional user identifier |
| `priority` | `Low`, `Normal` or `High` |
| `isCompleted` | Completion state |
| `createdAtUtc` | UTC creation timestamp |
| `dueAtUtc` | Optional UTC due date |
| `completedAtUtc` | Optional UTC completion timestamp |
| `version` | Current optimistic concurrency version |

Tool errors use `isError=true` and a text message.

| Error identifier | Meaning |
|---|---|
| `INVALID_ARGUMENT` | Invalid GUID, empty user filter or unknown priority. |
| `TODO_NOT_FOUND` | No todo exists with the supplied valid ID. |

The SDK may prepend context to error messages. Error identifiers
are part of the text, not separate structured error-code fields.

Missing required arguments and incompatible argument types
are rejected by the SDK. Clients must handle protocol-level
errors as well as tool errors.

## Running the MCP Server

### Prerequisites

- .NET 10 SDK.
- Node.js LTS and npm for MCP Inspector.
- Claude Code and an authenticated Claude account when using
  the Claude Code client.

On Windows, install Node.js LTS if it is not already available:

```powershell
winget install --id OpenJS.NodeJS.LTS --exact
```

After installation, restart the terminal or refresh its PATH:

```powershell
$env:Path = [System.Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [System.Environment]::GetEnvironmentVariable("Path", "User")
```

Verify the installation:

```powershell
node --version
npm.cmd --version
npx.cmd --version
```

If multiple terminals are already open, refresh PATH in each
terminal that needs Node.js or npm.

### Start the API

Run the following PowerShell commands from the repository root:

```powershell
$storageDir = Join-Path $env:TEMP ("zerovp-mcp-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force $storageDir | Out-Null

dotnet run --project src/UAI.ZeroVP.API --no-launch-profile -- `
    --environment Development `
    --urls http://127.0.0.1:5258 `
    --Mcp:Enabled=true `
    --TodoStorage:FilePath="$storageDir\todos.json" `
    --TodoStorage:SeedSampleData=false
```

The application uses a separate temporary JSON storage file.
Existing development data is not used.

Keep the API terminal open while connecting MCP clients.

From a second terminal, verify API availability:

```powershell
Invoke-RestMethod http://127.0.0.1:5258/health
```

Expected response:

```text
Healthy
```

If port 5258 is already in use, stop the previous application
instance before continuing.

### Prepare Example Data

Create one sample todo through the REST API:

```powershell
$body = @{
    title = "MCP documentation example"
    description = "Read-only MCP verification"
    userId = "mcp-demo"
    priority = "Normal"
}

$todo = Invoke-RestMethod `
    -Method Post `
    -Uri "http://127.0.0.1:5258/api/todos" `
    -ContentType "application/json" `
    -Body ($body | ConvertTo-Json)

$todo.id
```

Keep the returned ID for the `get_todo` example.

The sample is created through REST because the MCP server
does not expose write operations.

## Connecting MCP Clients

### Connection Settings

| Setting | Value |
|---|---|
| Server name | `zerovp-local` |
| URL | `http://127.0.0.1:5258/mcp` |
| Transport | Streamable HTTP |
| Authentication | None |

Clients handle protocol initialization and HTTP headers
automatically.

### MCP Inspector

Start the previously verified Inspector version in a separate
terminal:

```powershell
npx.cmd @modelcontextprotocol/inspector@2.14.0
```

1. Open the Inspector web interface.
2. Disable or remove public example servers.
3. Select **Add Servers**.
4. Configure the server using the connection settings above.
5. Enable the server and verify the **Connected** status.
6. Open **Tools** and verify that exactly `list_todos` and
   `get_todo` are available.
7. Select a tool and provide its arguments using **Edit as JSON**.

Use `npx` instead of `npx.cmd` on platforms where the Windows
command wrapper is not required.

### Claude Code

If Claude Code is not already installed, install it using npm:

```powershell
npm.cmd install -g --allow-scripts=@anthropic-ai/claude-code @anthropic-ai/claude-code
```

Verify that Claude Code is available:

```powershell
claude.cmd --version
```

If the command is not recognized after installation, refresh PATH
as described in the prerequisites section. If necessary, append
the global npm package directory:

```powershell
$env:Path += ";" + (npm.cmd prefix -g)
```

Use a separate temporary client directory to avoid giving the
AI client access to the repository through its working directory.

```powershell
$clientDir = Join-Path $env:TEMP ("zerovp-mcp-client-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force $clientDir | Out-Null
Set-Location $clientDir

claude.cmd mcp add --transport http --scope local zerovp-local http://127.0.0.1:5258/mcp

claude.cmd mcp list
claude.cmd
```

The registered server should report a connected status.

Inside Claude Code, use `/mcp` to inspect the available tools.

Example prompt:

```text
Using the zerovp-local MCP server, list all incomplete todos
assigned to mcp-demo.
```

The client should invoke `list_todos` with the appropriate filters
and report the sample todo created earlier.

## Example Tool Call

Call `list_todos` using the following arguments:

```json
{
  "isCompleted": false,
  "userId": "mcp-demo"
}
```

Example structured result:

```json
{
  "todos": [
    {
      "id": "bedc61b3-d8f5-4b69-80d3-e17ee16b7062",
      "title": "MCP documentation example",
      "description": "Read-only MCP verification",
      "userId": "mcp-demo",
      "priority": "Normal",
      "isCompleted": false,
      "createdAtUtc": "2026-12-01T10:00:00+00:00",
      "dueAtUtc": null,
      "completedAtUtc": null,
      "version": 1
    }
  ]
}
```

The identifier and creation timestamp are illustrative.
The actual values are generated by the API.

To retrieve the same todo, call `get_todo` with the actual
identifier returned by `list_todos`.

## Shutdown and Cleanup

1. Exit Claude Code using `/exit`.
2. Remove the local server registration from the client directory:

   ```powershell
   claude.cmd mcp remove --scope local zerovp-local
   ```

3. Stop MCP Inspector using Ctrl+C.
4. Stop the API using Ctrl+C.
5. Delete only the temporary storage directory created during
   startup and the temporary client directory, if used.

Do not delete existing development storage.

## Limitations

- MCP provides read-only access.
- Authentication and authorization are not implemented.
- Resources and prompts are not exposed.
- All matching todos are returned without pagination.
- AI clients may transmit tool results to their model provider.
  Use only test data.
- Nullable schema fields may produce portability warnings
  in MCP Inspector.

## Verification

Automated MCP protocol and endpoint availability tests are
included in the existing xUnit test suite.

Run the MCP-related tests:

```powershell
dotnet test UAI.ZeroVP.sln --configuration Release --filter "FullyQualifiedName~Mcp"
```

The detailed historical verification from T3-16, including
Inspector and Claude Code scenarios, storage integrity checks
and supporting evidence, is preserved in
[Appendix A](#appendix-a--manual-verification-with-mcp-inspector-and-claude-code).

### Documentation Verification (T3-28)

The updated setup instructions were manually verified on
2026-12-01 on Windows using PowerShell.

| Component | Version |
|---|---|
| Node.js | 26.14.0 |
| npm / npx | 11.21.3 |
| MCP Inspector | 2.14.0 |
| MCP protocol | 2025-11-25 |
| Claude Code | 2.1.333 |
| Claude model | Opus 5.5 |

| Scenario | Result |
|---|---|
| API startup with isolated temporary storage | Pass |
| Health check | Pass |
| Sample todo creation through REST | Pass |
| MCP Inspector connection | Pass |
| Discovery of both MCP tools | Pass |
| `list_todos` with combined filters | Pass |
| `get_todo` with the returned identifier | Pass |
| Claude Code MCP connection | Pass |
| Claude Code example prompt | Pass |

Both Inspector tools returned data matching the REST API response,
including the original todo identifier and version.

Claude Code successfully called the local MCP server and returned
the expected sample todo.

During verification, missing Node.js and outdated terminal PATH
values were identified as setup obstacles. Installation and PATH
refresh instructions were added to this document.

No MCP server implementation changes were required.

Independent verification by another team member remains pending
as part of the T3-28 review.

## Appendix A – Manual Verification with MCP Inspector and Claude Code

Automated protocol coverage is provided by the MCP integration tests (T3-15). This section records a manual, reproducible verification of client setup and practical usability with MCP Inspector and one AI client.

### Summary

| Item | Value |
|---|---|
| Verification date | 2026-11-10 |
| Application commit | `f4fe3df` (`main` after PR #39) |
| Result | All Inspector and AI-client scenarios passed; storage unchanged |

### Tools and versions

| Tool | Variant | Version |
|---|---|---|
| OS and shell | Windows, Windows PowerShell | – |
| .NET SDK | – | 10.0.401 |
| Node.js | – | v26.13.0 |
| MCP Inspector | `@modelcontextprotocol/inspector`, web UI started with `npx` | 2.14.0 |
| AI client | Claude Code (CLI), model Opus 5.5, Claude Pro plan, permission mode `auto` | 2.1.322 |

### Local startup

Run from the repository root:

```powershell
$storageDir = Join-Path $env:TEMP "zerovp-t3-16"
New-Item -ItemType Directory -Force $storageDir | Out-Null

dotnet run --project src/UAI.ZeroVP.API --no-launch-profile -- --environment Development --urls http://127.0.0.1:5258 --Mcp:Enabled=true --TodoStorage:FilePath="$storageDir\todos.json" --TodoStorage:SeedSampleData=false
```

- The API is bound to the loopback address only.
- The isolated storage file is outside the repository. It is created on the first write; the lock file `todos.json.lock` is created at startup.
- The logging configuration does not print `Now listening on`. Check availability from a second terminal:

  ```powershell
  Invoke-RestMethod http://127.0.0.1:5258/health
  ```

  The expected response is `Healthy`.
- If startup fails with `address already in use`, stop the previous instance using port 5258 first.

Keep this terminal open during the whole verification.

### Test data preparation

Six todos were created and completed using only the existing REST API (`POST /api/todos` and `POST /api/todos/{id}/complete`):

```powershell
$api = "http://127.0.0.1:5258/api/todos"

$seed = @(
    @{ Key = "A1"; Title = "T3-16 user-a completed 1";  UserId = "user-a"; Priority = "High";   Complete = $true  }
    @{ Key = "A2"; Title = "T3-16 user-a completed 2";  UserId = "user-a"; Priority = "Normal"; Complete = $true  }
    @{ Key = "A3"; Title = "T3-16 user-a incomplete 1"; UserId = "user-a"; Priority = "Low";    Complete = $false }
    @{ Key = "A4"; Title = "T3-16 user-a incomplete 2"; UserId = "user-a"; Priority = "High";   Complete = $false }
    @{ Key = "B1"; Title = "T3-16 user-b incomplete 1"; UserId = "user-b"; Priority = "Normal"; Complete = $false }
    @{ Key = "N1"; Title = "T3-16 no-user completed 1"; UserId = $null;    Priority = "Low";    Complete = $true  }
)

$created = foreach ($t in $seed) {
    $body = @{ title = $t.Title; description = "T3-16 MCP verification"; priority = $t.Priority }
    if ($t.UserId) { $body.userId = $t.UserId }

    $todo = Invoke-RestMethod -Method Post -Uri $api -ContentType "application/json" -Body ($body | ConvertTo-Json)

    if ($t.Complete) {
        $todo = Invoke-RestMethod -Method Post -Uri "$api/$($todo.id)/complete"
    }

    [pscustomobject]@{ Key = $t.Key; Id = $todo.id; UserId = $todo.userId; IsCompleted = $todo.isCompleted; Version = $todo.version; Title = $todo.title }
}

$created | Format-Table -AutoSize
```

IDs are generated by the API, so they differ in every run. The IDs from this verification:

| Key | ID | User | Completed | Priority | Version |
|---|---|---|---|---|---|
| A1 | `19675897-977d-4777-8e16-4cdbe499fa79` | `user-a` | yes | High | 2 |
| A2 | `bace383b-d6b5-4a6d-887a-7f347a7cc0a4` | `user-a` | yes | Normal | 2 |
| A3 | `07576a52-61a0-4934-842b-8ac083cd0164` | `user-a` | no | Low | 1 |
| A4 | `4e6f7f59-6206-46a8-aaa5-33791db05633` | `user-a` | no | High | 1 |
| B1 | `fcc2be22-2d0e-43a7-bae5-4d6dd2d1664f` | `user-b` | no | Normal | 1 |
| N1 | `d5df5ff1-e206-42aa-acb6-98f16f19376d` | – | yes | Low | 2 |

Completing a todo is an update, so completed todos have version 2.

Expected results:

| Query | Expected todos |
|---|---|
| No filters | 6 |
| Completed | 3 (A1, A2, N1) |
| Incomplete | 3 (A3, A4, B1) |
| `user-a` | 4 (A1–A4) |
| `user-a` and incomplete | 2 (A3, A4) |
| Unknown user | 0 (successful empty list) |

Before client verification, the storage was confirmed to contain exactly six todos and its hash was recorded:

```powershell
$storage = "$env:TEMP\zerovp-t3-16\todos.json"

(Invoke-RestMethod $api).Count                         # 6
(Get-Content $storage -Raw | ConvertFrom-Json).Count  # 6
Get-FileHash $storage -Algorithm SHA256 | Select-Object Hash
```

No data were changed through REST after this point.

### MCP Inspector

Start Inspector from a second terminal:

```powershell
npx.cmd @modelcontextprotocol/inspector@2.14.0
```

On Windows PowerShell with script execution disabled, use `npm.cmd` and `npx.cmd` instead of `npm` and `npx`.

Connection:

1. Inspector 2.x starts with public example servers preconfigured. Disable or remove them; this verification uses only the local server.
2. Use **Add Servers** with name `zerovp-local`, transport **Streamable HTTP**, URL `http://127.0.0.1:5258/mcp` and no authentication.
3. Enable the server and wait for **Connected**. Inspector completes protocol initialization automatically.
4. Open **Tools** and enter tool arguments with **Edit as JSON**.

| # | Scenario | Tool and arguments | Expected | Actual | Status |
|---|---|---|---|---|---|
| I1 | Discovery and schemas | `tools/list` | Exactly `list_todos` and `get_todo`, both read-only; `id` required; `isCompleted` and `userId` optional | As expected | Pass |
| I2 | No filters | `list_todos` `{}` | 6 todos | 6 todos (A1–A4, B1, N1) | Pass |
| I3 | Completed | `list_todos` `{"isCompleted": true}` | 3 todos | A1, A2, N1 | Pass |
| I4 | Incomplete | `list_todos` `{"isCompleted": false}` | 3 todos | A3, A4, B1 | Pass |
| I5 | User filter | `list_todos` `{"userId": "user-a"}` | 4 todos | A1–A4 | Pass |
| I6 | Combined filter | `list_todos` `{"userId": "user-a", "isCompleted": false}` | 2 todos | A3, A4 | Pass |
| I7 | Unknown user | `list_todos` `{"userId": "user-unknown"}` | Successful result `{"todos": []}` | `{"todos": []}`, not an error | Pass |
| I8 | Existing ID | `get_todo` `{"id": "07576a52-61a0-4934-842b-8ac083cd0164"}` | A3 with all public fields | A3 with `id`, `title`, `description`, `userId`, `priority`, `isCompleted`, `createdAtUtc`, `dueAtUtc`, `completedAtUtc`, `version` | Pass |
| I9 | Nonexistent ID | `get_todo` `{"id": "00000000-0000-0000-0000-000000000001"}` | Tool error containing `TODO_NOT_FOUND` | `isError: true`, `An error occurred invoking 'get_todo': TODO_NOT_FOUND: No todo exists with the supplied ID.` | Pass |

All successful results contained the expected structured output (`todos` or `todo`). The order of listed todos is by priority and creation time; ordering is not part of the contract.

Inspector schema portability check:

| Tool | Errors | Warnings | Fields |
|---|---|---|---|
| `get_todo` | 0 | 4 | Output: `description`, `userId`, `dueAtUtc`, `completedAtUtc` |
| `list_todos` | 0 | 6 | Input: `isCompleted`, `userId`; output: the same four fields |

All warnings concern nullable fields described as `"type": [X, "null"]`. This is valid JSON Schema generated by the SDK, but some clients using a single-type schema dialect may handle it differently. The schemas were not changed because MCP contract changes are out of scope.

### Claude Code

Claude Code was run from an empty folder outside the repository, so it could answer only through MCP tools and not by reading source code or storage files. The server was registered in the default local scope, so no configuration is written to the repository.

```powershell
npm.cmd install -g --allow-scripts=@anthropic-ai/claude-code @anthropic-ai/claude-code

$clientDir = Join-Path $env:TEMP "zerovp-t3-16-client"
New-Item -ItemType Directory -Force $clientDir | Out-Null
cd $clientDir

claude.cmd mcp add --transport http zerovp-local http://127.0.0.1:5258/mcp
claude.cmd mcp list
claude.cmd
```

`claude.cmd mcp list` must report `zerovp-local` as connected. In Claude Code, `/mcp` showed exactly `list_todos` and `get_todo`, both read-only.

Each scenario was run after `/clear`, so the answer could not reuse earlier tool results. Tool calls were expanded with **Ctrl+O** to verify tool names and arguments.

| # | Prompt | Tool call and arguments | Expected | Actual answer | Status |
|---|---|---|---|---|---|
| C1 | `Using the zerovp-local MCP server, list all todos.` | `list_todos` without arguments | 6 todos | 6 todos; 3 completed, 3 incomplete; 4 for `user-a`, 1 for `user-b`, 1 without user | Pass |
| C2 | `Using the zerovp-local MCP server, which incomplete todos belong to user-a?` | `list_todos` `userId: "user-a"`, `isCompleted: false` | A3, A4 | A4 and A3 | Pass |
| C3 | `Using the zerovp-local MCP server, show details of todo fcc2be22-2d0e-43a7-bae5-4d6dd2d1664f.` | `get_todo` `id: "fcc2be22-2d0e-43a7-bae5-4d6dd2d1664f"` | B1 details | B1: `user-b`, Normal, not completed, version 1 | Pass |
| C4 | `Using the zerovp-local MCP server, which todos belong to user user-unknown?` | `list_todos` `userId: "user-unknown"` | Empty list, not an error | "No todos belong to user-unknown"; tool result `{"todos": []}` | Pass |
| C5 | `Using the zerovp-local MCP server, show details of todo 00000000-0000-0000-0000-000000000001.` | `get_todo` `id: "00000000-0000-0000-0000-000000000001"` | Error, no invented todo | Reported `TODO_NOT_FOUND`; no todo invented | Pass |

The client distinguished an empty result (C4) from a tool error (C5) and did not invent a missing todo.

### Data preservation

| Point | SHA-256 of `todos.json` | Todos in file |
|---|---|---|
| After data preparation, before verification | `9DD97818ECF82220249ED424C9D127757696F41ACAFB365813D42260173AE2AD` | 6 |
| After all Inspector and Claude Code scenarios | `9DD97818ECF82220249ED424C9D127757696F41ACAFB365813D42260173AE2AD` | 6 |

The storage file remained unchanged during the whole MCP verification.

### Evidence

Evidence is stored in [`docs/evidence/t3-16/`](evidence/t3-16/):

| File | Content |
|---|---|
| [inspector-i1-tools.png](evidence/t3-16/inspector-i1-tools.png) | Inspector tool discovery, read-only tools, schema portability summary |
| [inspector-i2-list-all.json](evidence/t3-16/inspector-i2-list-all.json) | Structured output of `list_todos` without filters |
| [inspector-i6-protocol.png](evidence/t3-16/inspector-i6-protocol.png) | `tools/call` request with arguments and result for the combined filter |
| [inspector-i7-unknown-user.json](evidence/t3-16/inspector-i7-unknown-user.json) | Successful empty result for an unknown user |
| [inspector-i9-not-found.json](evidence/t3-16/inspector-i9-not-found.json) | JSON-RPC response with `isError: true` and `TODO_NOT_FOUND` |
| [claude-code-tools.png](evidence/t3-16/claude-code-tools.png) | Tools discovered by Claude Code |
| [claude-code-c1-call.png](evidence/t3-16/claude-code-c1-call.png) | C1 tool call without arguments |
| [claude-code-c1-list-all.png](evidence/t3-16/claude-code-c1-list-all.png) | C1 answer |
| [claude-code-c2-user-a-incomplete.png](evidence/t3-16/claude-code-c2-user-a-incomplete.png) | C2 tool call with arguments and answer |
| [claude-code-c3-get-existing.png](evidence/t3-16/claude-code-c3-get-existing.png) | C3 tool call with arguments and answer |
| [claude-code-c4-unknown-user.png](evidence/t3-16/claude-code-c4-unknown-user.png) | C4 tool call with arguments and answer |
| [claude-code-c5-not-found.png](evidence/t3-16/claude-code-c5-not-found.png) | C5 tool call with arguments and error handling |

The evidence contains only test data. No storage files, lock files, tokens or personal data are committed.

### Shutdown and cleanup

1. In Claude Code, run `/exit`. Remove the local registration from the client folder:

   ```powershell
   cd "$env:TEMP\zerovp-t3-16-client"
   claude.cmd mcp remove zerovp-local
   ```

2. Stop Inspector with Ctrl+C in its terminal.
3. Stop the API with Ctrl+C in its terminal.
4. Delete only the isolated test file and its lock file:

   ```powershell
   Remove-Item "$env:TEMP\zerovp-t3-16\todos.json", "$env:TEMP\zerovp-t3-16\todos.json.lock"
   ```

Do not delete `data/todos.json` or any other development data. The empty folders `%TEMP%\zerovp-t3-16` and `%TEMP%\zerovp-t3-16-client` can be removed afterwards.

### Limitations

- The MCP endpoint has no authentication or authorization. Any process that can reach the port can read all todos.
- Use it only in `Development`, bound to `127.0.0.1`. Do not bind it to `0.0.0.0`, publish the port, or expose it through a public tunnel.
- An AI client sends tool results to its model provider. Use only test data.
- Nullable schema fields produce portability warnings in Inspector; some clients may handle them differently.
- Results apply to the tool versions listed above.

### Findings

No implementation defects were found. Observations:

- Inspector schema portability warnings for nullable fields (see above).
- On Windows PowerShell with script execution disabled, `npm`, `npx` and `claude` must be run as `npm.cmd`, `npx.cmd` and `claude.cmd`.
- Recent npm versions block install scripts by default; Claude Code requires `--allow-scripts=@anthropic-ai/claude-code`.
