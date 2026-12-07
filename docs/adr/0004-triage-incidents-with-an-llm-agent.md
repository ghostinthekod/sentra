# 0004. Triage incidents with an LLM agent on Microsoft Agent Framework

- **Status**: Accepted
- **Date**: 2026-12-04
- **Related**: [whiteboard](https://claude.ai/artifact/6ZJUQRbryvk2ymuEBpgU2u)

## Context

Triage turns an incident into a verdict: benign, suspicious or malicious, with confidence, reasons and recommended response actions. A good verdict often depends on context outside the alerts themselves, such as the user's recent sign-ins or earlier incidents on the same device. Alert content is partly attacker-controlled (email subjects, file names). Response actions change a tenant's environment and are governed by guardrail policies. The project is meant to exercise the .NET ecosystem.

## Decision

We will implement triage as an LLM agent built on Microsoft Agent Framework, behind the `ITriageEngine` port, with two read-only tools (`GetRecentSignIns`, `GetPastIncidents`) and a typed `Verdict` as output. A deterministic rule engine implements the same port as fallback and test double.

## Alternatives

### Single LLM call with structured output

- **For**: simpler, cheaper, faster; needs only `Microsoft.Extensions.AI`.
- **Against**: cannot investigate; it judges only what is in the alerts.

### Rule engine only

- **For**: deterministic, free, trivially testable.
- **Against**: no reasoning over context; does not exercise the agent pattern the project sets out to learn.

## Consequences

- **Easier**: verdicts that use context, with reasons a human can read; the model provider is swappable behind `IChatClient`.
- **Harder**: cost and latency per incident; non-deterministic output; a Kafka consumer that waits seconds per message.
- **Follow-up**:
  - The agent's tools are read-only. It recommends response actions; only the guardrail stage approves and executes them.
  - The tenant is fixed by our code when tools are created, never supplied by the model.
  - Alert content is treated as untrusted input to the prompt.
  - Tool calls per incident are capped; hitting the cap or low confidence escalates to an analyst.
  - Each verdict is stored with its reasons, tool-call trail, model and prompt version.
  - An evaluation set of scenarios with expected verdicts guards prompt and model changes.

## Assumptions to verify

- Sign-in history comes from simulated data in PostgreSQL behind `ISignInHistory`. Real sign-in logs through Microsoft Graph may need a paid Entra licence; check before promising that integration.
- Which model provider production uses is still open. See "Model provider for now".

## Model provider for now

Decided 2026-12-04, twice on the same day:

1. First the model ran on Ollama on the developer's machine (`gpt-oss`), through OllamaSharp's `IChatClient`. No cost per call, no key, nothing leaves the machine. One verdict took 20 to 60 seconds.
2. Then Claude through the `Anthropic` package was added, with the smallest model (`claude-haiku-5-5`), and made the provider the worker's settings name. One verdict takes 7 to 10 seconds. The package's `AsIChatClient` gives the same `IChatClient`, so the agent did not change.

The setting `Incidents:Triage:Model:Provider` chooses `Ollama` or `Claude`. Both stay.

- **The key** for Claude is `Incidents:Triage:Claude:ApiKey`. It comes from .NET user secrets in development and from the environment elsewhere. It is in no file of the repository; `key.*.txt` is ignored by git. The worker refuses to start with the provider set to Claude and no key.
- **With Claude the incident leaves the machine.** Acceptable while every alert is simulated. Before real tenant data, this needs a decision on data residency and retention.
- Azure OpenAI through Microsoft Foundry is still not tried.

## Verified

- `ChatClientAgent.RunAsync<T>` sends the JSON schema of the answer type with the request and returns the typed value; an answer that does not fit throws, which the fallback turns into a verdict by the rules.
- Through the Pipeline Worker with the real model, one run each: phishing scenario malicious (0.95) in 56 s, false-positive scenario benign (0.8) in 21 s. A triage therefore outlasts Wolverine's default handler timeout of one minute; the worker allows five.
- Through the Pipeline Worker with Claude Haiku 5.5, one run each: phishing malicious (0.93), impossible travel suspicious (0.70), false positive suspicious (0.55, so below the threshold in any case), each in 7 to 10 s. The local model had called the false positive benign: the two models disagree on it, which is what the evaluation set is for.
- The sign-in tool: the tenant is inside the tool our code makes per incident, and the tool's schema has one parameter, the user. The cap is ours (`MaxToolCalls`), enforced in the tool and by the tool loop's iteration limit. An agent that asked for more than the cap has its answer set aside: the verdict is suspicious with confidence 0, so the incident stays open for an analyst and is never resolved by the rules, also when the agent runs out of its time after the refusal. A lookup that throws fails the triage, and the rules decide. With Claude Haiku 5.5 the same impossible-travel alerts ended suspicious without a matching history and benign with one that shows the same two places minutes apart on earlier days.
- The past-incidents tool: it has no parameters; tenant and entity are those of the incident being judged, fixed by our code. Both tools draw on one cap per incident. Checked with a scripted model only: a low alert ends malicious when the entity had a malicious incident before, and benign when only another tenant's entity of that name had one.
- The evaluation set: ten labelled incidents and one command (`dotnet run --project src/Incidents/Sentra.Incidents.Evaluation`). The rules score 8 of 10 on it. Scoring the agent needs `--agent` and the developer's yes after the cost estimate is shown; that run has not been made yet.
- A malformed answer and low confidence do not escalate by a separate path: the first falls back to the rules, the second becomes a suspicious verdict.
