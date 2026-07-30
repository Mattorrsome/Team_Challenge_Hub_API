# Team Challenge Hub API

ASP.NET Core 8 Web API backing the Team Challenge Hub.

## Getting Started

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build

```bash
dotnet build
```

### Database

Migrations are applied automatically on startup (`Program.cs` calls
`Database.Migrate()` before the app starts serving requests), so a fresh
clone works with no manual step.

If you ever need to apply migrations manually (e.g. to prep a database
without starting the app), run:

```bash
dotnet ef database update --project src/TeamChallengeHub.Api
```

### Run

```bash
dotnet run --project src/TeamChallengeHub.Api
```

### Test

```bash
dotnet test
```
