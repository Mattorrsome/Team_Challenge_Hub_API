# Graph Report - C:\Projects\Team_Challenge_Hub_Planning\Team_Challenge_Hub_API  (2026-08-13)

## Corpus Check
- 15 files · ~36,813 words
- Verdict: corpus is large enough that graph structure adds value.

## Summary
- 516 nodes · 936 edges · 30 communities (17 shown, 13 thin omitted)
- Extraction: 99% EXTRACTED · 1% INFERRED · 0% AMBIGUOUS · INFERRED: 11 edges (avg confidence: 0.81)
- Token cost: 24,800 input · 9,200 output

## Community Hubs (Navigation)
- Data Layer and Seeding
- Challenge Endpoint Tests
- Drafting Services and Exceptions
- Claude Draft Service Internals
- Author Attribution Specs
- Challenge API Contracts
- Test Host and Input Cap Tests
- Controllers and DTO Namespaces
- Design Spec Corpus
- Design Rationale and Review Findings
- Launch Profile Configuration
- EF Core Migrations
- Draft Service Interface and Test Doubles
- Project Packages and Targets
- Auth Endpoint Tests
- Claims Principal Extensions
- Domain Entities
- Compress Spec Skill
- Deferred CancellationToken Gap
- Exception Logging Key Exposure
- Manual Transport Verification
- Unused Fallbacks Parameter
- Surrogate Pair Truncation Gap
- Password Hasher Orphan
- HttpDelete Attribute Orphan
- HttpPut Attribute Orphan
- Error Symbol Orphan
- Option Symbol Orphan
- Success Symbol Orphan
- HttpClient Orphan

## God Nodes (most connected - your core abstractions)
1. `ChallengesEndpointTests` - 43 edges
2. `ChallengesController` - 17 edges
3. `ClaudeAiDraftService` - 16 edges
4. `ClaudeAiDraftServiceTests` - 16 edges
5. `AuthEndpointTests` - 16 edges
6. `ChallengeService` - 15 edges
7. `TeamChallengeHub.Api.Services` - 14 edges
8. `UsersEndpointTests` - 14 edges
9. `TeamChallengeHub.Api.Data.Entities` - 13 edges
10. `TeamChallengeHub.Api.DTOs` - 13 edges

## Surprising Connections (you probably didn't know these)
- `Append-only decision log` --semantically_similar_to--> `Team Challenge Hub — Challenge Ownership (Backend) Spec`  [INFERRED] [semantically similar]
  .claude/compress-spec-plan/SKILL.md → docs/specs/2026-08-05-challenge-ownership-backend.md
- `Compress spec/plan compaction process` --semantically_similar_to--> `Team Challenge Hub API Implementation Plan`  [INFERRED] [semantically similar]
  .claude/compress-spec-plan/SKILL.md → docs/superpowers/plans/2026-07-29-backend-api.md
- `SubmittedByName Field` --rationale_for--> `ChallengeDto`  [EXTRACTED]
  docs/specs/2026-08-11-challenge-author-attribution-backend.md → src/TeamChallengeHub.Api/DTOs/ChallengeDtos.cs
- `Program` --references--> `ChallengeService`  [EXTRACTED]
  src/TeamChallengeHub.Api/Program.cs → docs/superpowers/plans/2026-07-29-backend-api.md
- `Program` --references--> `MockAiDraftService`  [EXTRACTED]
  src/TeamChallengeHub.Api/Program.cs → docs/specs/2026-07-27-backend-design.md

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **Author Name Population Flow** — docs_specs_2026_08_11_challenge_author_attribution_backend_include_navigation, src_teamchallengehub_api_services_challengeservice_teamchallengehub_api_services_challengeservice_getbyidasync, src_teamchallengehub_api_services_challengeservice_teamchallengehub_api_services_challengeservice_getallasync, src_teamchallengehub_api_services_challengeservice_teamchallengehub_api_services_challengeservice_updateasync, src_teamchallengehub_api_services_challengeservice_teamchallengehub_api_services_challengeservice_createasync, src_teamchallengehub_api_controllers_challengescontroller_teamchallengehub_api_controllers_challengescontroller_todto, src_teamchallengehub_api_dtos_challengedtos_teamchallengehub_api_dtos_challengedto [EXTRACTED 1.00]
- **Accepted Debt from Author Attribution** — docs_specs_2026_08_11_deferred_review_findings_ownership_check_materializes_user, docs_specs_2026_08_11_deferred_review_findings_row_multiplication, docs_specs_2026_08_11_deferred_review_findings_derived_name_residual [EXTRACTED 1.00]
- **Claude Drafting Failure and Cost Safety Net** — docs_specs_2026_08_06_claude_ai_drafting_design_503_failure_contract, docs_specs_2026_08_06_claude_ai_drafting_design_maxtokens_headroom, docs_specs_2026_08_06_claude_ai_drafting_design_input_caps, docs_specs_2026_08_06_claude_ai_drafting_design_key_handling [INFERRED 0.85]
- **Auth & Session Flow (signup/signin/session/role)** — src_teamchallengehub_api_controllers_authcontroller_authcontroller, src_teamchallengehub_api_extensions_claimsprincipalextensions_claimsprincipalextensions, src_teamchallengehub_api_data_entities_user_user, src_teamchallengehub_api_data_entities_userrole_userrole, src_teamchallengehub_api_data_dbseeder_dbseeder [EXTRACTED 1.00]
- **Challenge Status Transition & Ownership Enforcement** — src_teamchallengehub_api_services_challengeservice_challengeservice, src_teamchallengehub_api_data_entities_challengestatus_challengestatus, src_teamchallengehub_api_controllers_challengescontroller_challengescontroller, docs_specs_2026_07_27_backend_design_status_transition_rules, docs_specs_2026_08_05_challenge_ownership_backend_owner_or_admin_rule [INFERRED 0.85]

## Communities (30 total, 13 thin omitted)

### Community 0 - "Data Layer and Seeding"
Cohesion: 0.07
Nodes (28): TeamChallengeHub.Api.Data, TeamChallengeHub.Api.Data.Entities, DbContext, DbSet, IDisposable, SqliteConnection, ModelBuilder, AppDbContext (+20 more)

### Community 1 - "Challenge Endpoint Tests"
Cohesion: 0.14
Nodes (5): HttpClient, CustomWebApplicationFactory, Fact, Task, ChallengesEndpointTests

### Community 2 - "Drafting Services and Exceptions"
Cohesion: 0.06
Nodes (20): TeamChallengeHub.Api.Tests.Unit, TeamChallengeHub.Api.Services, Exception, AiDraftUnavailableException, IReadOnlyList, Task, MockAiDraftService, Fact (+12 more)

### Community 3 - "Claude Draft Service Internals"
Cohesion: 0.12
Nodes (14): AnthropicClient, Func, ILogger, int, JsonOutputFormat, Message, IReadOnlyList, string (+6 more)

### Community 4 - "Author Attribution Specs"
Cohesion: 0.10
Nodes (27): Authorize, API Key via .NET Configuration Only, Provider Selection via AiDrafting:Provider, Real AI Drafting via the Claude API (Design), Challenge Author Attribution (Backend Spec), Display Name, Never Login Handle, SubmittedByName Field, Deferred Review Findings — Author Attribution (+19 more)

### Community 5 - "Challenge API Contracts"
Cohesion: 0.13
Nodes (22): CreateSolutionOptionRequest, Prompt Input Length Caps, HttpDelete, HttpPut, IAiDraftService, SolutionOptionDto, ActionResult, Challenge (+14 more)

### Community 6 - "Test Host and Input Cap Tests"
Cohesion: 0.14
Nodes (15): IClassFixture, HttpClient, Task, Fact, Task, ChallengeInputCapTests, CustomWebApplicationFactory, Fact (+7 more)

### Community 7 - "Controllers and DTO Namespaces"
Cohesion: 0.09
Nodes (18): ControllerBase, TeamChallengeHub.Api.DTOs, TeamChallengeHub.Api.Tests.Integration, TeamChallengeHub.Api.Controllers, ActionResult, HttpDelete, HttpGet, HttpPut (+10 more)

### Community 8 - "Design Spec Corpus"
Cohesion: 0.08
Nodes (30): Append-only decision log, Compress spec/plan compaction process, Gap Analysis — Team Challenge Hub API (2026-07-31), Team Challenge Hub — ASP.NET Core API Design Spec, Deletion Rules — selected option cannot be deleted, Human Review Gate, Status Transition Rules (AllowedTransitions), Team Challenge Hub — Auth & Roles (Backend) Spec (+22 more)

### Community 9 - "Design Rationale and Review Findings"
Cohesion: 0.13
Nodes (21): Dictionary, 503 AI Draft Failure Contract, MaxTokens Headroom for Adaptive Thinking, No Transport Test Seam Decision, ParseOptions Structured Output Parser, Include SubmittedByUser on Every DTO Query, Missing Include Fails Silently as an Empty String, Trailing AsQueryable() Is Load-Bearing (+13 more)

### Community 10 - "Launch Profile Configuration"
Cohesion: 0.07
Nodes (28): ASPNETCORE_ENVIRONMENT, applicationUrl, commandName, dotnetRunMessages, environmentVariables, launchBrowser, launchUrl, applicationUrl (+20 more)

### Community 11 - "EF Core Migrations"
Cohesion: 0.11
Nodes (11): TeamChallengeHub.Api.Migrations, Migration, ModelSnapshot, MigrationBuilder, ModelBuilder, InitialCreate, MigrationBuilder, ModelBuilder (+3 more)

### Community 12 - "Draft Service Interface and Test Doubles"
Cohesion: 0.10
Nodes (13): IReadOnlyList, Task, IAiDraftService, IWebHostBuilder, string, SqliteWebApplicationFactory, IReadOnlyList, IWebHostBuilder (+5 more)

### Community 13 - "Project Packages and Targets"
Cohesion: 0.13
Nodes (12): Anthropic (12.39.0), coverlet.collector (6.0.0), Microsoft.AspNetCore.Mvc.Testing (8.0.11), Microsoft.EntityFrameworkCore.Design (8.0.11), Microsoft.EntityFrameworkCore.Sqlite (8.0.11), Microsoft.Extensions.Identity.Core (8.0.11), Microsoft.NET.Test.Sdk (17.8.0), xunit (2.5.3) (+4 more)

### Community 14 - "Auth Endpoint Tests"
Cohesion: 0.29
Nodes (4): CustomWebApplicationFactory, Fact, Task, AuthEndpointTests

### Community 15 - "Claims Principal Extensions"
Cohesion: 0.21
Nodes (6): TeamChallengeHub.Api.Extensions, ClaimsPrincipal, ClaimsPrincipalExtensions, ClaimsPrincipal, Fact, ClaimsPrincipalExtensionsTests

### Community 16 - "Domain Entities"
Cohesion: 0.40
Nodes (5): Challenge entity, ChallengeStatus enum, SolutionOption entity, User entity, UserRole enum

## Knowledge Gaps
- **45 isolated node(s):** `SolutionOptionDto`, `CreateSolutionOptionRequest`, `$schema`, `windowsAuthentication`, `anonymousAuthentication` (+40 more)
  These have ≤1 connection - possible missing edges or undocumented components.
- **13 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `TeamChallengeHub.Api.Services` connect `Drafting Services and Exceptions` to `Data Layer and Seeding`, `Author Attribution Specs`, `Controllers and DTO Namespaces`, `Design Spec Corpus`, `Draft Service Interface and Test Doubles`?**
  _High betweenness centrality (0.257) - this node is a cross-community bridge._
- **Why does `TeamChallengeHub.Api.DTOs` connect `Controllers and DTO Namespaces` to `Author Attribution Specs`, `Challenge API Contracts`?**
  _High betweenness centrality (0.184) - this node is a cross-community bridge._
- **Why does `TeamChallengeHub.Api.Data` connect `Data Layer and Seeding` to `Drafting Services and Exceptions`, `Controllers and DTO Namespaces`, `Design Spec Corpus`, `EF Core Migrations`, `Draft Service Interface and Test Doubles`?**
  _High betweenness centrality (0.136) - this node is a cross-community bridge._
- **What connects `SolutionOptionDto`, `CreateSolutionOptionRequest`, `$schema` to the rest of the system?**
  _45 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Data Layer and Seeding` be split into smaller, more focused modules?**
  _Cohesion score 0.06676342525399129 - nodes in this community are weakly interconnected._
- **Should `Challenge Endpoint Tests` be split into smaller, more focused modules?**
  _Cohesion score 0.13742071881606766 - nodes in this community are weakly interconnected._
- **Should `Drafting Services and Exceptions` be split into smaller, more focused modules?**
  _Cohesion score 0.06423034330011074 - nodes in this community are weakly interconnected._