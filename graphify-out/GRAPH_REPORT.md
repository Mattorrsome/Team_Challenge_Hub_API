# Graph Report - .  (2026-08-08)

## Corpus Check
- Corpus is ~32,428 words - fits in a single context window. You may not need a graph.

## Summary
- 470 nodes · 932 edges · 19 communities (18 shown, 1 thin omitted)
- Extraction: 98% EXTRACTED · 2% INFERRED · 0% AMBIGUOUS · INFERRED: 21 edges (avg confidence: 0.79)
- Token cost: 181,613 input · 0 output

## Community Hubs (Navigation)
- Project Namespace Map
- Users Controller Action Surface
- Claude AI Drafting Internals
- Challenges Endpoint Test Harness
- Controller & Data Access Plumbing
- Specs & Design Rationale
- Launch & Environment Config
- Challenge Domain Model
- EF Core Migrations
- Integration Test Fixtures
- AI Draft Service Interface
- NuGet Package Dependencies
- Controller Base Plumbing
- Auth Endpoint Tests
- Draft Failure Endpoint Tests
- Challenge Service Unit Tests
- Claims Principal Extension Tests
- Core Domain Entities
- Misc (thin)

## God Nodes (most connected - your core abstractions)
1. `ChallengesEndpointTests` - 38 edges
2. `Challenge` - 18 edges
3. `ChallengesController` - 17 edges
4. `TeamChallengeHub.Api.Data.Entities` - 17 edges
5. `ClaudeAiDraftService` - 16 edges
6. `ClaudeAiDraftServiceTests` - 16 edges
7. `TeamChallengeHub.Api.Data` - 15 edges
8. `ChallengeService` - 15 edges
9. `TeamChallengeHub.Api.Services` - 14 edges
10. `AuthEndpointTests` - 14 edges

## Surprising Connections (you probably didn't know these)
- `Program` --references--> `MockAiDraftService`  [EXTRACTED]
  src/TeamChallengeHub.Api/Program.cs → docs/specs/2026-07-27-backend-design.md
- `Append-only decision log` --semantically_similar_to--> `Team Challenge Hub — Challenge Ownership (Backend) Spec`  [INFERRED] [semantically similar]
  .claude/compress-spec-plan/SKILL.md → docs/specs/2026-08-05-challenge-ownership-backend.md
- `Compress spec/plan compaction process` --semantically_similar_to--> `Team Challenge Hub API Implementation Plan`  [INFERRED] [semantically similar]
  .claude/compress-spec-plan/SKILL.md → docs/superpowers/plans/2026-07-29-backend-api.md
- `Program` --references--> `ChallengeService`  [EXTRACTED]
  src/TeamChallengeHub.Api/Program.cs → docs/superpowers/plans/2026-07-29-backend-api.md
- `Program` --references--> `ClaudeAiDraftService`  [EXTRACTED]
  src/TeamChallengeHub.Api/Program.cs → docs/specs/2026-08-06-claude-ai-drafting-design.md

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **AI Drafting Provider Seam (IAiDraftService swap point)** — src_teamchallengehub_api_services_iaidraftservice_iaidraftservice, src_teamchallengehub_api_services_mockaidraftservice_mockaidraftservice, src_teamchallengehub_api_services_claudeaidraftservice_claudeaidraftservice, src_teamchallengehub_api_services_aidraftingoptions_aidraftingoptions, docs_specs_2026_08_06_claude_ai_drafting_design [EXTRACTED 1.00]
- **Auth & Session Flow (signup/signin/session/role)** — src_teamchallengehub_api_controllers_authcontroller_authcontroller, src_teamchallengehub_api_extensions_claimsprincipalextensions_claimsprincipalextensions, src_teamchallengehub_api_data_entities_user_user, src_teamchallengehub_api_data_entities_userrole_userrole, src_teamchallengehub_api_data_dbseeder_dbseeder [EXTRACTED 1.00]
- **Challenge Status Transition & Ownership Enforcement** — src_teamchallengehub_api_services_challengeservice_challengeservice, src_teamchallengehub_api_data_entities_challengestatus_challengestatus, src_teamchallengehub_api_controllers_challengescontroller_challengescontroller, docs_specs_2026_07_27_backend_design_status_transition_rules, docs_specs_2026_08_05_challenge_ownership_backend_owner_or_admin_rule [INFERRED 0.85]

## Communities (19 total, 1 thin omitted)

### Community 0 - "Project Namespace Map"
Cohesion: 0.05
Nodes (28): TeamChallengeHub.Api.Data, TeamChallengeHub.Api.DTOs, TeamChallengeHub.Api.Tests.Integration, TeamChallengeHub.Api.Controllers, TeamChallengeHub.Api.Tests.Unit, TeamChallengeHub.Api.Services, TeamChallengeHub.Api.Data.Entities, TeamChallengeHub.Api.Extensions (+20 more)

### Community 1 - "Users Controller Action Surface"
Cohesion: 0.12
Nodes (23): ActionResult, HttpDelete, HttpGet, HttpPost, HttpPut, IActionResult, List, Task (+15 more)

### Community 2 - "Claude AI Drafting Internals"
Cohesion: 0.10
Nodes (16): AnthropicClient, Func, ILogger, int, JsonOutputFormat, Message, AiDraftingOptions, AiDraftingProvider (+8 more)

### Community 3 - "Challenges Endpoint Test Harness"
Cohesion: 0.16
Nodes (6): HttpClient, Task, Fact, HttpClient, Task, ChallengesEndpointTests

### Community 4 - "Controller & Data Access Plumbing"
Cohesion: 0.08
Nodes (25): Authorize, DbContext, DbSet, IDisposable, SqliteConnection, ActionResult, HttpGet, HttpPost (+17 more)

### Community 5 - "Specs & Design Rationale"
Cohesion: 0.06
Nodes (40): Append-only decision log, Compress spec/plan compaction process, Gap Analysis — Team Challenge Hub API (2026-07-31), Team Challenge Hub — ASP.NET Core API Design Spec, Deletion Rules — selected option cannot be deleted, Human Review Gate, Status Transition Rules (AllowedTransitions), Team Challenge Hub — Auth & Roles (Backend) Spec (+32 more)

### Community 6 - "Launch & Environment Config"
Cohesion: 0.07
Nodes (28): ASPNETCORE_ENVIRONMENT, applicationUrl, commandName, dotnetRunMessages, environmentVariables, launchBrowser, launchUrl, applicationUrl (+20 more)

### Community 7 - "Challenge Domain Model"
Cohesion: 0.15
Nodes (13): Dictionary, DateTime, List, Challenge, ChallengeStatus, DateTime, SolutionOption, Error (+5 more)

### Community 8 - "EF Core Migrations"
Cohesion: 0.11
Nodes (11): TeamChallengeHub.Api.Migrations, Migration, ModelSnapshot, MigrationBuilder, ModelBuilder, InitialCreate, MigrationBuilder, ModelBuilder (+3 more)

### Community 9 - "Integration Test Fixtures"
Cohesion: 0.19
Nodes (8): IClassFixture, Fact, Task, ChallengeInputCapTests, CustomWebApplicationFactory, Fact, Task, UsersEndpointTests

### Community 10 - "AI Draft Service Interface"
Cohesion: 0.11
Nodes (12): IReadOnlyList, Task, IAiDraftService, IReadOnlyList, Task, MockAiDraftService, IReadOnlyList, Task (+4 more)

### Community 11 - "NuGet Package Dependencies"
Cohesion: 0.12
Nodes (13): Anthropic (12.39.0), coverlet.collector (6.0.0), Microsoft.AspNetCore.Mvc.Testing (8.0.11), Microsoft.EntityFrameworkCore.Design (8.0.11), Microsoft.EntityFrameworkCore.Sqlite (8.0.11), Microsoft.Extensions.Identity.Core (8.0.11), Microsoft.NET.Test.Sdk (17.8.0), xunit (2.5.3) (+5 more)

### Community 12 - "Controller Base Plumbing"
Cohesion: 0.18
Nodes (11): ControllerBase, ActionResult, HttpDelete, HttpGet, HttpPut, IActionResult, List, Task (+3 more)

### Community 13 - "Auth Endpoint Tests"
Cohesion: 0.36
Nodes (3): Fact, Task, AuthEndpointTests

### Community 14 - "Draft Failure Endpoint Tests"
Cohesion: 0.43
Nodes (5): Fact, HttpClient, Task, DraftFailureEndpointTests, ErrorBody

### Community 15 - "Challenge Service Unit Tests"
Cohesion: 0.52
Nodes (3): Fact, Task, ChallengeServiceTests

### Community 16 - "Claims Principal Extension Tests"
Cohesion: 0.53
Nodes (3): ClaimsPrincipal, Fact, ClaimsPrincipalExtensionsTests

### Community 17 - "Core Domain Entities"
Cohesion: 0.40
Nodes (5): Challenge entity, ChallengeStatus enum, SolutionOption entity, User entity, UserRole enum

## Knowledge Gaps
- **46 isolated node(s):** `$schema`, `windowsAuthentication`, `anonymousAuthentication`, `applicationUrl`, `sslPort` (+41 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **1 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `TeamChallengeHub.Api.Data` connect `Project Namespace Map` to `EF Core Migrations`?**
  _High betweenness centrality (0.162) - this node is a cross-community bridge._
- **Why does `TeamChallengeHub.Api.Services` connect `Project Namespace Map` to `Claude AI Drafting Internals`, `AI Draft Service Interface`?**
  _High betweenness centrality (0.145) - this node is a cross-community bridge._
- **Why does `Program` connect `Specs & Design Rationale` to `Project Namespace Map`?**
  _High betweenness centrality (0.138) - this node is a cross-community bridge._
- **What connects `$schema`, `windowsAuthentication`, `anonymousAuthentication` to the rest of the system?**
  _46 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Project Namespace Map` be split into smaller, more focused modules?**
  _Cohesion score 0.05129561078794289 - nodes in this community are weakly interconnected._
- **Should `Users Controller Action Surface` be split into smaller, more focused modules?**
  _Cohesion score 0.11563367252543941 - nodes in this community are weakly interconnected._
- **Should `Claude AI Drafting Internals` be split into smaller, more focused modules?**
  _Cohesion score 0.1 - nodes in this community are weakly interconnected._