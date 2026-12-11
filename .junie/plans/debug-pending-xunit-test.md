---
sessionId: session-261128-083119-5cdm
---

# Requirements

### Overview & Goals
Unblock starting a **test** debug session for xUnit `[Theory]` tests (`ModelRouterKeywordTests` and `ModelRouterTests`). Rider currently has **no editor gutter run points** on those files, so Debug from the source file never launches `testhost` and the session stays Pending.


### Scope
**In scope**
- Why Debug does not start from `Tests/AIApp.Business.Tests/ModelRouterKeywordTests.cs` (and `ModelRouterTests.cs`).
- How to start Debug from Rider’s **Unit Tests** window / existing session, not from `AIApp.Server: http/https`.
- Breakpoint on executable lines inside the theory body.

**Out of scope**
- Changing `ModelRouter` production logic.
- Changing NuGet packages or `AIApp.Business.Tests.csproj` unless the Unit Tests window also cannot discover tests after a refresh.

### Functional Requirements
- User can start Debug so `testhost` attaches and a bound breakpoint in the theory body is hit.
- User does not start a web launch profile when intending to debug a unit test.

# Technical Design

### Current Implementation
`ModelRouterKeywordTests.SelectModel_ClassKeywordDoesNotOverrideIntent` is an xUnit `[Theory]` with two `[InlineData]` rows (lines 8–16 of `ModelRouterKeywordTests.cs`). `ModelRouterTests` is the same pattern.

Project: `net10.0`, xUnit 2.9.3, `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio` (`Tests/AIApp.Business.Tests/AIApp.Business.Tests.csproj`). `dotnet test --list-tests` discovers the cases. Rider **run configurations** are: `AIApp.Server: http`, `AIApp.Server: https`, `All tests from Solution`, `All tests from Solution #2` (active session), `Continuous Testing`.

`AIDemo.sln.DotSettings.user` already stores an xUnit test id: `xUnit::...::AIApp.Business.Tests.ModelRouterKeywordTests` under session **Continuous Testing**. Discovery in the Unit Tests store works; **gutter PSI run points do not** (`get_run_configurations` for both test files returns `runPoints: []`). That is why Debug from the editor never starts.

### Key Decisions
- **Do not use the editor gutter** until Rider shows a green Run/Debug icon on the method. Start Debug from **Unit Tests** (session `All tests from Solution #2` or `Continuous Testing`).
- **Never use** `AIApp.Server: http` / `https` for this; those start the web app, not testhost.
- Breakpoint on `var model = ModelRouter.SelectModel(prompt);` (line 13 in `ModelRouterKeywordTests.cs`, line 14 in `ModelRouterTests.cs`), not on `[Theory]`/`[InlineData]`.
- Prefer **one child InlineData** in the tree. If the tree has no children, Debug the class/method from the Unit Tests window after **Refresh**.
- Optional last resort (only if the Unit Tests window is empty after refresh): add a temporary `[Fact]` that calls `SelectModel` with one prompt so the gutter appears. Do not change packages first.

### How to start Debug (Unit Tests window)
1. Stop any running debug session (red Stop).
2. Open **View → Tool Windows → Unit Tests**.
3. Select session **All tests from Solution #2** (marked active) or **Continuous Testing** (already scoped to `ModelRouterKeywordTests`).
4. Click **Refresh** if the tree is empty; expand `AIApp.Business.Tests` → `ModelRouterKeywordTests` → `SelectModel_ClassKeywordDoesNotOverrideIntent`.
5. Right-click **one InlineData row** (or the method if rows are not listed) → **Debug**.
6. Confirm Debug tool window process is `testhost` / `AIApp.Business.Tests`, not Kestrel/`AIApp.Server`.
7. Confirm the breakpoint is solid (bound). If hollow: rebuild Debug, retry.

### Why Debug still does not start
- Gutter has no run configuration for the theory file (`runPoints` empty) — expected with current Rider state; use Unit Tests window.
- Run dropdown left on **AIApp.Server: http/https** — web profile, tests stay Pending or never run.
- Previous debug/testhost still running — Stop first.
- Breakpoint on attributes — never binds; test can finish without stopping.

### Architecture Diagram
```mermaid
graph LR
  Wrong[Gutter or Server profile] --> Pending[Pending no testhost]
  UT[Unit Tests session] --> Case[Theory or InlineData]
  Case --> Host[testhost Debug]
  Host --> BP[Breakpoint in method body]
```

### Risks
- Agent/API cannot create a run config from `filePath`+`line` while `runPoints` is empty; the user must click Debug in Unit Tests.
- First discovery after restore can be slow on .NET 10.

# Delivery Steps

### ! Step 1: Start Debug from Unit Tests, not the gutter
Debug is launched from an existing unit-test session so testhost starts.

- Stop any current debug session.
- Open Unit Tests; use **All tests from Solution #2** or **Continuous Testing**.
- Debug `ModelRouterKeywordTests` (one InlineData if visible).
- Do not use `AIApp.Server: http/https` or the empty editor gutter.

### ! Step 2: Bind breakpoint and confirm testhost
Debugger attaches to testhost and stops in the theory body.

- Breakpoint on line 13 of `ModelRouterKeywordTests.cs` (`ModelRouter.SelectModel(prompt)`).
- Rebuild `AIApp.Business.Tests` Debug if the breakpoint is hollow.
- Confirm attached process is testhost; if still Pending, Stop and Debug the same test again from Unit Tests only.