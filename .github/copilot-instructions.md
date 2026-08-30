This is Restaurant.Web: a multi-tenant, multi-branch restaurant platform on ABP
Framework (.NET 10, single-layer startup template). Full architecture is in
[ADR.md](../ADR.md), run/build/deploy steps are in [README.md](../README.md).
This file only covers rules that should shape generated code and commit messages.

## Commit messages

•	Use Conventional Commits: type(scope): short summary
•	Types: feat, fix, docs, chore, refactor, test
•	Put module scope in parentheses after type, e.g., feat(domain): add ability to parse arrays
•	The topic should be explained in no more than two sentences. There should be no description section.

## Code generation rules

- **Business logic goes in `*Manager` domain services** (`OrderManager`,
  `TenantProfileManager`, …); AppServices stay thin — call the manager, map, return.
- **Do not assume writing an AppService creates an endpoint.** ABP's conventional
  auto-routing is disabled here. HTTP controllers under `*.HttpApi/Controllers` are
  hand-written; adding an AppService method requires a matching hand-written
  controller action.
- **Mapping: no boilerplate.** For one-to-one fields, don't write a mapping
  definition — rely on Mapster convention. Only define computed, renamed, or
  flattened fields, in a single `IRegister` class. Never write an `Ignore()` for a
  field that has no source. Always call `ObjectMapper.Map<TSource, TDestination>(...)`
  at call sites — never `.Adapt<>()` directly (it uses a different
  `TypeAdapterConfig` and silently drops computed fields).
- **Setting vs. entity:** something that changes behavior and can be toggled per
  tenant is an ABP **Setting** (`*SettingDefinitionProvider`); factual data that
  belongs to a tenant is an **entity**. Reference example: onboarding (REST-266).
- **New behavior-changing features default OFF**, gated by a flag; backfill runs
  before the flag is ever enabled.
- **Localization:** every user-facing string is added to `tr`/`en`/`ru`
  simultaneously; error codes come from `*ErrorCodes` constants, not raw strings.
- **Don't reimplement what ABP already provides** (unknown-host 404, host-only
  permission gate, antiforgery). Check ABP first.

## Pitfalls to avoid when generating code here

- ABP deletes a setting row when the value written equals the default — if
  "was this explicitly set" matters, use `forceToSet`.
- `ICurrentOrganizationUnit` must stay **Singleton + AsyncLocal**. Making it Scoped
  locks the EF query filter closure to the first request's branch — every
  subsequent user would see that branch's data.
- Tenant resolvers run **before** `UseUnitOfWork` — don't touch a repository from
  inside a resolver, it has no active unit of work.
- In raw SQL, Turkish collation makes `UPPER('i')` produce `İ`, which does not
  match .NET's `ToUpperInvariant()`. Use literals in raw SQL instead.
- `MapStaticAssets`/`MapAbpStaticAssets` resolve files from a manifest generated at
  **build time**. Files copied into `wwwroot` after the last build/publish are
  invisible to it and silently return `200 text/html` (the SPA fallback), not a 404.
  Always copy static assets before building/publishing.
- Antiforgery: the header is `RequestVerificationToken`; the `XSRF-TOKEN` cookie is
  only set after calling `/api/abp/application-configuration`; a bearer token
  bypasses the antiforgery filter entirely.
- Don't leave `ForwardedHeaders` `KnownProxies`/`KnownIPNetworks` cleared and empty
  — that trusts every forwarded header unconditionally (host spoofing).
- Password reset is not atomic: a `RemovePassword` + `AddPassword` pair can leave a
  user with no password if the new one fails validation in between.
- A tenant/branch isolation leak is a P0 — treat it ahead of feature work.