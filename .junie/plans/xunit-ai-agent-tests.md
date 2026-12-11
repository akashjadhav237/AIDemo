---
sessionId: session-261125-223620-170a
---

# Requirements

### Overview & Goals
Add an xUnit test project that unit-tests the Business-layer AI used by chat streaming, without calling llama.cpp or hitting HTTP.

Cover:
- V2: `ChatOrchestrator` / `ModelRouter` (backs `POST /api/v2/chat/stream`).
- V1: `ChatService.GetReplyStreamAsync` / `GetReplyAsync` (backs `POST /api/v1/chat/stream`).

### Scope
**In scope**
- New `AIApp.Business.Tests` xUnit project (`net10.0`), referenced from `AIDemo.slnx`.
- Mocked unit tests (NSubstitute + fakes).
- Small production seams so `AIAgent` / OpenAI clients are not constructed inside the SUT.

**Out of scope**
- `WebApplicationFactory` / HTTP SSE-NDJSON tests.
- Live llama.cpp or skill-file integration.
- Changing endpoint URLs or client WASM code.

### User Stories
- As a developer, I want `dotnet test` to validate model routing, request validation, and stream event sequence so regressions in the V2 agent are caught locally.
- As a developer, I want V1 `ChatService` stream/non-stream replies tested with a fake agent so I do not need a running model server.

### Functional Requirements
- `ModelRouter.SelectModel` maps coding / extraction / default prompts to `gpt-coder`, `gpt-mini`, `gpt-general`.
- `ChatOrchestrator.StreamAsync` yields `metadata` (selected model), `delta` chunks, then `done`; skips empty agent text.
- Invalid V2 `ChatRequest` (missing conversation id, no messages, too many messages, bad role, no user message) throws `ArgumentException`.
- V1 `ChatService` yields non-empty stream chunks and a non-stream reply from the injected agent, and honors cancellation.

# Technical Design

### Current Implementation
- No test projects exist. Solution: `AIDemo.slnx`. Business TFM: `net10.0` (`Business/AIApp.Business.csproj`).
- V1: `UI/Server/EndpointExtensions.cs` `POST /api/v1/chat/stream` → `IChatService.GetReplyStreamAsync`. `Business/ChatService.cs` **creates** `ChatClientAgent` inside `CreateCoderAgent()` (hardcoded `http://localhost:8080/v1`) — not unit-testable as-is.
- V2: `POST /api/v2/chat/stream` → `IChatOrchestrator.StreamAsync`. `Business/AI/Orchestration/ChatOrchestrator.cs` takes concrete `Microsoft.Agents.AI.AIAgent`, `ModelRouter`, `ILogger<ChatOrchestrator>`.
- Contracts: `AIApp.Shared.Contracts.ChatRequest`, `ChatMessageDto`, `ChatStreamEvent` (`Type` / `Content` / `Model`).

### Key Decisions
1. **Test project only on Business** — assert orchestrator/service contracts, not HTTP framing (you chose mocked unit tests).
2. **Introduce `IAgentRunner`** wrapping `AIAgent.RunStreamingAsync` / `RunAsync` so tests do not mock the sealed-ish agent SDK type.
3. **NSubstitute** for logger and runner; **NullLogger** where sufficient.
4. **Keep `ModelRouter` as a real object** in orchestrator tests (pure, no I/O).

### Proposed Changes
Add `IAgentRunner` in Business (e.g. `Business/AI/Agents/IAgentRunner.cs`) and `AgentRunner` that forwards to `AIAgent`.

`ChatOrchestrator` constructor becomes `(IAgentRunner agent, ModelRouter modelRouter, ILogger<ChatOrchestrator> logger)` and calls `agent.RunStreamingAsync(...)` instead of `AIAgent`.

`ChatService` constructor-injects `IAgentRunner` (coder agent) instead of `CreateCoderAgent()`. `Program.cs` registers `IAgentRunner` from existing `AIAgent` singleton (V2) **and** a V1 coder runner **or** a single runner if V1 is wired to the same agent — **recommended:** one `IAgentRunner` for V2 orchestrator; `ChatService` gets the same interface with a factory `IAgentRunner` named/keyed **or** a dedicated `ICoderAgentRunner` type alias. Simplest: `ChatService(IAgentRunner runner)` and register the existing factory-built `AIAgent` wrapped once; V1 and V2 then share the wrapper (behavior change: V1 no longer always uses `gpt-coder` + CSharpCoder instructions). **To preserve V1 behavior**, keep a second registration: `ChatService` uses a `CoderAgentRunner` built like today’s `CreateCoderAgent()`, still injectable.

`UI/Server/Program.cs`: `AddSingleton<IAgentRunner, AgentRunner>()` wrapping the `AIAgent` singleton for V2; `AddScoped<IChatService, ChatService>()` with a `CoderAgentRunner` (or factory method moved from `ChatService`).

### Data Models / Contracts
```csharp
public interface IAgentRunner
{
    IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(
        IReadOnlyList<ChatMessage> messages,
        ChatClientAgentRunOptions? options,
        CancellationToken cancellationToken);

    Task<string> RunAsync(string message, CancellationToken cancellationToken);
}
```
Tests collect `List<ChatStreamEvent>` from `StreamAsync` and assert `Type`/`Model`/`Content`.

### File Structure
- Add `Tests/AIApp.Business.Tests/AIApp.Business.Tests.csproj`
- Add `Tests/AIApp.Business.Tests/ModelRouterTests.cs`
- Add `Tests/AIApp.Business.Tests/ChatOrchestratorTests.cs`
- Add `Tests/AIApp.Business.Tests/ChatServiceTests.cs`
- Add `Tests/AIApp.Business.Tests/Fakes/FakeAgentRunner.cs`
- Modify `Business/AI/Orchestration/ChatOrchestrator.cs`
- Modify `Business/ChatService.cs`
- Modify `UI/Server/Program.cs`
- Modify `AIDemo.slnx`
- Add `Business/AI/Agents/IAgentRunner.cs`, `AgentRunner.cs`

### Architecture Diagram
```mermaid
graph LR
  subgraph tests [AIApp.Business.Tests]
    ORT[ChatOrchestratorTests]
    CST[ChatServiceTests]
    MRT[ModelRouterTests]
    Fake[FakeAgentRunner]
  end
  ORT --> CO[ChatOrchestrator]
  ORT --> Fake
  CST --> CS[ChatService]
  CST --> Fake
  MRT --> MR[ModelRouter]
  CO --> MR
  CO --> Fake
```

### Risks
- `AIAgent` update types (`AgentResponseUpdate`) must match the SDK (`Microsoft.Agents.AI` 1.28.0); fake yields objects with `Text` set.
- Static `SemaphoreSlim ModelGate` in `ChatOrchestrator` is process-wide — tests should run sequentially for stream tests or accept serialization.
- Moving `CreateCoderAgent` to DI must not break local llama.cpp V1 usage (same endpoint/model/instructions).

# Testing

### Validation Approach
Run `dotnet test Tests/AIApp.Business.Tests/AIApp.Business.Tests.csproj`.

### Key Scenarios
- Router: coding keyword → `gpt-coder`; extract/classify → `gpt-mini`; otherwise `gpt-general`.
- Orchestrator happy path: metadata with routed model, deltas from fake runner, terminal `done`.
- Orchestrator skips empty `Text` updates.
- Orchestrator validation failures throw `ArgumentException`.
- ChatService stream yields only non-empty chunks; `GetReplyAsync` returns fake text.

### Edge Cases
- Cancellation on stream (`CancellationToken`).
- Message role not user/assistant.
- More than 40 messages.

# Delivery Steps

### ✓ Step 1: Add xUnit project and IAgentRunner seam
Solution has Tests/AIApp.Business.Tests targeting net10.0, and production code talks to IAgentRunner instead of constructing AIAgent inside ChatService/ChatOrchestrator.

- Create `Tests/AIApp.Business.Tests/AIApp.Business.Tests.csproj` (xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk, NSubstitute, project ref to `AIApp.Business`).
- Add the test project to `AIDemo.slnx`.
- Add `IAgentRunner` + `AgentRunner` wrapping `AIAgent`.
- Inject `IAgentRunner` into `ChatOrchestrator`; register in `Program.cs`.
- Inject a coder `IAgentRunner` into `ChatService` (move `CreateCoderAgent` out of the service); register in `Program.cs` so V1 still uses gpt-coder / CSharpCoder instructions.

### ✓ Step 2: Unit-test ModelRouter and ChatOrchestrator (V2)
V2 routing and stream event sequence are covered by mocked xUnit tests.

- Add `ModelRouterTests` for keyword → model mapping.
- Add `FakeAgentRunner` that yields configured text chunks.
- Add `ChatOrchestratorTests`: happy path metadata/delta/done, empty chunk skip, validation cases, cancellation.

### ✓ Step 3: Unit-test ChatService stream and reply (V1)
V1 ChatService is covered without localhost:8080.

- Add `ChatServiceTests` using `FakeAgentRunner` for `GetReplyStreamAsync` and `GetReplyAsync`.
- Assert empty updates are omitted and cancellation is honored.
- Run `dotnet test` on the new project.