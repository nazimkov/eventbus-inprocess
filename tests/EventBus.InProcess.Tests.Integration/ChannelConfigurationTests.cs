using EventBus.InProcess.Tests.Common.Data;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Xunit;

namespace EventBus.InProcess.Tests.Integration
{
    public class ChannelConfigurationTests
    {
        [Fact]
        public void AddEventBus_DefaultConfiguration_UsesUnboundedQueues()
        {
            var services = new ServiceCollection();
            services.AddEventBus();
            using var provider = services.BuildServiceProvider();

            var config = provider.GetRequiredService<IEventBusConfig>();

            Assert.Null(config.ChannelCapacity);
            Assert.Equal(BoundedChannelFullMode.Wait, config.ChannelFullMode);
            Assert.False(config.AllowSynchronousContinuations);
            Assert.NotNull(provider.GetRequiredService<IEventBus>());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void AddEventBus_InvalidCapacity_ThrowsArgumentOutOfRangeException(int capacity)
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                services.AddEventBus(config => config.ChannelCapacity = capacity));
        }

        [Fact]
        public void AddEventBus_InvalidFullMode_ThrowsArgumentOutOfRangeException()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                services.AddEventBus(config => config.ChannelFullMode = (BoundedChannelFullMode)100));
        }

        [Fact]
        public void AddEventBus_NullCallback_ThrowsArgumentNullException()
        {
            var services = new ServiceCollection();

            Assert.Throws<ArgumentNullException>(() => services.AddEventBus(null));
        }

        [Fact]
        public void AddEventBus_PreRegisteredConfiguration_PreservesConfiguration()
        {
            var config = new CustomConfig();
            var services = new ServiceCollection();
            services.AddSingleton<IEventBusConfig>(config);
            services.AddEventBus();
            using var provider = services.BuildServiceProvider();

            Assert.Same(config, provider.GetRequiredService<IEventBusConfig>());
            Assert.NotNull(provider.GetRequiredService<IEventBus>());
        }

        [Fact]
        public async Task PublishAsync_UnboundedQueue_DoesNotWaitForHandler()
        {
            var handler = new BlockingHandler(11);
            using var provider = CreateProvider(handler, _ => { });
            var bus = provider.GetRequiredService<IEventBus>();
            bus.Subscribe<TestEvent, BlockingHandler>();
            await bus.PublishAsync(new TestEvent());
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

            for (var i = 0; i < 10; i++)
            {
                await bus.PublishAsync(new TestEvent()).WaitAsync(TimeSpan.FromSeconds(10));
            }

            handler.Release.TrySetResult(true);
            await handler.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(11, handler.Events.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task PublishAsync_FullQueue_WaitsForSpaceAndSupportsCancellation(bool shared)
        {
            var handler = new BlockingHandler(3);
            using var provider = CreateProvider(handler, config => config.ChannelCapacity = 1, shared);
            var bus = provider.GetRequiredService<IEventBus>();
            bus.Subscribe<TestEvent, BlockingHandler>();
            var first = new TestEvent();
            var second = new TestEvent();
            var third = new TestEvent();
            await bus.PublishAsync(first);
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await bus.PublishAsync(second);

            using var cts = new CancellationTokenSource();
            var cancelledPublish = bus.PublishAsync(new TestEvent(), cts.Token);
            Assert.False(cancelledPublish.IsCompleted);
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                cancelledPublish.WaitAsync(TimeSpan.FromSeconds(10)));

            var waitingPublish = bus.PublishAsync(third);
            Assert.False(waitingPublish.IsCompleted);
            handler.Release.TrySetResult(true);
            await waitingPublish.WaitAsync(TimeSpan.FromSeconds(10));
            await handler.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { first, second, third }, handler.Events);
        }

        [Fact]
        public async Task Publish_FullQueue_BlocksUntilSpaceIsAvailable()
        {
            var handler = new BlockingHandler(3);
            using var provider = CreateProvider(handler, config => config.ChannelCapacity = 1);
            var bus = provider.GetRequiredService<IEventBus>();
            bus.Subscribe<TestEvent, BlockingHandler>();
            var first = new TestEvent();
            var second = new TestEvent();
            var third = new TestEvent();
            await bus.PublishAsync(first);
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await bus.PublishAsync(second);

            var publishing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var waitingPublish = Task.Run(() =>
            {
                publishing.TrySetResult(true);
                bus.Publish(third);
            });
            await publishing.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var firstCompleted = await Task.WhenAny(waitingPublish, Task.Delay(100));
            Assert.NotSame(waitingPublish, firstCompleted);

            handler.Release.TrySetResult(true);
            await waitingPublish.WaitAsync(TimeSpan.FromSeconds(10));
            await handler.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { first, second, third }, handler.Events);
        }

        [Theory]
        [InlineData(BoundedChannelFullMode.DropWrite, 1, 2, false)]
        [InlineData(BoundedChannelFullMode.DropOldest, 2, 3, false)]
        [InlineData(BoundedChannelFullMode.DropNewest, 1, 3, false)]
        [InlineData(BoundedChannelFullMode.DropWrite, 1, 2, true)]
        [InlineData(BoundedChannelFullMode.DropOldest, 2, 3, true)]
        [InlineData(BoundedChannelFullMode.DropNewest, 1, 3, true)]
        public async Task PublishAsync_FullQueue_AppliesConfiguredDropMode(
            BoundedChannelFullMode fullMode, int firstQueuedIndex, int secondQueuedIndex, bool shared)
        {
            var handler = new BlockingHandler(3);
            using var provider = CreateProvider(handler, config =>
            {
                config.ChannelCapacity = 2;
                config.ChannelFullMode = fullMode;
                config.AllowSynchronousContinuations = true;
            }, shared);
            var bus = provider.GetRequiredService<IEventBus>();
            bus.Subscribe<TestEvent, BlockingHandler>();
            var events = new[] { new TestEvent(), new TestEvent(), new TestEvent(), new TestEvent() };
            await bus.PublishAsync(events[0]);
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

            for (var i = 1; i < events.Length; i++)
            {
                await bus.PublishAsync(events[i]).WaitAsync(TimeSpan.FromSeconds(10));
            }

            handler.Release.TrySetResult(true);
            await handler.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { events[0], events[firstQueuedIndex], events[secondQueuedIndex] }, handler.Events);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task PublishAsync_FullQueue_DisposingProviderReleasesWaitingPublisher(bool shared)
        {
            var handler = new BlockingHandler(3);
            using var provider = CreateProvider(handler, config => config.ChannelCapacity = 1, shared);
            var bus = provider.GetRequiredService<IEventBus>();
            bus.Subscribe<TestEvent, BlockingHandler>();
            await bus.PublishAsync(new TestEvent());
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await bus.PublishAsync(new TestEvent());
            var waitingPublish = bus.PublishAsync(new TestEvent());
            Assert.False(waitingPublish.IsCompleted);

            provider.Dispose();

            await Assert.ThrowsAsync<ChannelClosedException>(() =>
                waitingPublish.WaitAsync(TimeSpan.FromSeconds(10)));
        }

        private static ServiceProvider CreateProvider(BlockingHandler handler, Action<IEventBusConfig> configure, bool shared = false)
        {
            var services = new ServiceCollection();
            if (shared)
            {
                services.AddEventBusWithSharedChannel(configure);
            }
            else
            {
                services.AddEventBus(configure);
            }
            services.AddScoped(_ => handler);
            return services.BuildServiceProvider();
        }

        private sealed class CustomConfig : IEventBusConfig
        {
            public int? ChannelCapacity { get; set; } = 2;
            public BoundedChannelFullMode ChannelFullMode { get; set; } = BoundedChannelFullMode.Wait;
            public bool AllowSynchronousContinuations { get; set; }
        }

        private sealed class BlockingHandler(int expectedCount) : IIntegrationEventHandler<TestEvent>
        {
            public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<bool> Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public List<TestEvent> Events { get; } = new();

            public async Task HandleAsync(TestEvent @event, CancellationToken cancellationToken)
            {
                if (Events.Count == 0)
                {
                    Started.TrySetResult(true);
                    await Release.Task.WaitAsync(cancellationToken);
                }

                Events.Add(@event);
                if (Events.Count == expectedCount)
                {
                    Completed.TrySetResult(true);
                }
            }
        }
    }
}
