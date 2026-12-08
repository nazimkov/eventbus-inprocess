# EventBus in-process

[![Build Status](https://dev.azure.com/tram23/github/_apis/build/status/nazimkov.eventbus-inprocess?branchName=master)](https://dev.azure.com/tram23/github/_build/latest?definitionId=1&branchName=master)

![EventBus in-process logo](assets/eventbus-inprocess_128x128.png)

EventBus.InProcess is a small in-memory publish/subscribe library for .NET applications. It uses `System.Threading.Channels` to queue events and Microsoft dependency injection to resolve their handlers. It is intended for communication within a single process; events and subscriptions are not persisted or shared across processes.

## Getting started

Add a reference to the `EventBus.InProcess` package or library project. Define an event and a handler:

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using EventBus.InProcess;

public sealed class OrderPlaced : IntegrationEvent
{
    public string OrderId { get; set; }
}

public sealed class OrderPlacedHandler : IIntegrationEventHandler<OrderPlaced>
{
    public Task HandleAsync(OrderPlaced message, CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Order placed: {message.OrderId}");
        return Task.CompletedTask;
    }
}
```

Register the bus and the concrete handler type with dependency injection, then subscribe before publishing:

```csharp
using System;
using EventBus.InProcess;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddEventBus();
services.AddScoped<OrderPlacedHandler>();

using var provider = services.BuildServiceProvider();
var bus = provider.GetRequiredService<IEventBus>();
bus.Subscribe<OrderPlaced, OrderPlacedHandler>();

await bus.PublishAsync(new OrderPlaced { OrderId = "123" });
Console.WriteLine("Press Enter to stop the application.");
Console.ReadLine(); // Keep the provider alive while queued events are processed.
```

`Publish` and `PublishAsync` enqueue an event; they do not wait for its handlers to finish. Subscribe at least one handler for an event type before publishing that type. Register each handler by its concrete type, since the bus resolves that type from a new dependency injection scope for each event. Multiple handlers can subscribe to the same event type; `Unsubscribe<TEvent, THandler>()` removes a subscription. Disposing the bus or its service provider cancels processing, so applications should manage their lifetime accordingly.

Each event type has an unbounded in-memory channel. Events for a type are read and its handlers invoked sequentially; different event types can be processed concurrently. Delivery is not durable and there is no built-in retry or completion acknowledgement.

## Projects

- `src/EventBus.InProcess`: public contracts, dependency injection registration, subscriptions, and channel-based implementation. The library targets .NET Standard 2.0.
- `tests/EventBus.InProcess.Tests`: unit tests for the bus, subscriptions, and channels.
- `tests/EventBus.InProcess.Tests.Integration`: dependency injection and event delivery integration tests.
- `tests/EventBus.InProcess.Tests.Common`: shared test events and handlers.
- `tests/EventBus.InProcess.Benckmark`: interactive BenchmarkDotNet and simple benchmark runners.

## Build and test

Install the .NET 11 SDK. The test and benchmark projects target .NET 11.

```sh
dotnet build EventBus.InProcess.slnx --configuration Release
dotnet test EventBus.InProcess.slnx --configuration Release
```

To run the interactive benchmarks:

```sh
dotnet run --project tests/EventBus.InProcess.Benckmark --configuration Release
```

## License

[MIT](LICENSE)
