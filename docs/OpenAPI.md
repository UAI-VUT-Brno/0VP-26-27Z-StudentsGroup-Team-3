# OpenAPI 3.1 API Documentation

The API uses the built-in OpenAPI support in .NET 10
(`Microsoft.AspNetCore.OpenApi`) complemented by Swagger UI.

The OpenAPI specification documents all REST API operations,
including the health check endpoint, request and response schemas,
validation constraints, and supported response status codes.

## Runtime Documentation Access

- **Interactive Swagger UI:** `http://localhost:5258/swagger`
- **OpenAPI 3.1 specification (JSON):** `http://localhost:5258/openapi/v1.json`
- **Committed specification:** [openapi.json](openapi.json)

Swagger and the runtime OpenAPI document are enabled by default
in the Development environment and can be explicitly enabled
using the `Swagger:Enabled` configuration setting.

## Covered Endpoints and Response Status Codes

All nine API operations include a summary, description, and
documented response status codes in the OpenAPI specification.

| Method | Endpoint | Response status codes |
|---|---|---|
| GET | `/api/info` | 200 |
| GET | `/api/todos` | 200, 400 |
| GET | `/api/todos/{id}` | 200, 404 |
| POST | `/api/todos` | 201, 400, 415 |
| POST | `/api/todos/repeat` | 201, 400, 415 |
| PUT | `/api/todos/{id}` | 200, 400, 404, 409, 415 |
| POST | `/api/todos/{id}/complete` | 200, 404, 409 |
| DELETE | `/api/todos/{id}` | 204, 404 |
| GET | `/health` | 200, 503 |

### Response Status Codes

| Code | Meaning |
|---|---|
| 200 | Successful request |
| 201 | Todo item or recurring occurrences created |
| 204 | Successful deletion without a response body |
| 400 | Request or query parameter validation failed |
| 404 | Resource or route not found |
| 409 | Optimistic concurrency conflict |
| 415 | Unsupported request media type |
| 503 | Unhealthy API instance |

### Health Check

`GET /health` reports the current application health status
as a plain-text liveness response. It does not check storage readiness.

- `200 OK`: Healthy or degraded.
- `503 Service Unavailable`: Unhealthy.

The health check is explicitly included in the OpenAPI document
using a document transformer because it is not automatically
discovered by API Explorer.

### Data Schemas

Request and response DTOs include XML documentation describing
their properties and supported validation constraints.

Todo priorities are represented as string enum values:

- `Low`
- `Normal` (default)
- `High`

Standard API errors use `ProblemDetails` or
`ValidationProblemDetails` where applicable.

## Weekly Recurring Todo Creation

### POST /api/todos/repeat

Creates a sequence of independent todo items with weekly due dates.

The first occurrence is created at `firstDueAtUtc`. Each additional occurrence is scheduled exactly seven days after the previous one.

The total number of created items is `repeatCount + 1`.

### Request Body

```json
{
  "title": "Weekly team meeting",
  "userId": "demo-user",
  "description": "Project status meeting",
  "priority": "High",
  "firstDueAtUtc": "2026-10-20T10:00:00Z",
  "repeatCount": 3
}
```

### Request Validation

| Field | Validation |
|---|---|
| `title` | Required, 1–200 characters |
| `description` | Optional, maximum 1000 characters |
| `userId` | Required, nonblank, 1–100 characters |
| `priority` | Valid TodoPriority value; defaults to Normal |
| `firstDueAtUtc` | Required, valid UTC date and time (offset +00:00) |
| `repeatCount` | Required integer between 1 and 52 |

The recurrence sequence must not exceed the supported DateTimeOffset range.

Invalid requests return `400 Bad Request` with standard `ValidationProblemDetails`. No todo items are created when request validation fails.

### Successful Response

**HTTP 201 Created**

The response contains an array of `repeatCount + 1` created todo items.

Example response (IDs and creation timestamps are illustrative):

```json
[
  {
    "id": "c7c1d760-1234-4567-8901-111111111111",
    "title": "Weekly team meeting",
    "description": "Project status meeting",
    "userId": "demo-user",
    "priority": "High",
    "isCompleted": false,
    "createdAtUtc": "2026-10-19T20:00:00+00:00",
    "dueAtUtc": "2026-10-20T10:00:00+00:00",
    "completedAtUtc": null,
    "version": 1
  },
  {
    "id": "c7c1d760-1234-4567-8901-222222222222",
    "title": "Weekly team meeting",
    "description": "Project status meeting",
    "userId": "demo-user",
    "priority": "High",
    "isCompleted": false,
    "createdAtUtc": "2026-10-19T20:00:00+00:00",
    "dueAtUtc": "2026-10-27T10:00:00+00:00",
    "completedAtUtc": null,
    "version": 1
  }
]
```

The example shows only the first two occurrences. The complete response contains four items for `repeatCount: 3`.

### Recurrence Behavior

- Every occurrence has a unique identifier.
- Title, description, priority and user identifier are copied to each occurrence.
- Every occurrence starts incomplete.
- Every occurrence has its own due date.
- Completing or deleting one occurrence does not affect the others.
- Occurrences are regular todo items, not persistent recurrence rules.
- In normal application environments, items are stored in persistent JSON storage and survive restarts when the storage file is preserved. The `LoadTest` environment uses non-persistent in-memory storage.

### Backward Compatibility

The regular `POST /api/todos` endpoint does not accept a due date; it requires `userId`.

Tasks created without a due date have `dueAtUtc: null`. The `dueAtUtc` field is included in the standard todo API response.


## User Identification and "My Tasks" Filtering

Every todo must have a nonblank string user identifier (`userId`).
It is a simple label, not an authentication mechanism.

### Assigning a user

`userId` must be sent in the body of `POST /api/todos`, `POST /api/todos/repeat`
and `PUT /api/todos/{id}`:

```json
{
  "title": "Prepare presentation",
  "priority": "High",
  "userId": "karel"
}
```

| Field | Validation |
|---|---|
| `userId` | Required, nonblank, 1–100 characters |

- Surrounding whitespace is trimmed (`" karel "` is stored as `"karel"`).
- A missing, null, empty or whitespace-only owner is rejected with HTTP 400.
- `PUT` replaces the editable fields, requires `userId` and preserves an existing recurrence due date.

The `userId` field is included in every todo response as a non-null string.

### Filtering

`GET /api/todos` accepts an optional `userId` query parameter:

| Request | Result |
|---|---|
| `GET /api/todos` | All todos (all users) |
| `GET /api/todos?userId=karel` | Only todos of user `karel` |
| `GET /api/todos?userId=karel&isCompleted=false` | Open todos of user `karel` |

- Matching is exact and case-sensitive (`karel` ≠ `Karel`).
- An empty `userId` parameter is ignored (no filtering).

## Priority Filtering

`GET /api/todos` accepts an optional `priority` query parameter that returns only todos with the given priority.
Supported values are the `TodoPriority` names `Low`, `Normal` and `High`.

| Request | Result |
|---|---|
| `GET /api/todos?priority=High` | Only todos with priority `High` |
| `GET /api/todos?userId=karel&priority=High` | High-priority todos of user `karel` |
| `GET /api/todos?userId=karel&isCompleted=false&priority=High` | Open high-priority todos of user `karel` |

- The filter is optional; omitting `priority` returns todos of all priorities.
- `priority` can be combined with `userId` and `isCompleted`. When several filters are supplied, a todo must match all of them.
- The list order (priority, then creation date) is unchanged.
- An invalid value, such as `priority=Urgent` or the undefined numeric value `priority=5`, returns `400 Bad Request` with `ValidationProblemDetails` (`application/problem+json`). No stored data is changed.

### Backward Compatibility

- Mandatory ownership is an intentional breaking write/response change in T3-33. Clients must include a real owner in every write request. PUT must send the version from the snapshot being updated; both stale and ahead versions conflict.
- Existing JSON with missing or invalid ownership is rejected without modifying the original. Back up the file and explicitly assign actual owners offline before retrying. No implicit migration or fabricated owners.

## Optimistic Concurrency Control

Updates via `PUT /api/todos/{id}` require optimistic concurrency control to prevent lost updates across multiple clients and instances:

- The request body must include the `version` property with a minimum value of `1`.
- A successful update increments the stored `version` by `1`.
- If the supplied `version` does not match the currently stored version, the update is rejected with `409 Conflict`, leaving stored data unchanged.
- Existing clients performing `PUT` requests must be updated to retrieve and send the current `version`.
- `POST /api/todos/{id}/complete` does not require a `version`. Completing a todo increments its `version`; completing an already completed todo returns `200 OK` with the unchanged todo and keeps its `version`.

## Request Validation and Error Handling

The API provides standardized RFC 9457 `ProblemDetails` and `ValidationProblemDetails` responses:

The canonical response media types are:

| Response | Media type |
|---|---|
| HTTP 200 / 201 (ToDo API) | `application/json` |
| HTTP 204 | No response body |
| HTTP 400 / 404 / 409 / 415 | `application/problem+json` |
| Health HTTP 200 / 503 | `text/plain` |

The OpenAPI specification documents these canonical media types. Runtime content negotiation remains supported by ASP.NET Core; the metadata transformer does not restrict it. Regression tests verify the default REST response media types. The error-handling behavior includes:

- **Invalid Requests:** Malformed JSON, missing required fields, or invalid parameter types return `400 Bad Request`.
- **Unsupported Content-Type:** Non-JSON payloads for write requests return `415 Unsupported Media Type`.
- **Unknown Routes and Nonexistent IDs:** Unknown paths under `/api` or validly formatted IDs that do not exist return `404 Not Found`.
- **Unsupported Methods:** Invoking unsupported HTTP methods on existing routes returns `405 Method Not Allowed` with a valid `Allow` header.
- **Unknown Parameters and Fields:** Extra query parameters or unexpected JSON properties in request bodies are ignored and not persisted. Known fields continue to be strictly validated.
- **State Isolation:** Rejected requests do not modify stored items or increment version counters.
- **Malformed IDs:** Todo ID routes use the `{id:guid}` constraint. An incorrectly formatted GUID does not match the route and returns `404 Not Found`.
- **Invalid Query Values:** Invalid values of known typed query parameters, such as `isCompleted=not-a-boolean` or `priority=Urgent`, return `400 Bad Request` with validation errors.
- **Required Fields:** Unknown JSON properties do not bypass required-field validation.

## Regenerating the OpenAPI Specification

The committed `docs/openapi.json` file must be regenerated
whenever the documented API contract changes.

Run the following command from the repository root:

```shell
dotnet run --project src/UAI.ZeroVP.API --configuration Release --no-launch-profile --urls http://localhost:5258 -- --Swagger:Enabled=true
```

This explicitly enables Swagger, including outside `Development`. With the API running on port 5258, export the specification
from another terminal.

### Windows (PowerShell)

```powershell
Invoke-WebRequest -Uri http://localhost:5258/openapi/v1.json -UseBasicParsing -OutFile docs/openapi.json -ErrorAction Stop
```

### Linux / macOS

```bash
curl --fail --silent --show-error http://localhost:5258/openapi/v1.json -o docs/openapi.json
```

Review the generated changes before committing the specification.

## Automated OpenAPI Contract Check

The integration test `OpenApiContractTests` verifies that the
committed specification matches the document generated by the API.

The test uses `WebApplicationFactory` with isolated in-memory
storage and explicitly enabled Swagger documentation.

Both JSON documents are compared structurally after normalization:

- Environment-specific server addresses are excluded.
- String line endings are normalized for Windows and Linux.
- JSON formatting and object property order do not affect equality.

Changes to the documented endpoints, response codes, schemas,
validation constraints, or descriptions cause the test to fail
unless the committed specification is regenerated.

Run the contract check independently:

```shell
dotnet test UAI.ZeroVP.sln --configuration Release --filter FullyQualifiedName~OpenApiContractTests
```

The check is also executed automatically as part of the existing
CI pipeline and the complete test suite.

### Verification

The following scenarios were verified during implementation:

| Scenario | Expected result | Observed result |
|---|---|---|
| Generated and committed specifications match | PASS | PASS |
| Endpoint description changes without regeneration | FAIL | FAIL |

The temporary change used for negative verification was reverted.

When the contract check fails, regenerate `docs/openapi.json`,
review the differences, and rerun the tests before committing.
