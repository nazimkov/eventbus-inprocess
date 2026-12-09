using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace EventBus.InProcess.Tests.Integration
{
    public class HandlerRegistrationTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task RegisteredHandlers_DeliverEventsAndDisposeScopedInstances(bool shared)
        {
            var tracker = new Tracker(3);
            var services = new ServiceCollection();
            services.AddSingleton(tracker);
            services.AddScoped<MultiHandler>();
            services.AddEventBusHandler<FirstEvent, MultiHandler>();
            services.AddEventBusHandler<FirstEvent, MultiHandler>();
            services.AddEventBusHandler<SecondEvent, MultiHandler>();
            services.AddEventBusHandler<FirstEvent, OtherHandler>(ServiceLifetime.Scoped);
            if (shared)
            {
                services.AddEventBusWithSharedChannel();
            }
            else
            {
                services.AddEventBus();
            }

            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            var bus = provider.GetRequiredService<IEventBus>();
            await bus.PublishAsync(new FirstEvent());
            await bus.PublishAsync(new SecondEvent());
            await tracker.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(3, tracker.Disposed);
            Assert.Equal(2, tracker.MultiInstances.Count);
            Assert.NotSame(tracker.MultiInstances[0], tracker.MultiInstances[1]);
            Assert.Equal(2, tracker.FirstCount);
            Assert.Equal(1, tracker.SecondCount);

            bus.Unsubscribe<FirstEvent, OtherHandler>();
            var subscriptions = provider.GetRequiredService<IEventBusSubscriptionManager>();
            Assert.Equal(new[] { typeof(MultiHandler) }, subscriptions.GetHandlersForEvent<FirstEvent>());
            bus.Subscribe<FirstEvent, OtherHandler>();
            Assert.Equal(2, subscriptions.GetHandlersForEvent<FirstEvent>().Count());
        }

        [Fact]
        public async Task AssemblyScanning_RegistersAllClosedHandlersAndAvoidsDuplicates()
        {
            var tracker = new Tracker(3);
            var services = new ServiceCollection();
            services.AddSingleton(tracker);
            services.AddEventBus();
            services.AddEventBusHandler<FirstEvent, MultiHandler>(ServiceLifetime.Scoped);
            services.AddEventBusHandlersFromAssembly(typeof(HandlerRegistrationTests).Assembly, ServiceLifetime.Scoped);
            services.AddEventBusHandlersFromAssembly(typeof(HandlerRegistrationTests).Assembly, ServiceLifetime.Scoped);
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            var bus = provider.GetRequiredService<IEventBus>();

            await bus.PublishAsync(new FirstEvent());
            await bus.PublishAsync(new SecondEvent());
            await tracker.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(2, tracker.FirstCount);
            Assert.Equal(1, tracker.SecondCount);
            Assert.Equal(ServiceLifetime.Scoped, services.Single(d => d.ServiceType == typeof(MultiHandler)).Lifetime);
            Assert.DoesNotContain(services, d => d.ServiceType == typeof(OpenHandler<>));
        }

        [Fact]
        public async Task Registration_PreservesExistingFactoryAndUsesTransientByDefault()
        {
            var tracker = new Tracker(2);
            var services = new ServiceCollection();
            services.AddSingleton(tracker);
            services.AddScoped<MultiHandler>(_ => new MultiHandler(tracker));
            services.AddEventBusHandler<FirstEvent, MultiHandler>();
            services.AddEventBusHandler<FirstEvent, OtherHandler>();
            services.AddEventBus();
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

            await provider.GetRequiredService<IEventBus>().PublishAsync(new FirstEvent());
            await tracker.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(2, tracker.FirstCount);
            Assert.NotNull(services.Single(d => d.ServiceType == typeof(MultiHandler)).ImplementationFactory);
            Assert.Equal(ServiceLifetime.Transient, services.Single(d => d.ServiceType == typeof(OtherHandler)).Lifetime);
        }

        [Fact]
        public void Registration_ValidatesArguments()
        {
            var services = new ServiceCollection();
            Assert.Throws<ArgumentNullException>(() => ServiceCollectionExtensions.AddEventBusHandler<FirstEvent, MultiHandler>(null));
            Assert.Throws<ArgumentNullException>(() => services.AddEventBusHandlersFromAssembly(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddEventBusHandler<FirstEvent, MultiHandler>((ServiceLifetime)99));
            Assert.Throws<ArgumentOutOfRangeException>(() => services.AddEventBusHandlersFromAssembly(typeof(HandlerRegistrationTests).Assembly, (ServiceLifetime)99));
            Assert.Empty(services);
        }

        public sealed class FirstEvent : IntegrationEvent { }
        public sealed class SecondEvent : IntegrationEvent { }

        public sealed class Tracker(int expectedDisposals)
        {
            public List<MultiHandler> MultiInstances { get; } = new();
            public int FirstCount;
            public int SecondCount;
            public int Disposed;
            public TaskCompletionSource<bool> Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public void DisposeHandler()
            {
                if (Interlocked.Increment(ref Disposed) == expectedDisposals)
                {
                    Completed.TrySetResult(true);
                }
            }
        }

        public sealed class MultiHandler(Tracker tracker) : IIntegrationEventHandler<FirstEvent>, IIntegrationEventHandler<SecondEvent>, IDisposable
        {
            public Task HandleAsync(FirstEvent @event, CancellationToken cancellationToken)
            {
                lock (tracker.MultiInstances) { tracker.MultiInstances.Add(this); }
                Interlocked.Increment(ref tracker.FirstCount);
                return Task.CompletedTask;
            }

            public Task HandleAsync(SecondEvent @event, CancellationToken cancellationToken)
            {
                lock (tracker.MultiInstances) { tracker.MultiInstances.Add(this); }
                Interlocked.Increment(ref tracker.SecondCount);
                return Task.CompletedTask;
            }

            public void Dispose() => tracker.DisposeHandler();
        }

        public sealed class OtherHandler(Tracker tracker) : IIntegrationEventHandler<FirstEvent>, IDisposable
        {
            public Task HandleAsync(FirstEvent @event, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref tracker.FirstCount);
                return Task.CompletedTask;
            }

            public void Dispose() => tracker.DisposeHandler();
        }

        public class OpenHandler<T> : IIntegrationEventHandler<T> where T : IntegrationEvent
        {
            public Task HandleAsync(T @event, CancellationToken cancellationToken) => Task.CompletedTask;
        }
    }
}
