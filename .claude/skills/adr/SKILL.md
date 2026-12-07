---
name: adr
description: Record an architecture decision as an ADR in docs/adr/. Use when choosing between technologies, libraries or patterns, when changing a module boundary or data model, when reversing an earlier decision, or when the user asks for an ADR.
---

# Writing an ADR

An ADR captures one decision: the forces behind it, what was chosen, and what was given up. It is written for a reader a year from now who asks "why is it like this?".

## Steps

1. Read the titles and statuses of every file in `docs/adr/`. Done when you know whether this decision is new, or supersedes or amends an existing ADR.
2. Take the next free four-digit number. Name the file `docs/adr/NNNN-<decision-in-kebab-case>.md`, where the slug states the decision ("use-kafka-for-module-events"), so the directory listing reads as a decision log.
3. Copy [`template.md`](template.md) and fill in every section. Done when:
   - **Context** states the forces and constraints as facts, with the decision absent from it.
   - **Decision** is one or two sentences in the active voice: "We will ...".
   - **Alternatives** lists every option seriously considered, each with what speaks for it and why it lost.
   - **Consequences** names what becomes easier, what becomes harder, and what must now be true elsewhere in the code.
4. If this ADR supersedes another, set the old one's status to `Superseded by NNNN` and link both ways. The old ADR's body stays as written: it is history.
5. If the decision changes a standing rule, update `CLAUDE.md` in the same change so the rule and its reason agree.

## Rules

- One decision per ADR. Two decisions that could be reversed independently are two ADRs.
- An accepted ADR is immutable apart from its status line. A changed mind is a new ADR.
- Status is one of `Proposed`, `Accepted`, `Superseded by NNNN`. Use `Proposed` until the user has agreed to the decision.
- State what was verified and what is assumed. An unverified claim about a library or service is marked as an assumption, with how to check it.
- Keep it to one page. Detail that needs diagrams belongs in a design document, linked from the ADR.
