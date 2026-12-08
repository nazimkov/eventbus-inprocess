# Repository Guide

## Project layout

- `src/EventBus.InProcess/` contains the library. Public event bus contracts are at the project root; implementation details are under `Internals/`, including the in-memory subscription manager and channel implementation.
- `tests/EventBus.InProcess.Tests/` contains unit tests for the implementation and channel components.
- `tests/EventBus.InProcess.Tests.Integration/` contains integration tests using dependency injection.
- `tests/EventBus.InProcess.Tests.Common/` contains shared test events and handlers.
- `tests/EventBus.InProcess.Benckmark/` contains benchmarks; preserve the existing directory and project names unless renaming is part of the task.
- `EventBus.InProcess.sln` is the solution entry point.

## Build and test

- Build the solution with `dotnet build EventBus.InProcess.sln --configuration Release`.
- Run the test projects with `dotnet test EventBus.InProcess.sln --configuration Release`.
- The library targets `netstandard2.0`; tests and benchmarks target `netcoreapp2.2`. The checked-in Azure Pipelines configuration uses .NET Core SDK `2.2.300`, so newer SDKs may require compatibility adjustments for this older solution.

## Change guidance

- Keep changes focused on the event bus, its subscription manager, channels, dependency injection registration, and their tests.
- Preserve the public API and package compatibility unless the task explicitly calls for a breaking change or target framework update.
- When changing publish, subscribe, or unsubscribe behavior, consider handler resolution and scope lifetime, cancellation, disposal, and concurrent event delivery. Add or update tests in the corresponding unit or integration test project when behavior changes.
- Follow the surrounding C# style: explicit access modifiers, PascalCase public types and members, `_camelCase` private fields, and braces for control-flow blocks.
- Keep package and target framework changes consistent across the relevant project files and CI configuration.
