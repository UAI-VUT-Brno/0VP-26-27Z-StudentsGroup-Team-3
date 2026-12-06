# Project Architecture

## 1. Overview

UAI.ZeroVP is a layered ToDo REST API built with ASP.NET Core and
.NET 10. The project demonstrates separation of responsibilities,
dependency injection, persistent storage, concurrency control,
automated testing, containerization and AI-assisted development.

The application supports:

- REST endpoints for managing individual and recurring todos.
- Persistent JSON storage shared by multiple API instances.
- In-memory storage for load and performance testing.
- Optimistic concurrency control.
- OpenAPI documentation and Swagger UI.
- Read-only access through the Model Context Protocol (MCP).
- AI-assisted implementation and code review workflows.

## 2. Layered Architecture

The solution consists of three production projects and one test project.
All projects target `net10.0`.

### Project Dependencies

```mermaid
flowchart TD
    API["UAI.ZeroVP.API"]
    DATA["UAI.ZeroVP.Data"]
    DTO["UAI.ZeroVP.DTO"]
    TESTS["UAI.ZeroVP.Tests"]

    API --> DATA
    API --> DTO
    DATA --> DTO

    TESTS -.-> API
    TESTS -.-> DATA
    TESTS -.-> DTO
```

Arrows represent project references, not the direction of runtime data flow.

| Project | Responsibility | Allowed project dependencies |
| --- | --- | --- |
| `UAI.ZeroVP.DTO` | Public request and response contracts, validation and priority enum | None |
| `UAI.ZeroVP.Data` | Entities, repository abstraction, storage implementations and data service registration | DTO |
| `UAI.ZeroVP.API` | REST controllers, mapping, MCP tools, application configuration and middleware | DTO, Data |
| `UAI.ZeroVP.Tests` | Unit, integration and performance tests | API, Data, DTO |

The production projects must not introduce circular dependencies or
references from lower layers to higher layers.

### DTO Layer

The DTO layer defines the public data contracts shared between the
application and its clients.

Its responsibilities include:

- Request and response models.
- DataAnnotations-based input validation.
- The shared `TodoPriority` enumeration.
- Public representation of todo items and API instance information.

The DTO layer does not contain storage implementations, controllers
or HTTP-specific application logic.

### Data Layer

The Data layer defines the internal `TodoItem` entity and the
`ITodoRepository` abstraction.

It provides two repository implementations:

- `JsonFileTodoRepository`
- `InMemoryTodoRepository`

Both implementations follow the same repository contract.

The Data layer is responsible for storage operations, synchronization,
atomic batch operations and optimistic concurrency control.

It does not depend on the API layer.

### API Layer

The API layer exposes application functionality through ASP.NET Core.

Its responsibilities include:

- HTTP routing and controller actions.
- Request validation and HTTP response semantics.
- Mapping between DTOs and internal entities.
- Dependency injection and middleware configuration.
- OpenAPI generation and Swagger UI.
- MCP server registration and tool implementation.
- Health checks, diagnostics and logging.

Controllers and MCP tools depend on `ITodoRepository` rather than
a concrete repository implementation.

## 3. Application Components

```mermaid
flowchart TD
    CLIENT["REST client"]
    MCPCLIENT["MCP client"]

    subgraph API["API layer"]
        HTTP["ASP.NET Core HTTP pipeline"]
        CTRL["TodosController"]
        INFO["InfoController"]
        MCP["TodoTools"]
        MAP["TodoMapper"]
        DI["Program.cs / dependency injection"]
    end

    subgraph DATA["Data layer"]
        REPO["ITodoRepository"]
        JSON["JsonFileTodoRepository"]
        MEMORY["InMemoryTodoRepository"]
        ENTITY["TodoItem"]
    end

    subgraph DTO["DTO layer"]
        CONTRACTS["Request and response contracts"]
        PRIORITY["TodoPriority"]
    end

    FILE[("JSON storage file")]
    RAM[("Process memory")]

    CLIENT --> HTTP
    MCPCLIENT --> HTTP

    HTTP --> CTRL
    HTTP --> INFO
    HTTP --> MCP

    CTRL --> MAP
    MCP --> MAP

    CTRL --> REPO
    INFO --> REPO
    MCP --> REPO

    DI -.-> REPO

    REPO --> JSON
    REPO --> MEMORY

    JSON --> FILE
    MEMORY --> RAM

    MAP -.-> ENTITY
    MAP -.-> CONTRACTS
    ENTITY -.-> PRIORITY
```

The repository abstraction represents the storage operations available
to the API. Dependency injection selects the concrete implementation
for the current application environment.

`TodoMapper` is responsible for conversions between DTOs and entities.
It does not access the repository directly.

## 4. Request Processing

The following sequence illustrates the creation of a single todo.

```mermaid
sequenceDiagram
    participant Client as REST client
    participant Pipeline as ASP.NET Core
    participant Controller as TodosController
    participant Mapper as TodoMapper
    participant Repository as ITodoRepository
    participant Storage as Selected storage

    Client->>Pipeline: POST /api/todos
    Pipeline->>Pipeline: Deserialize and validate request

    alt Invalid request
        Pipeline-->>Client: 400 ValidationProblemDetails
    else Valid request
        Pipeline->>Controller: Create(request)
        Controller->>Mapper: ToEntity(request, nowUtc)
        Mapper-->>Controller: TodoItem
        Controller->>Repository: AddAsync(entity)
        Repository->>Storage: Store item
        Storage-->>Repository: Stored state
        Repository-->>Controller: Created entity
        Controller->>Mapper: ToDto(entity)
        Mapper-->>Controller: TodoItemDto
        Controller-->>Client: 201 Created + Location
    end
```

A typical request follows these steps:

1. ASP.NET Core receives and binds the HTTP request.
2. Request DTO validation is performed where applicable.
3. The controller handles the requested operation.
4. The mapper converts request data into an internal entity when needed.
5. The controller invokes the repository abstraction.
6. The selected repository performs the storage operation.
7. Returned entities are converted into public DTOs.
8. The controller returns the corresponding HTTP response.

Internal entity fields, such as `UpdatedAtUtc`, are not exposed
directly through the public todo DTO.

Weekly recurring todos are a special case. The controller creates
individual occurrences with distinct identifiers and due dates,
then passes them to `AddRangeAsync` as one atomic batch.

## 5. Dependency Injection and Configuration

`Program.cs` acts as the composition root of the application.

It configures:

- Controllers and JSON serialization.
- Repository implementation and storage options.
- `TimeProvider.System`.
- Serilog logging.
- ProblemDetails and exception handling.
- OpenAPI generation and Swagger UI.
- Health checks.
- MCP services when explicitly enabled.

Repository registration is implemented in
`DataServiceCollectionExtensions`.

| Environment | Repository implementation |
| --- | --- |
| `Development` | `JsonFileTodoRepository` |
| `Production` | `JsonFileTodoRepository` |
| `LoadTest` | `InMemoryTodoRepository` |

The repository is registered as a singleton within each API process.

A singleton is shared by requests handled by the same process.
It is not shared automatically between independent processes
or Docker containers.

The injected `TimeProvider` allows application timestamps to be
controlled during testing.

## 6. Storage Architecture

### Persistent JSON Repository

`JsonFileTodoRepository` is the default storage implementation.

It maintains todo items in a JSON file and reloads the latest
stored state before repository operations.

Relevant configuration options are:

| Option | Purpose |
| --- | --- |
| `TodoStorage:FilePath` | Location of the JSON storage file |
| `TodoStorage:SeedSampleData` | Controls sample data initialization |

The default application configuration uses `data/todos.json`.

The repository combines two synchronization mechanisms:

- A static process-local `SemaphoreSlim` named `FileGate`, acquired with `WaitAsync(cancellationToken)` and released in `finally`.
- An exclusive cross-process file lock associated with the JSON path.

The cross-process lock is acquired using a `FileStream` opened
with `FileShare.None`.

The lock file is located at the absolute storage path with
the `.lock` suffix, for example `todos.json.lock`.

Only recognized cross-process sharing conflicts are retried, with the single
approved cancellable `Task.Delay` (at most 50 ms per interval within a
10-second acquisition budget). Other I/O errors propagate. The last
sharing exception is retained on timeout. Initialization happens on first
access, not in the constructor. File reads, backup copies and JSON writes
use asynchronous I/O; in-memory parsing and necessary filesystem
metadata/rename operations remain synchronous.

### Persistent Write Sequence

```mermaid
flowchart TD
    START["Repository write operation"]
    LOCAL["Acquire process-local lock"]
    CROSS["Acquire cross-process file lock"]
    LOAD["Reload latest JSON state"]
    CHANGE["Validate and apply changes"]
    TEMP["Write temporary JSON file"]
    REPLACE["Replace target JSON file"]
    RELEASE["Release locks"]
    END["Return result"]

    START --> LOCAL
    LOCAL --> CROSS
    CROSS --> LOAD
    LOAD --> CHANGE
    CHANGE --> TEMP
    TEMP --> REPLACE
    REPLACE --> RELEASE
    RELEASE --> END
```

Writing to a temporary file before replacing the target file reduces
the risk of leaving a partially written JSON document.

The locks coordinate participating repository operations and prevent
concurrent read-modify-write operations from overwriting each other.

Syntactically malformed JSON on first access is copied to a backup
before an atomic replacement is attempted. The original remains in place
until replacement succeeds. Invalid domain/schema data (including legacy
records with missing or invalid owners) is rejected without replacing the
original. Malformed JSON encountered after initialization raises an error
rather than being silently overwritten. `/health` is liveness only, not a
storage readiness check.

These mechanisms are intended for shared storage on the same host
with compatible filesystem locking and file replacement semantics.
They do not provide the full durability guarantees of a
transactional database.

See [Multi-instance JSON storage](multi-instance.md) for additional
details and verification procedures.

### In-Memory Repository

`InMemoryTodoRepository` stores items in a
`Dictionary<Guid, TodoItem>`.

A process-local `System.Threading.Lock` protects every repository
operation, including atomic batch insertion and version-checked updates,
so a concurrent collection is not needed.

Both repositories apply the same list filters and ordering
(`TodoItemListOrderComparer`: higher priority first, then older items first)
through shared code in the Data layer.

See [Use of standard .NET abstractions](dotnet-abstractions.md) for the
reasoning behind these choices.

The repository returns cloned entities to avoid exposing its
internal stored objects directly to callers.

The in-memory implementation is used by the `LoadTest` environment
and by tests that require isolated, temporary storage.

Its limitations are:

- Data is lost when the process terminates.
- Independent API instances maintain separate datasets.
- It does not exercise JSON serialization or filesystem locking.

The `LoadTest` environment must not be used to demonstrate shared
persistent storage.

### Repository Comparison

| Property | JSON repository | In-memory repository |
| --- | --- | --- |
| Persistent storage | Yes | No |
| Shared between processes | Yes, with compatible shared storage | No |
| Storage synchronization | Process-local and file locks | Process-local lock |
| Optimistic concurrency | Yes | Yes |
| Atomic batch insertion | Yes | Yes |
| Primary purpose | Normal application operation | Testing and performance measurements |

## 7. Concurrency Control

The application combines storage synchronization with optimistic
concurrency control.

Storage synchronization coordinates repository operations.
Optimistic concurrency prevents stale client updates from
overwriting newer stored values.

Each todo contains a `Version` property.

- A new todo starts at version `1`.
- A successful update increments its version by one.
- A full update requires the version previously read by the client.
- The controller checks the requested version against its observed snapshot before mapping an update.
- The repository checks the version again atomically with the update.
- A version mismatch raises `TodoConcurrencyException`.
- The REST controller translates the exception into HTTP `409 Conflict`.

```mermaid
sequenceDiagram
    participant A as Client A
    participant B as Client B
    participant API as REST API
    participant Repository as Repository

    A->>API: GET todo
    API-->>A: version = 1

    B->>API: GET todo
    API-->>B: version = 1

    A->>API: PUT todo, version = 1
    API->>Repository: Update with expected version 1
    Repository-->>API: Updated, version = 2
    API-->>A: 200 OK, version = 2

    B->>API: PUT todo, version = 1
    API->>Repository: Read current todo
    Repository-->>API: version = 2
    API-->>B: 409 Conflict
```

| Operation | Client-supplied version | Behavior |
| --- | --- | --- |
| Create | No | Initializes version to 1 |
| Create recurring todos | No | Initializes each version to 1 |
| Full update (`PUT`) | Yes | Rejects stale versions |
| Complete | No | Uses the version retrieved by the controller |
| Delete | No | Does not perform a version comparison |

A client receiving `409 Conflict` should reload the current todo
and resolve the conflict before retrying.

## 8. Validation and Error Handling

Request validation is defined primarily through DataAnnotations
on DTOs and enforced by ASP.NET Core controller validation.

Mapping handles normalization of input values, including trimming
strings and converting empty optional text to `null`.

The current public contract requires a nonblank `UserId` of 1–100
characters on write requests and in stored and returned todos.
`Description` remains optional. Both repositories enforce shared domain
validation; the JSON loader applies the same rules. Existing ownerless
records require an explicit backed-up owner migration, not a default owner.

List endpoints support optional completion and user filters.
An omitted filter is not equivalent to an invalid stored entity.

The REST API uses ASP.NET Core ProblemDetails (RFC 9457)
for standardized error responses.

| HTTP status | Meaning |
| --- | --- |
| `400 Bad Request` | Invalid request or validation failure |
| `404 Not Found` | Requested todo or route was not found |
| `409 Conflict` | Optimistic concurrency conflict |
| `415 Unsupported Media Type` | Unsupported request content type |
| `500 Internal Server Error` | Unhandled application or storage error |

Validation failures use `ValidationProblemDetails`.

`Program.cs` registers `AddProblemDetails()`, `UseExceptionHandler()`
and `UseStatusCodePages()` to support standardized error handling.

MCP tool errors use protocol-specific errors instead of REST
ProblemDetails responses.

See [OpenAPI documentation](OpenAPI.md) for endpoint contracts,
validation rules and response definitions.

## 9. Runtime Architecture

### Parallel Local Execution

Multiple API processes can run independently on the same host.

```mermaid
flowchart LR
    CLIENT["REST client"]

    subgraph HOST["Local host"]
        A["API instance A :5258"]
        B["API instance B :5259"]
        LOCK["Shared lock file"]
        JSON[("Shared todos.json")]
    end

    CLIENT --> A
    CLIENT --> B

    A --> LOCK
    B --> LOCK
    LOCK --> JSON
```

Each instance has its own:

- HTTP listener.
- Dependency injection container.
- Repository singleton.
- Process-local memory.
- Instance identifier.

All instances must use the same absolute JSON storage path
and compatible filesystem locking semantics.

The `/api/info` endpoint exposes instance information, including
a unique `instanceId`, which distinguishes independently running
API processes.

See [the multi-instance guide](multi-instance.md) for startup
commands and shared-storage verification.

### Docker Deployment

The `Dockerfile` uses a multi-stage build:

1. The .NET 10 SDK image restores and publishes the application.
2. The ASP.NET Core 10 runtime image executes the published API.

The final container runs as the non-root `app` user
and listens on HTTP port `8080`.

Docker Compose starts three API instances from the same image.

```mermaid
flowchart TD
    CLIENT["REST clients"]

    subgraph HOST["Docker host"]
        A["api-1 - 5001:8080"]
        B["api-2 - 5002:8080"]
        C["api-3 - 5003:8080"]

        subgraph VOLUME["Named volume: todo-data"]
            LOCK["/data/todos.json.lock"]
            JSON[("/data/todos.json")]
        end
    end

    CLIENT --> A
    CLIENT --> B
    CLIENT --> C

    A --> LOCK
    B --> LOCK
    C --> LOCK

    LOCK --> JSON
```

| Service | Host port | Container port |
| --- | --- | --- |
| `api-1` | 5001 | 8080 |
| `api-2` | 5002 | 8080 |
| `api-3` | 5003 | 8080 |

All three containers mount the same named volume, `todo-data`,
at `/data`.

The containers run in the `Production` environment with
JSON persistence and explicitly enabled Swagger UI.

Start the deployment from the repository root:

```powershell
docker compose up --build -d
```

Stop the deployment while preserving stored data:

```powershell
docker compose down
```

Removing the volume with `docker compose down -v` also removes
the persistent todo data.

The Compose configuration exposes individual API instances
rather than providing a load balancer.

See [Docker and Docker Compose](docker.md) for detailed deployment
and verification instructions.

## 10. MCP Server

The application provides a read-only Model Context Protocol server
within the API layer.

The MCP server uses stateless HTTP transport at `/mcp`.

It is registered only when both conditions are satisfied:

- The application runs in the `Development` environment.
- `Mcp:Enabled` is explicitly set to `true`.

The server exposes two tools:

| Tool | Purpose |
| --- | --- |
| `list_todos` | List todos with optional filters |
| `get_todo` | Retrieve an individual todo by identifier |

Both tools use the existing `ITodoRepository` abstraction and
map returned entities into public DTOs.

The MCP server does not introduce a separate persistence layer.
It does not expose write operations, resources or prompts.

```mermaid
flowchart LR
    CLIENT["MCP client"]
    SERVER["Stateless HTTP /mcp"]
    TOOLS["TodoTools"]
    MAP["TodoMapper"]
    REPO["ITodoRepository"]
    STORAGE[("Configured storage")]

    CLIENT --> SERVER
    SERVER --> TOOLS
    TOOLS --> REPO
    TOOLS --> MAP
    REPO --> STORAGE
```

MCP is not enabled in the standard Production Docker deployment.

See the [MCP section of the README](../README.md#mcp)
for setup instructions and detailed tool contracts.

## 11. AI-Assisted Development

The repository includes AI-assisted development and review
workflows based on Claude Code.

These workflows operate on the software development process.
They are separate from the runtime REST API and MCP server.

### Repository Rules

[`SOUL.md`](../SOUL.md) defines shared rules for project agents,
including:

- Architectural boundaries.
- Coding and documentation conventions.
- Domain rules and public contracts.
- Testing requirements.
- Git conventions.
- Agent permissions and operational boundaries.

### Implementation and Review Workflows

| Component | Responsibility |
| --- | --- |
| `SOUL.md` | Shared project rules and agent boundaries |
| `/issue-to-pr` | Issue analysis, scoped implementation, documentation, verification and gated publication |
| `scripts/workflow_gate.py` | Executable identity, scope, verification and publication checks |
| `/review-pr` | Pull request review against repository rules |
| `csharp-reviewer` | Independent local-candidate and PR review |

```mermaid
flowchart TD
    ISSUE["Original GitHub issue"] --> BASE["Verify trusted base"]
    BASE --> PLAN["Plan and implement"]
    PLAN --> DOCS["Documentation and OpenAPI"]
    DOCS --> QA["Exact candidate QA and issue coverage"]
    QA --> REVIEW["Independent candidate review"]
    REVIEW --> GATE["Executable verification gate"]
    GATE --> PR["Publish verified SHA"]
    PR --> POST["Optional post-PR review"]
    POST --> HUMAN["Human approval and merge"]
    QA -. scoped repair .-> DOCS
```

The mandatory independent review precedes publication. The optional
post-PR review retains the identity guard before posting a comment.
The executable helper checks stage changes and recorded evidence but
is not an operating-system sandbox. Human maintainers remain responsible
for review and merge decisions.

Further documentation:

- [Issue-to-PR workflow](../.claude/skills/issue-to-pr/README.md)
- [Pull request reviewer](../.claude/skills/review-pr/README.md)
- [Technical report with demo evaluation and benchmark](issue-to-pr.md)

## 12. Automated Testing

The solution uses xUnit for unit and integration testing.

The test project references the three production projects.

Test coverage includes:

- DTO validation.
- Entity and DTO mapping.
- Controller behavior.
- In-memory repository operations.
- JSON persistence and recovery.
- Shared-file repository synchronization.
- Optimistic concurrency.
- REST API integration.
- MCP tool contracts and integration.
- OpenAPI contract verification.
- HTTP load and performance measurements.

Run the complete test suite from the repository root:

```powershell
dotnet test UAI.ZeroVP.sln --configuration Release
```

The command output is the authoritative source for the current
number of executed, passed, failed and skipped tests.

Repository and integration tests use isolated storage where
applicable to avoid modifying developer data.

### Multi-Process Integration Test

The xUnit shared-file tests exercise independent repository objects
within a single operating system process.

A separate PowerShell script verifies shared storage using
two actual API processes.

```powershell
dotnet build UAI.ZeroVP.sln --configuration Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\scripts\test-multi-instance.ps1"
```

The script verifies:

- Unique API instance identifiers.
- Shared-data visibility.
- Optimistic concurrency conflicts.
- Forty concurrent writes.
- JSON storage integrity.

It uses temporary test storage and stops the API processes
after execution.

This script is not included in the standard xUnit test suite
or the GitHub Actions CI workflow.

## 13. Continuous Integration

The CI pipeline is defined in
[`.github/workflows/ci.yml`](../.github/workflows/ci.yml).

It runs on GitHub Actions using an `ubuntu-latest` runner
and the .NET 10 SDK, with Python 3.10 for workflow fixture and TRX checks.

```mermaid
flowchart TD
    START["Push or pull request"]
    CHECKOUT["Checkout repository"]
    SDK["Set up .NET 10 SDK and Python"]
    GATE["Workflow gate fixture tests"]
    RESTORE["Restore NuGet dependencies"]
    AUDIT["NuGet security audit"]
    BUILD["Release build"]
    TEST["Unit and integration tests"]
    RESULT["CI result"]

    START --> CHECKOUT
    CHECKOUT --> SDK
    SDK --> GATE
    GATE --> RESTORE
    RESTORE --> AUDIT
    AUDIT --> BUILD
    BUILD --> TEST
    TEST --> TRX["Validate complete TRX results"]
    TRX --> RESULT
```

The pipeline performs:

1. Repository checkout.
2. Installation of the .NET 10 SDK and Python 3.10.
3. Offline workflow gate fixture tests.
4. Dependency restoration with NuGet auditing.
5. Release build without repeating restoration.
6. Automated tests without repeating the build, complete TRX validation and artifact upload.

CI covers `main` and the documented `feat/**`, `fix/**`, `test/**`, `docs/**` branches, retaining `feature/**` and `chore/**` compatibility. Checkout does not persist credentials; the workflow uses read-only contents permission.

NuGet auditing covers direct and transitive dependencies
with the audit level set to `low`.

The configured NuGet audit warnings are treated as errors.

The CI workflow does not build Docker images or start the
Docker Compose deployment.

Successful CI execution confirms the configured automated checks.
It does not replace manual runtime verification or code review.

See [Security documentation](security.md) for more information
about dependency auditing and security-related configuration.

## 14. Architectural Decisions and Limitations

| Decision | Rationale and limitations |
| --- | --- |
| Layered architecture | Separates contracts, storage and HTTP responsibilities |
| Repository abstraction | Allows storage implementations to be selected without changing controllers |
| JSON persistence | Demonstrates shared persistent storage without an external database |
| In-memory storage | Provides isolated storage for tests and performance measurements |
| File-based synchronization | Coordinates participating processes sharing compatible local storage |
| Optimistic concurrency | Detects stale updates through explicit entity versions |
| DTO mapping | Separates public contracts from internal stored entities |
| Read-only MCP | Exposes todo queries without introducing new write operations |
| Docker Compose | Demonstrates multiple independent API instances with shared storage |
| AI-assisted development | Supports implementation and review under documented repository rules |

The project is intended for educational and small-scale deployment
scenarios.

Its JSON repository is not a replacement for a transactional
database designed for high-volume or distributed workloads.

User identifiers are application data labels, not authentication
or authorization credentials.

The application does not provide production-grade identity
management, distributed coordination or high availability.

Deployment beyond a controlled local environment requires
additional security and operational considerations.

## 15. Related Documentation

- [English README](../README.md)
- [Czech README](../README.cs.md)
- [OpenAPI documentation](OpenAPI.md)
- [Docker and Docker Compose](docker.md)
- [Multi-instance JSON storage](multi-instance.md)
- [API performance](api-performance.md)
- [HTTP load testing](api-load-testing.md)
- [MCP documentation entry point](../README.md#mcp)
- [Security](security.md)
- [Issue-to-PR technical report](issue-to-pr.md)
- [Agent and repository rules](../SOUL.md)

## 16. Documentation Verification (T3-29)

The documented architecture, Docker deployment, parallel execution
and test instructions were reviewed and verified on December 1, 2026.

The verification was performed on the `docs/t3-29-architecture`
branch, based on commit `a1f0148`.

### Verification Environment

| Component | Version |
| --- | --- |
| Operating system | Windows, x64 |
| .NET SDK | 10.0.401 |
| .NET runtime used by tests | 10.0.12 |
| WSL | 3.0.5.0 (WSL 2 backend) |
| Docker Desktop | 4.101.0 |
| Docker Engine | 29.10.1 |
| Docker Compose | 5.8.1 |
| xUnit VSTest adapter | 3.1.4 |

### Docker Verification

| Verification | Result |
| --- | --- |
| Compose configuration validation | PASS |
| Multi-stage Docker image build | PASS |
| Three API containers started | PASS |
| Shared image across all containers | PASS |
| Health endpoints | 3/3 PASS |
| Swagger UI and OpenAPI endpoints | 3/3 PASS |
| Unique instance identifiers | 3/3 PASS |
| Shared JSON storage visibility | PASS |
| Cross-container version increment | PASS |
| Stale update rejected with HTTP 409 | PASS |
| Persistence after container recreation | PASS |
| Concurrent writes across three instances | 60/60 PASS |
| Final stored todo count | 65/65 |
| Unique stored todo identifiers | 65/65 |
| All concurrently created items present | PASS |
| Shared JSON file parsing | PASS |
| Test container and volume cleanup | PASS |

Three parallel workers submitted 20 create requests each through
different API instances. All 60 writes were preserved.

The final JSON file contained four seeded items, one verification
item and 60 concurrently created items.

The first image build completed in approximately 79 seconds,
producing a 348 MB image as reported by Docker.

### Local Parallel Execution

The two-terminal startup instructions documented in both READMEs
were executed successfully using ports 5258 and 5259.

| Verification | Result |
| --- | --- |
| Two independent API processes | PASS |
| Production environment | PASS |
| Unique instance identifiers | PASS |
| Initially empty shared storage | PASS |
| Todo creation through instance A | PASS |
| Immediate retrieval through instance B | PASS |
| Matching todo data and version | PASS |

### Automated Multi-Process Integration Test

The documented PowerShell integration test completed successfully.

| Verification | Result |
| --- | --- |
| Unique instance identifiers | PASS |
| Immediate cross-process visibility | PASS |
| HTTP 409 and stale-write protection | PASS |
| Concurrent writes without data loss | 40/40 PASS |
| Valid shared JSON storage | PASS |

Final script output:

`ALL MULTI-PROCESS TESTS PASSED`

### Release Build and xUnit Tests

| Verification | Result |
| --- | --- |
| Release build | PASS |
| Total tests | 156 |
| Passed | 156 |
| Failed | 0 |
| Skipped | 0 |
| Test execution time | 6.5 seconds |
| Total test command duration | 10.2 seconds |

These numbers represent the verification performed for T3-29,
not a permanently fixed test count.

### Verification Notes

- On the first Compose execution, Docker attempted to pull the
  application image before successfully building it locally.
  The initial pull-access error did not prevent deployment.
- Docker CLI access in an existing VS Code session required
  refreshing the PATH environment variable after installation.
- Windows PowerShell required counting returned todo identifiers
  explicitly to avoid misleading collection counts when processing
  JSON arrays.
- Docker verification used a newly created test volume, which was
  removed after testing.
- No production source code changes were required.
- The verification confirms the tested scenarios and does not
  establish correctness for every possible concurrent workload.
