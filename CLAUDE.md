# Sentra

A multi-tenant security alert pipeline: alerts are grouped into incidents, triaged by an LLM agent, then auto-resolved, escalated to an analyst, or answered with a response action that tenant guardrails approve, block or hold for a human. A learning project for idiomatic .NET and Azure.

Decisions and their reasons live in `docs/adr/`. Designs live in `docs/design/`. Read the relevant ones before changing a module.

## Ubiquitous language

Use these words, with these meanings, in code, tests, messages and docs.

- **Tenant**: one customer organisation. Every piece of data and every message belongs to exactly one.
- **Alert**: a single security signal received from a tenant.
- **Entity**: the user or device an alert is about.
- **Incident**: alerts about the same entity (user or device) in one tenant, grouped in a time window.
- **Incident list**: a tenant's incidents as an analyst sees them, kept current while it is open. An incident in it is open, auto-resolved, escalated or closed.
- **Verdict**: the outcome of triage: benign, suspicious or malicious, with confidence and reasons.
- **Lookup**: one question the triage agent asks about an incident while triaging it (such as the entity's recent sign-ins), with the answer that came back.
- **Trail**: the lookups behind a verdict, in the order the triage agent made them.
- **Decided by**: who reached a verdict: the agent, or the rules, which decide in its place when the agent cannot.
- **Escalation**: an incident handed to a human analyst.
- **Analyst**: a person who works on escalations and decides on response actions held for approval.
- **Outcome**: what an analyst concludes when closing an escalation: true positive (a real threat) or false positive (harmless).
- **Response action**: a change to the tenant's environment (isolate device, disable user).
- **Guardrail policy**: the tenant's rules deciding whether a response action is approved, blocked or held for approval.
- **Approval decision**: what an analyst decides on a response action held for approval: approved (it may run) or rejected (it is blocked).
- **Approval time limit**: how long the guardrail policy lets a held response action wait for an approval decision.
- **Approval deadline**: the moment a held response action's approval time limit runs out.
- **Held action**: short for a response action held for approval. Its status is awaiting approval, approved, rejected or expired.
- **Expired**: a held response action whose approval time limit passed with no approval decision; it will not run.
- **Executor**: what carries out an approved response action in the tenant's environment.
- **Executed**: an approved response action the executor carried out.
- **Failed**: an approved response action the executor could not carry out in the attempts allowed.
- **Audit log**: the record, per tenant, of every step in a response action's life: what happened, who or what did it, and when. Entries are only added.
- **Protected entity**: a user or device the tenant's guardrail policy lets no response action target.
- **Dead letter**: a message set aside after it kept failing, so that it does not block the messages behind it. An operator can replay it.

A new domain concept gets a name here before it gets a class.

### Naming events

Name a domain event or a message, between modules or within one, the way it would go on a sticky note in an event storming session. First decide which of the two it is.

A fact, something a domain expert would say happened:

- Past tense, with the thing it happened to as the subject: `IncidentEscalated`.
- Built from glossary words.
- A verb for what happened in the business, more telling than updated, changed, processed or recorded.

A command, a message that asks for something:

- Imperative, with the thing to act on as the object: `RequestResponseAction`, `TriageIncident`.
- Built from glossary words, with a business verb.

## Idiomatic .NET

Write C# the way the .NET team's own guidelines and current templates do. Where a habit from another language and a .NET idiom differ, the .NET idiom wins: properties, records, LINQ, pattern matching, `I`-prefixed interfaces, PascalCase members, extension methods.

- **Project settings**: nullable reference types enabled, warnings as errors, file-scoped namespaces, central package management in `Directory.Packages.props`, shared settings in `Directory.Build.props`.
- **Types**: `sealed` unless designed for inheritance; `record` for messages, value objects and DTOs; primary constructors for dependency injection; `required` and `init` for immutable construction.
- **Async**: async all the way down, with a `CancellationToken` as the last parameter of every async method and passed to every call that accepts one.
- **Time**: inject `TimeProvider`; tests control the clock.
- **Configuration**: bind to options classes with `IOptions<T>`, validated at startup.
- **Logging**: `ILogger<T>` with message templates and named placeholders, so values stay structured.
- **Errors**: throw for broken invariants and programming errors. Expected outcomes (duplicate alert, action blocked, approval expired) are return values or events.
- **HTTP**: minimal APIs returning `TypedResults`, grouped per feature.
- **EF Core**: explicit loading, `AsNoTracking` for reads, one migration per schema change.

## Clean code

- Names come from the ubiquitous language and say what the thing is for.
- **Single responsibility**: a class, method, module or project has one responsibility and so one reason to change. If describing it needs "and", split it. A handler orchestrates, an aggregate decides, a repository persists, an endpoint translates HTTP: each keeps to its own job.
- A method works at one level of abstraction.
- A method has a cyclomatic complexity of 6 at most; aim for 5. The build enforces the limit (CA1502, `CodeMetricsConfig.txt`). Split a method that needs more.
- An abstraction is introduced by its second use or by a layer boundary.
- A comment explains why. Code and names explain what.
- Every change leaves the build free of warnings and the tests green.

## Architecture

A modular monolith: one solution, one database with a schema per module, several deployable hosts. Modules talk to each other only through messages defined in `Sentra.Contracts`.

Modules with domain logic (Incidents, Analyst, Response) follow clean architecture with DDD tactical patterns:

- **Domain**: aggregates, entities, value objects, domain events, domain services. References nothing outside the base class library.
- **Application**: use cases as message handlers or as classes an endpoint calls, and the ports (interfaces) they need.
- **Infrastructure**: EF Core, Kafka, HTTP clients, the LLM. Implements the ports.
- **Host**: composition root, endpoints, configuration.

Dependencies point inward: Host → Infrastructure → Application → Domain.

- An aggregate guards its own invariants: state changes go through its methods, and setters are private.
- Identifiers are strongly typed (`IncidentId`, `TenantId`).
- A transaction changes one aggregate; other aggregates react to its domain events.
- A repository exists per aggregate root, declared as a port, implemented in Infrastructure.
- Every aggregate, message and query carries a `TenantId`.
- A message in `Sentra.Contracts` is a sealed record with a `MessageIdentity` of its own that starts with `sentra.`, so renaming the class does not change what travels.

Thin modules without domain logic (Ingestion, Projections) keep a single project. Add layers when logic arrives.

Architecture tests in `Sentra.Tests.Architecture` enforce the dependency rules and the shape of contract messages. A new rule here gets a test there.

## Tests

- **Domain**: plain xUnit tests on aggregates, with real objects.
- **Application and infrastructure**: integration tests against real Postgres and Kafka through Testcontainers.
- **Architecture**: dependency rules and the shape of contract messages, as above.

Work test-first, in red-green-refactor cycles:

1. **Red**: write one test for the next piece of behaviour. Run it and see it fail for the expected reason: an assertion, or a compile error for a member that does not exist yet.
2. **Green**: write the least production code that makes it pass. Run the whole test suite.
3. **Refactor**: clean up code and tests with the suite green.

Production code is written only in answer to a failing test. When reporting work, show the red run before the green one.

## Working agreements

- **Review**: before reporting a code change as done, run the `reviewer` agent on it and resolve what it finds.
- **Decisions**: a choice that is costly to reverse, or that a future reader would question, gets an ADR. Use the `adr` skill.
- **Designs**: a new module, or a flow crossing modules, gets a design document before code. Use the `design-doc` skill.
