# Docker and Docker Compose

## Overview

The ToDo API can run as a container. `docker-compose.yml` starts
**three API instances** on distinct host ports that share one persistent
JSON storage file through a named Docker volume.

| File                 | Purpose                                              |
|----------------------|------------------------------------------------------|
| `Dockerfile`         | Multi-stage build (SDK → slim ASP.NET runtime image) |
| `docker-compose.yml` | Three API replicas + shared `todo-data` volume       |
| `.dockerignore`      | Keeps build outputs, tests and docs out of the image |

## Requirements

- Docker Desktop / Docker Engine with Docker Compose v2 or later

## Build the image

From the repository root:

```powershell
docker build -t uai-zerovp-api .
```

The image:

- uses `mcr.microsoft.com/dotnet/sdk:10.0` for restore/publish and
  `mcr.microsoft.com/dotnet/aspnet:10.0` for runtime,
- runs as the non-root `app` user,
- listens on port `8080` (HTTP only),
- stores todos in `/data/todos.json` (`TodoStorage__FilePath`),
- installs `curl` and defines a `HEALTHCHECK` that calls `/health` every
  30 seconds; `docker ps` shows the container as `healthy` or `unhealthy`,
- stops at startup when `/data` is not writable or `todos.json` is invalid.
  The file is not overwritten; inspect the reason with `docker logs <container>`.

## Run multiple instances

```powershell
docker compose up --build -d
```
On the first execution, Compose may attempt to pull the application
image before building it locally. An initial pull-access warning
is not a deployment failure if the subsequent local build and
container startup complete successfully.

| Service | URL                     |
|---------|-------------------------|
| api-1   | http://localhost:5001   |
| api-2   | http://localhost:5002   |
| api-3   | http://localhost:5003   |

Swagger UI is enabled in Compose (`Swagger__Enabled=true`) at `/swagger`,
health check at `/health`.

Stop the instances:

```powershell
docker compose down          # keeps the data volume
docker compose down -v       # also deletes the shared data
```

### Resetting legacy demonstration data

Storage files created before mandatory `UserId` validation may contain
records without valid owners. Such records are rejected without
overwriting the original storage file.

For disposable demonstration environments only:

```powershell
docker compose down -v
docker compose up -d
```

## Verifying shared storage

Each instance reports a different `instanceId`:

```powershell
Invoke-RestMethod http://localhost:5001/api/info
Invoke-RestMethod http://localhost:5002/api/info
```

Create a todo through instance 1 and read it through instance 2:

```powershell
$task = Invoke-RestMethod `
    -Uri http://localhost:5001/api/todos `
    -Method Post `
    -ContentType "application/json" `
    -Body '{"title":"Docker shared storage test","userId":"demo-user","priority":"Normal"}'

Invoke-RestMethod "http://localhost:5002/api/todos/$($task.id)"
```

Persistence check – the todo must still exist after recreating containers:

```powershell
docker compose down
docker compose up -d
Invoke-RestMethod "http://localhost:5003/api/todos/$($task.id)"
```

Inspect the shared file directly:

```powershell
docker compose exec api-1 cat /data/todos.json
```

## Concurrency

All containers mount the same volume on the same host, so the existing
cross-process file lock (`todos.json.lock`), atomic file replacement and
optimistic concurrency (`version`, HTTP 409) described in
[multi-instance.md](multi-instance.md) apply unchanged.

## CI

GitHub Actions (`.github/workflows/ci.yml`) intentionally does **not** build
the container. It keeps running the standard `dotnet restore / build / test`
steps directly on the runner OS.

## T3-33 verification and deployment boundary

The verification used the isolated Compose project `t333-verify` with three Linux containers and the shared named volume. All three returned HTTP 200 on `/health`, had distinct instance IDs, preserved all 60 successful concurrent writes, rejected a stale update with HTTP 409, and retained 65 items (65 unique IDs) after restart. Exact acknowledged IDs, titles, owners and versions were compared. The test project and its volume were removed afterward.

Published ports are not restricted to loopback by the default Compose configuration. REST and MCP do not provide authentication; use a trusted isolated demonstration network or explicitly bind ports to loopback. `/health` is liveness, not readiness.
