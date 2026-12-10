# Team Management Service

**Developer:** Jarod Atienzo  
**Course:** DEV422  
**Project:** Fantasy Sports Team Management System

## Overview

The Team Management Service is an independent REST API responsible for creating, updating, and retrieving fantasy sports teams. It also retrieves team rosters from the Player Management Service and receives notifications when players are drafted or released.

## Technology Stack

- ASP.NET Core Web API (.NET 10)
- C# and Entity Framework Core
- Azure SQL Database
- Azure App Service
- Swagger / OpenAPI
- HttpClient for service-to-service communication

## Deployment

- **Base URL:** https://dev422teammanagement-awehgrbwh3c2h5an.eastus-01.azurewebsites.net
- **Swagger:** https://dev422teammanagement-awehgrbwh3c2h5an.eastus-01.azurewebsites.net/swagger/index.html
- **Resource group:** `rg-dev422-fantasy`
- **Source directory:** `services/TeamManagementService`

## Database

The service uses the shared Azure SQL database `FantasySportsDB` on `dev422-fantasy-sql.database.windows.net`. Team data is stored in the `teams` schema.

### Table: `teams.Teams`

| Column | SQL type | Description |
| --- | --- | --- |
| TeamId | int | Primary key, identity |
| Name | nvarchar(100) | Required team name |
| OwnerName | nvarchar(100) | Required owner name |
| CreatedAt | datetime2 | UTC creation timestamp |

Entity Framework Core manages the schema through migrations. Migration history is stored in `teams.__EFMigrationsHistory`.

The Team Service does not directly query the `players` schema. Player assignments are owned by the Player Management Service.

## API Endpoints

All paths are relative to the deployed base URL.

| Method | Endpoint | Description | Success status |
| --- | --- | --- | --- |
| GET | `/api/teams` | Retrieve all teams | 200 |
| GET | `/api/teams/{id}` | Retrieve a team by ID | 200 |
| POST | `/api/teams` | Create a team | 201 |
| PUT | `/api/teams/{id}` | Update a team | 204 |
| GET | `/api/teams/{id}/roster` | Retrieve a team's players | 200 |
| POST | `/api/teams/roster-update` | Receive a draft or release notification | 200 |

### Create a Team

`POST /api/teams`

Request body:

```json
{
  "name": "Seattle SuperSonics",
  "ownerName": "Jarod"
}
```

Example response (201 Created):

```json
{
  "teamId": 1,
  "name": "Seattle SuperSonics",
  "ownerName": "Jarod",
  "createdAt": "2026-12-09T18:00:00Z"
}
```

### Update a Team

`PUT /api/teams/1`

```json
{
  "name": "Seattle Storm",
  "ownerName": "Jarod"
}
```

Returns `204 No Content` on success or `404 Not Found` if the team does not exist.

### Retrieve a Team Roster

`GET /api/teams/1/roster`

The Team Service validates the team ID and calls the Player Management API using `GET /api/players?teamId=1` with the configured `X-Api-Key` header.

Example response:

```json
[
  {
    "playerId": 3,
    "name": "Example Player",
    "position": "PG",
    "isDrafted": true,
    "teamId": 1
  }
]
```

An existing team without players returns an empty array (`[]`). A nonexistent team returns `404 Not Found`.

### Receive Roster Notifications

`POST /api/teams/roster-update`

Example request from the Player Management Service:

```json
{
  "playerId": 3,
  "teamId": 1,
  "action": "drafted"
}
```

Supported actions are `drafted` and `released`. The endpoint validates the team, player ID and action, logs the notification, and acknowledges it with `200 OK`. It does not store a duplicate roster or persistent notification history.

## Microservice Communication

```mermaid
flowchart TD
    F[HTML Frontend] --> T[Team Management Service]
    F --> P[Player Management Service]
    T -->|GET players by team ID| P
    P -->|POST roster-update| T
    T --> TS[teams.Teams]
    P --> PS[players.Players]
    subgraph DB[Shared Azure SQL - FantasySportsDB]
        TS
        PS
    end
```

Player Management base URL:

https://dev422playermanagment-hxdwe4axfsbze6h8.eastus-01.azurewebsites.net

The Player Service is the source of truth for player assignments. When a player is drafted or released, it updates its own data and sends a notification to the Team Service. The Team Service retrieves the current roster on demand.

## Local Setup

### Prerequisites

- .NET 10 SDK
- Access to the shared Azure SQL database
- Player Management Service API key

From the repository root:

```powershell
cd services/TeamManagementService
dotnet restore
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "YOUR_SQL_CONNECTION_STRING"
dotnet user-secrets set "Services:PlayerServiceUrl" "https://dev422playermanagment-hxdwe4axfsbze6h8.eastus-01.azurewebsites.net"
dotnet user-secrets set "Services:PlayerServiceApiKey" "YOUR_PLAYER_API_KEY"
dotnet build
dotnet run
```

Open `/swagger/index.html` using the local URL printed in the terminal. The existing shared database already contains the Team table; no additional migrations are needed for normal testing.

For an authorized new database setup, apply the existing migrations with `dotnet ef database update` after configuring the appropriate connection string.

## Azure Configuration

| Configuration | Azure location | Purpose |
| --- | --- | --- |
| DefaultConnection | Connection strings (SQLAzure) | Shared Azure SQL connection |
| Services__PlayerServiceUrl | App settings | Player Service base URL |
| Services__PlayerServiceApiKey | App settings | Player Service authentication |

Secrets are stored in .NET user secrets locally and Azure environment configuration in production. Do not commit passwords, connection strings containing credentials, or API keys to GitHub.

CORS is configured for frontend access. The local development origin is `http://127.0.0.1:5500`. Add the deployed frontend origin when available.

## Error Handling

| Status | Meaning |
| --- | --- |
| 400 | Invalid request data or roster action |
| 404 | Team not found |
| 500 | Missing Player Service configuration or unexpected server error |
| 502 | Player Service returned an unsuccessful response |
| 503 | Player Service request failed due to connectivity |
| 504 | Player Service request timed out |

## Testing Guide

The following workflow was manually tested using Swagger, the HTML frontend, and SSMS. Example IDs should be replaced with existing test records.

1. Create a team and verify the `201 Created` response.
2. Retrieve all teams and retrieve the new team by ID.
3. Update the team and verify the changes with a GET request.
4. Draft an available player to the team using the Player Management API.
5. Confirm the draft response includes `teamServiceNotified: true`.
6. Retrieve the team roster and verify the drafted player appears.
7. Release the player and confirm the notification succeeds.
8. Retrieve the roster again and verify the released player is no longer listed.
9. Verify team data persistence in SSMS:

```sql
SELECT * FROM teams.Teams;
```

10. Test the Create Team, View Teams, and View Roster features in `frontend/index.html`.

## Security and Current Limitations

- The Team Management API is currently unauthenticated for the classroom demonstration. Its public write endpoints should only be used with test data. API authentication remains a potential assignment compliance gap and should be confirmed with the instructor.
- Requests from the Team Service to the Player Service use an API key over HTTPS.
- The shared database account has permissions across service schemas; separation is enforced by application code rather than separate database identities.
- The Azure SQL firewall allows Azure services, which is broader than a service-specific firewall allowlist.
- Notifications are acknowledged and logged, not persisted or retried by the Team Service.
- Automated test coverage is not documented here; the testing described above is manual.

## Status

The Team Management Service is deployed and its core endpoints and Player Service integration have been manually verified. Team Management frontend functionality has also been tested locally against the deployed API. Frontend hosting and integration with the remaining services are separate project tasks.
