---
sessionId: session-261124-115250-1sok
---

# Requirements

### Overview & Goals
Fix `http://127.0.0.1:5080: address already in use` when starting `AIApp.Server`. The API must listen on a free HTTP port without breaking the WASM client (`ApiBaseUrl` is HTTPS `https://localhost:7239/`).


### Scope
**In scope**
- Change Server HTTP URL off `5080` in `UI/Server/Properties/launchSettings.json`.
- Remove leftover root `AIApp.Api` / `AIApp.Shared` that still occupy the old ports if launched.
- Keep HTTPS `7239` as the client API base unless that port is also busy.

**Out of scope**
- Changing `UI/Server/Program.cs` (it does not bind URLs).
- Auth, extra endpoints, Docker.

### Functional Requirements
- `dotnet run` on `AIApp.Server` binds without EADDRINUSE.
- `GET /api/weatherforecast` still works on the new HTTP URL and on `https://localhost:7239`.
- Client `wwwroot/appsettings.json` still points at a reachable API origin.

# Technical Design

### Current Implementation
- `Program.cs` only maps CORS + `GET /api/weatherforecast`; listen URLs come from launch settings.
- `https` profile: `https://localhost:7239;http://localhost:5080`.
- `http` profile: `http://localhost:5080` only.
- Client `ApiBaseUrl`: `https://localhost:7239/`.
- Root `AIApp.Api` still exists (bin/obj); a previous instance or that old host is the typical 5080 holder.

### Key Decisions
- **Move HTTP to `5180`**, keep HTTPS `7239` so WASM config does not change.
- **Do not hardcode URLs in `Program.cs`.**
- **Delete leftover `AIApp.Api` and `AIApp.Shared`** source folders so they cannot be started again on 5080.

### Proposed Changes
Update `applicationUrl` in both Server profiles from `5080` to `5180`.

Remove unused root `AIApp.Api` and `AIApp.Shared` (the live projects are `UI/Server` and `Shared/`).

If 7239 is also taken, only then change HTTPS and `ApiBaseUrl` together.

### File Structure
- **Modify** `UI/Server/Properties/launchSettings.json` (`5080` → `5180`)
- **Remove** leftover `AIApp.Api/`, `AIApp.Shared/` at repo root
- **Unchanged** `UI/Server/Program.cs`, `UI/Client/wwwroot/appsettings.json` (still `https://localhost:7239/`)

### Risks
- Something else may still hold 5180; pick the next free port if so.
- Killing an unrelated process on 5080 is worse than changing our URL.

# Testing

### Validation Approach
Start `AIApp.Server` (https profile); confirm it binds `7239` and `5180`. GET `/api/weatherforecast` on both.

### Key Scenarios
- Second start of Server fails only if those new ports are taken, not 5080.
- Client still uses HTTPS 7239.

### ✓ Step 1: Apply planned port cleanup and verify the API

### ✓ Step 2: Move HTTPS off 7239 and keep client ApiBaseUrl in sync

### ✓ Step 3: Stop sharing HTTP 5181 on the HTTPS profile

### ✓ Step 4: Ensure endpoint routing executes the hosted UI fallback
