using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace EventBus.InProcess.Tests.Integration
{
    public class SharedChannelTests
    {
        [Fact]
        public async Task SharedChannel_DeliversDifferentTypesInOrder_WithSharedCapacity()
        {
            var handler = new Handlers();
            var services = new ServiceCollection();
            services.AddEventBusWithSharedChannel(config => config.ChannelCapacity = 1);
            services.AddScoped(_ => handler);
            using var provider = services.BuildServiceProvider();
            var bus = provider.GetRequiredService<IEventBus>();
            bus.Subscribe<FirstEvent, Handlers>();
            bus.Subscribe<SecondEvent, Handlers>();

            var first = new FirstEvent();
            var second = new SecondEvent();
            var third = new FirstEvent();
            await bus.PublishAsync(first);
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await bus.PublishAsync(second);
            var waiting = bus.PublishAsync(third);
            Assert.False(waiting.IsCompleted);

            handler.Release.TrySetResult(true);
            await waiting.WaitAsync(TimeSpan.FromSeconds(10));
            await handler.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new IntegrationEvent[] { first, second, third }, handler.Events);
        }

        [Fact]
        public async Task SharedChannel_UnsubscribeAndResubscribe_DoesNotAffectOtherTypes()
        {
            var handler = new RecordingHandler();
            var services = new ServiceCollection();
            services.AddEventBusWithSharedChannel();
            services.AddScoped(_ => handler);
            using var provider = services.BuildServiceProvider();
            var bus = provider.GetRequiredService<IEventBus>();
            bus.Subscribe<FirstEvent, RecordingHandler>();
            bus.Subscribe<SecondEvent, RecordingHandler>();
            bus.Unsubscribe<FirstEvent, RecordingHandler>();

            await bus.PublishAsync(new FirstEvent());
            var second = new SecondEvent();
            await bus.PublishAsync(second);
            Assert.Same(second, await handler.Received.Task.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal(0, handler.FirstCount);

            bus.Subscribe<FirstEvent, RecordingHandler>();
            await bus.PublishAsync(new FirstEvent());
            await handler.FirstReceived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(1, handler.FirstCount);
        }

        [Fact]
        public async Task SharedChannel_CreatesAndDisposesAScopeForEachEvent()
        {
            var tracker = new ScopeTracker();
            var services = new ServiceCollection();
            services.AddEventBusWithSharedChannel();
            services.AddSingleton(tracker);
            services.AddScoped<ScopedHandler>();
            using var provider = services.BuildServiceProvider();
            var bus = provider.GetRequiredService<IEventBus>();
            bus.Subscribe<FirstEvent, ScopedHandler>();
            bus.Subscribe<SecondEvent, ScopedHandler>();

            await bus.PublishAsync(new FirstEvent());
            await bus.PublishAsync(new SecondEvent());
            await tracker.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(2, tracker.Instances.Count);
            Assert.NotSame(tracker.Instances[0], tracker.Instances[1]);
            Assert.Equal(2, tracker.Disposed);
        }

        private sealed class FirstEvent : IntegrationEvent { }
        private sealed class SecondEvent : IntegrationEvent { }

        private sealed class ScopeTracker
        {
            public List<ScopedHandler> Instances { get; } = new();
            public int Disposed { get; set; }
            public TaskCompletionSource<bool> Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private sealed class ScopedHandler : IIntegrationEventHandler<FirstEvent>, IIntegrationEventHandler<SecondEvent>, IDisposable
        {
            private readonly ScopeTracker _tracker;

            public ScopedHandler(ScopeTracker tracker) => _tracker = tracker;

            public Task HandleAsync(FirstEvent @event, CancellationToken cancellationToken) => Handle();
            public Task HandleAsync(SecondEvent @event, CancellationToken cancellationToken) => Handle();

            private Task Handle()
            {
                _tracker.Instances.Add(this);
                return Task.CompletedTask;
            }

            public void Dispose()
            {
                _tracker.Disposed++;
                if (_tracker.Disposed == 2)
                {
                    _tracker.Completed.TrySetResult(true);
                }
            }
        }

        private sealed class Handlers : IIntegrationEventHandler<FirstEvent>, IIntegrationEventHandler<SecondEvent>
        {
            public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<bool> Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public List<IntegrationEvent> Events { get; } = new();

            public Task HandleAsync(FirstEvent @event, CancellationToken cancellationToken) => Handle(@event, cancellationToken);
            public Task HandleAsync(SecondEvent @event, CancellationToken cancellationToken) => Handle(@event, cancellationToken);

            private async Task Handle(IntegrationEvent @event, CancellationToken cancellationToken)
            {
                if (Events.Count == 0)
                {
                    Started.TrySetResult(true);
                    await Release.Task.WaitAsync(cancellationToken);
                }

                Events.Add(@event);
                if (Events.Count == 3)
                {
                    Completed.TrySetResult(true);
                }
            }
        }

        private sealed class RecordingHandler : IIntegrationEventHandler<FirstEvent>, IIntegrationEventHandler<SecondEvent>
        {
            public int FirstCount { get; private set; }
            public TaskCompletionSource<SecondEvent> Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<bool> FirstReceived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task HandleAsync(FirstEvent @event, CancellationToken cancellationToken)
            {
                FirstCount++;
                FirstReceived.TrySetResult(true);
                return Task.CompletedTask;
            }

            public Task HandleAsync(SecondEvent @event, CancellationToken cancellationToken)
            {
                Received.TrySetResult(@event);
                return Task.CompletedTask;
            }
        }
    }
}
