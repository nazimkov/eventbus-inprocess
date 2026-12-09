# EventBus in-process

[![Build Status](https://github.com/nazimkov/eventbus-inprocess/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/nazimkov/eventbus-inprocess/actions/workflows/ci.yml)
[![Coverage](https://codecov.io/gh/nazimkov/eventbus-inprocess/branch/master/graph/badge.svg)](https://codecov.io/gh/nazimkov/eventbus-inprocess)
[![License](https://img.shields.io/github/license/nazimkov/eventbus-inprocess)](LICENSE)
[![.NET Standard 2.0](https://img.shields.io/badge/.NET%20Standard-2.0-512BD4?logo=dotnet&logoColor=white)](https://learn.microsoft.com/dotnet/standard/net-standard)

<p align="center">
  <img src="https://raw.githubusercontent.com/nazimkov/eventbus-inprocess/master/assets/eventbus-inprocess_128x128.png" alt="EventBus in-process logo" />
</p>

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

## Registering handlers with dependency injection

As an alternative to registering and subscribing each handler separately, register handlers with the service collection. They are subscribed automatically when the bus is first resolved:

```csharp
services.AddEventBus();
services.AddEventBusHandler<OrderPlaced, OrderPlacedHandler>();

using var provider = services.BuildServiceProvider();
var bus = provider.GetRequiredService<IEventBus>();
await bus.PublishAsync(new OrderPlaced { OrderId = "123" });
```

To discover handlers instead, call `services.AddEventBusHandlersFromAssembly(typeof(OrderPlacedHandler).Assembly)`. Scanning registers public, concrete, closed handler types for each `IIntegrationEventHandler<TEvent>` they implement. Open generic handlers are not scanned. Both registration methods default to transient handlers and accept a `ServiceLifetime` argument, for example `services.AddEventBusHandler<OrderPlaced, OrderPlacedHandler>(ServiceLifetime.Scoped)`. An existing concrete handler registration, including a factory or its lifetime, is preserved. Register it before calling these methods.

Repeated registration of the same event and handler pair does not create duplicate subscriptions. The bus still creates a scope per event, and `Unsubscribe<TEvent, THandler>()` and `Subscribe<TEvent, THandler>()` work with these registrations. Register all handlers before building the service provider; do not also manually subscribe an automatically registered pair unless it has first been unsubscribed. These methods work with both channel configurations and do not register the bus itself.

Each event type has an unbounded in-memory channel by default. Events for a type are read and its handlers invoked sequentially; different event types can be processed concurrently. Delivery is not durable and there is no built-in retry or completion acknowledgement.

## Channel configuration

Configure the queues when registering the bus:

```csharp
using System.Threading.Channels;

services.AddEventBus(config =>
{
    config.ChannelCapacity = 1000;
    config.ChannelFullMode = BoundedChannelFullMode.Wait;
    config.AllowSynchronousContinuations = false;
});
```

`ChannelCapacity` applies to each event type and must be positive; leaving it `null` uses unbounded queues. `ChannelFullMode` applies only to bounded queues and defaults to `Wait`: `PublishAsync` waits for space and supports cancellation, while `Publish` blocks until space is available. Avoid waiting for space from a handler publishing to its own full queue, since that handler must return before the queue can drain. The other modes (`DropWrite`, `DropOldest`, and `DropNewest`) discard events when the queue is full.

`AllowSynchronousContinuations` defaults to `false`. Enabling it lets channel operations run continuations inline, which may run handler code on the publishing thread. Configure these settings before resolving the bus; changes do not affect existing channels. The settings are registered as `IEventBusConfig` in dependency injection, and a custom implementation can also be registered before calling `AddEventBus()`.

To process all event types through one shared channel, use `AddEventBusWithSharedChannel()` instead of `AddEventBus()`. It also accepts a configuration callback:

```csharp
services.AddEventBusWithSharedChannel(config => config.ChannelCapacity = 1000);
```

The shared channel processes events sequentially across types, in the order they enter the queue. Its capacity and full mode apply to the entire queue, so one event type can delay or displace another. Event instances stay in memory and do not need JSON serialization. With a bounded queue in `Wait` mode, a handler must not wait to publish into the same full shared queue. An unhandled handler exception stops the shared channel and prevents further delivery for every event type. The parameterless overload also supports a pre-registered `IEventBusConfig`.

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

## Releases

Push a tag in the form `v<version>` (for example, `v1.2.3`) to build, test, pack, and publish a release to NuGet.org. Package publishing uses NuGet.org trusted publishing through GitHub Actions OpenID Connect. Configure the `nazimkov/eventbus-inprocess` repository and `.github/workflows/ci.yml` as a trusted publisher in NuGet.org, and set the repository Actions secret `NUGET_USER` to the NuGet.org profile name associated with the package (not the account email).

## License

[MIT](LICENSE)
