# Player Management Service — Architecture, Database & API Documentation

## 1. Service Responsibility & System Architecture
The **Player Management Service** is an independent ASP.NET Core Web API (.NET 9) responsible for:
- maintaining the fantasy basketball player pool
- filtering players by availability, position, or team
- and handling player draft and release workflows[cite: 2]. 

All microservices connect to a shared **Azure SQL Database (`FantasySportsDB`)** using isolated schemas (`players`, `teams`, `performance`)[cite: 2].
Services never query another service's schema directly; cross-service updates occur exclusively via authenticated REST API calls (`X-Api-Key`)[cite: 2].

```
+-------------------------------------------------------------------+
|                   Frontend Client (index.html)                    |
+--------+------------------------+------------------------+--------+
         |                        |                        |
         v (HTTPS + X-Api-Key)    v (HTTPS + X-Api-Key)    v
+-----------------+      +-----------------+      +-----------------+
| Team Management |<---->|     Player      |      |   Performance   |
|     Service     | REST |   Management    |      |    Tracking     |
|                 |      |     Service     |      |     Service     |
+--------+--------+      +--------+--------+      +--------+--------+
         |                        |                        |
         v                        v                        v
+-------------------------------------------------------------------+
|            Azure SQL Database: FantasySportsDB                    |
|  [teams.Teams]        [players.Players]   [performance.Stats]     |
+-------------------------------------------------------------------+
```

### Service Discovery & Environment Configuration
| Setting / Variable | Purpose |
| :--- | :--- |
| `ConnectionStrings:DefaultConnection` | Azure SQL connection string to `FantasySportsDB` |
| `ApiKey` | Secret API key validated via `X-Api-Key` request header |
| `Services:TeamServiceUrl` | Base URL of the deployed Team Management Service (`Services__TeamServiceUrl` in Azure) |
| **Deployed Base URL** | `https://<your-player-service>.azurewebsites.net` *(This is a placeholder URL; update once deployed)* |

---

## 2. Database Schema (`players` Schema)
The Player Management Service exclusively owns and queries `players.Players` inside `FantasySportsDB`[cite: 2]:

```sql
CREATE TABLE players.Players (
    PlayerId INT IDENTITY(1,1) PRIMARY KEY,
    Name NVARCHAR(100) NOT NULL,
    Position NVARCHAR(50) NOT NULL,
    IsDrafted BIT NOT NULL DEFAULT 0,
    TeamId INT NULL
);
```
* **Schema Isolation:** `TeamId` is stored as a logical reference without a cross-schema foreign key constraint so services remain loosely coupled and independently deployable[cite: 2].
* **Seed Data:** Pre-populated with 20 basketball players (4 per position: Point Guard, Shooting Guard, Small Forward, Power Forward, Center).

---

## 3. REST API Endpoints

**Authentication & CORS:**
* CORS is enabled to allow cross-origin browser calls from `index.html`.
* All `/api/*` endpoints require a valid `X-Api-Key` header[cite: 2]. Requests missing or supplying an invalid key receive `401 Unauthorized`.

### A. Get All / Filtered Players
* **Endpoint:** `GET /api/players`
* **Optional Query Parameters:**
  * `availableOnly=true` — Returns only undrafted players (`isDrafted = false`)
  * `teamId={int}` — Returns players assigned to a specific team
  * `position={string}` — Filters by position (e.g., `Point Guard`, `Center`)
* **Response (`200 OK`):**
```json
[
  {
    "playerId": 1,
    "name": "Stephen Curry",
    "position": "Point Guard",
    "isDrafted": false,
    "teamId": null
  }
]
```

### B. Get Player by ID
* **Endpoint:** `GET /api/players/{id}`
* **Responses:** `200 OK` (player JSON object) or `404 Not Found`.

### C. Draft a Player
* **Endpoint:** `POST /api/players/draft`
* **Headers:** `Content-Type: application/json`, `X-Api-Key: <your-api-key>`
* **Request Body:**
```json
{
  "playerId": 1,
  "teamId": 1
}
```
* **Behavior:** Marks `isDrafted = true`, assigns `teamId`, persists to `players.Players`, and sends an asynchronous `POST` notification to `{TeamServiceUrl}/api/teams/roster-update`. If the Team Management Service is offline or unconfigured, the draft still succeeds with `"teamServiceNotified": false`[cite: 2].
* **Response (`200 OK`):**
```json
{
  "message": "Jalen Brooks drafted to Team 1.",
  "player": {
    "playerId": 1,
    "name": "Jalen Brooks",
    "position": "Point Guard",
    "isDrafted": true,
    "teamId": 1
  },
  "teamServiceNotified": true
}
```
* **Error Responses:** `400 Bad Request` (player already drafted), `401 Unauthorized` (invalid/missing API key), `404 Not Found` (invalid `playerId`).

### D. Release a Player
* **Endpoint:** `POST /api/players/release`
* **Headers:** `Content-Type: application/json`, `X-Api-Key: <your-api-key>`
* **Request Body:**
```json
{
  "playerId": 1,
  "teamId": 1
}
```
* **Behavior:** Resets `isDrafted = false` and `teamId = null` in `players.Players` and notifies the Team Management Service.
* **Response (`200 OK`):**
```json
{
  "message": "Jalen Brooks released from Team 1.",
  "player": {
    "playerId": 1,
    "name": "Jalen Brooks",
    "position": "Point Guard",
    "isDrafted": false,
    "teamId": null
  },
  "teamServiceNotified": true
}
```

---

## 4. Testing & Validation Guide

### Standalone Testing (Fault Tolerance)
1. **Security Check:** Send `GET /api/players` without an `X-Api-Key` header -> Confirm `401 Unauthorized`[cite: 2].
2. **Pool Retrieval:** Send `GET /api/players` with a valid `X-Api-Key` -> Confirm `200 OK` returning all 20 basketball players.
3. **Resilient Draft:** Send `POST /api/players/draft` (`{"playerId": 1, "teamId": 1}`) while the Team Management Service is offline -> Confirm `200 OK` with `"teamServiceNotified": false`, verifying independent operation[cite: 2].
4. **Reset Pool:** Send `POST /api/players/release` (`{"playerId": 1, "teamId": 1}`) -> Confirm `isDrafted` returns to `false`.

### Integration Testing (Cross-Service Workflow)
1. Create a team via the Team Management Service (`POST /api/teams`) to obtain a `teamId`[cite: 2].
2. Draft 5 players (one per position) via `POST /api/players/draft` -> Confirm `"teamServiceNotified": true`[cite: 2].
3. Query `GET /api/teams/{teamId}` on the Team Management Service -> Confirm it retrieves the drafted player details from `GET /api/players?teamId={teamId}`[cite: 2].
4. Run a simulated game in the Performance Tracking Service -> Confirm player stats and Leaderboard rankings update accordingly[cite: 2].