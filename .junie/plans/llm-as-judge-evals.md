---
sessionId: session-261125-225541-114s
---

# Requirements

### Overview & Goals
Existing `AIApp.Business.Tests` never uses Microsoft Agent Framework evaluation: they stub `IAgentRunner` via `FakeAgentRunner` and assert exact strings. Add **LLM-as-Judge** verification **inside `Tests/AIApp.Business.Tests`** (no extra eval project). Existing fake-based unit tests stay unchanged; live judge tests skip when LlamaCpp is unavailable so the suite stays green offline.

### Scope
**In scope**
- Judge agent and eval tests in `Tests/AIApp.Business.Tests` (same xUnit project as `ChatServiceTests` / `ChatOrchestratorTests`).
- Judge agent (Microsoft.Agents.AI `ChatClientAgent`) with a strict rubric that returns structured JSON (pass/fail + scores + reasons).
- Golden cases for: chat reply quality, equivalence to expected answers, and whether `ModelRouter.SelectModel` is appropriate for the prompt.
- Same chat client stack as production (`AgentFactory.CreateChatClient` / LlamaCpp OpenAI-compatible endpoint).
- Skip **only** the live judge tests when the endpoint is unreachable or config is missing.

**Out of scope**
- A new `AIApp.Business.Evals` (or any extra) test project / `AIDemo.slnx` project entry.
- Changing `FakeAgentRunner` or existing unit tests (`ChatServiceTests`, `ChatOrchestratorTests`, `ModelRouterTests`).
- Azure Foundry `FoundryEvals` / `Microsoft.Extensions.AI.Evaluation.Quality` packages (custom judge agent).
- Production UI or ChatService API changes.

### User Stories
- As a developer, I want LLM-judged checks on chat answers so quality regressions are caught without brittle string equality.
- As a developer, I want routing judged for intent-vs-model fit so keyword routing mistakes are visible.
- As CI, I want live judge tests to skip without a local LLM so fake unit tests still pass.

### Functional Requirements
- Judge scores **relevance, coherence, completeness**, and **equivalence** vs an expected answer when provided.
- Routing cases: prompt + `ModelRouter` output → judge verdict on whether `gpt-coder` / `gpt-mini` / `gpt-general` is a reasonable choice.
- Assert `passed == true` (or score above a documented threshold, e.g. 3/5 per criterion).
- Missing `LlamaCpp:Endpoint` or failed health check → `Skip` the test, do not fail the unit suite.

# Technical Design

### Current Implementation
- Production chat: `ChatService` → `IAgentRunner` (`Business/ChatService.cs`).
- Live agent: `AgentFactory.CreateChatClient` + `CreateAgent` (`Business/AI/Agents/AgentFactory.cs`) against **LlamaCpp** OpenAI-compatible endpoint (`LlamaCpp:Endpoint`, default model `gpt-general`).
- Routing: keyword `ModelRouter.SelectModel` (`Business/AI/Routing/ModelRouter.cs`) → `gpt-coder` | `gpt-mini` | `gpt-general`.
- Tests: `Tests/AIApp.Business.Tests` with fakes only; **no** eval packages.

### Key Decisions
- **Same test project** (`AIApp.Business.Tests`): new judge files alongside existing tests; no new csproj.
- **Custom judge `ChatClientAgent`**, not MEAI Quality evaluators: rubric system prompt, JSON score, xUnit asserts.
- **Same OpenAI client as app** (`AgentFactory.CreateChatClient`) so the judge hits the same llama.cpp (or compatible) host.
- **Skip without endpoint**: `IAsyncLifetime` or Fact skip when config/HTTP probe fails.

### Proposed Changes
Wire golden cases → live `ChatService`/`AgentRunner` (or `GetReplyAsync`) and `ModelRouter` → judge agent → parse JSON → assert.

```mermaid
graph LR
  Golden[Golden cases] --> Agent[Live ChatService]
  Agent --> Reply[Reply]
  Router[ModelRouter] --> Decision[Model id]
  Reply --> JudgeAgent[Judge ChatClientAgent]
  Decision --> JudgeAgent
  JudgeAgent --> Json[Score JSON]
  Json --> Assert[xUnit Assert]
```

### Data Models / Contracts
Judge JSON (parsed with `System.Text.Json`):
```json
{
  "passed": true,
  "relevance": 5,
  "coherence": 5,
  "completeness": 4,
  "equivalence": 4,
  "routingAppropriate": true,
  "reason": "..."
}
```
Scores 1–5; `passed` requires all present scores ≥ 3 and routing flag true when the case is a routing case.

Golden case record in evals:
`record EvalCase(string Name, string Prompt, string? ExpectedAnswer, string? ExpectedModel);`

### File Structure
- **Add** `Tests/AIApp.Business.Tests/Judge/JudgeAgentFactory.cs` — `ChatClientAgent` with rubric instructions (JSON-only output).
- **Add** `Tests/AIApp.Business.Tests/Judge/EvalSkip.cs` — skip helper if endpoint missing.
- **Add** `Tests/AIApp.Business.Tests/ChatReplyJudgeTests.cs` — quality + equivalence on live replies.
- **Add** `Tests/AIApp.Business.Tests/ModelRoutingJudgeTests.cs` — judge `SelectModel` vs prompt intent.
- **Add** `Tests/AIApp.Business.Tests/Cases/chat-cases.json` and `routing-cases.json` (copied to output).
- **Add** `Tests/AIApp.Business.Tests/appsettings.Evals.json` (optional endpoint override).
- **Unchanged** `AIDemo.slnx`, `FakeAgentRunner.cs`, and existing unit tests.

### Risks
- Local llama.cpp may be weak as a judge; keep rubrics binary-ish and thresholds modest.
- JSON parse failures: retry once, then fail the eval test (not skip) if the endpoint was up.
- Live calls are slow/flaky: small case set (≤5 chat, ≤5 routing).

# Delivery Steps

### ✓ Step 1: Add judge agent and skip helper in AIApp.Business.Tests
The existing test project can build a rubric ChatClientAgent and skip live evals when LlamaCpp is down.

- Do **not** add a new project or change `AIDemo.slnx`.
- Implement `Judge/JudgeAgentFactory.cs` using `AgentFactory.CreateChatClient` and a `ChatClientAgent` whose instructions require JSON scores only.
- Implement `Judge/EvalSkip.cs` / collection fixture that probes `LlamaCpp:Endpoint` and skips **judge tests only** when unset or unreachable.
- Add `appsettings.Evals.json` (optional endpoint override) without committing secrets.

### ✓ Step 2: Chat reply quality and equivalence judge tests
Live ChatService replies are scored by the judge for relevance, coherence, completeness, and equivalence.

- Add `Tests/AIApp.Business.Tests/Cases/chat-cases.json` with a small golden set (`Prompt`, `ExpectedAnswer`).
- Add `ChatReplyJudgeTests` in the same project: run `ChatService.GetReplyAsync` through a real `AgentRunner` (same factory as production).
- Send `{prompt, actual, expected}` to the judge; deserialize JSON; assert `passed` and scores ≥ 3.
- Cover at least one coding-style and one general prompt so replies are non-trivial.

### ✓ Step 3: Model routing LLM-as-judge tests
ModelRouter selections are judged for intent fit, not only keyword equality.

- Add `Tests/AIApp.Business.Tests/Cases/routing-cases.json` (`Prompt`, optional `ExpectedModel`).
- Add `ModelRoutingJudgeTests` in the same project: call `ModelRouter.SelectModel`, then ask the judge whether the model id is appropriate and (when expected is set) equivalent.
- Assert `routingAppropriate` and optional model match; keep cases aligned with existing keywords (`c#` → gpt-coder, `classify` → gpt-mini, other → gpt-general) plus one ambiguous prompt the judge can still score.