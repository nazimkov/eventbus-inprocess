using EventBus.InProcess.Internals;
using EventBus.InProcess.Internals.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System;
using System.Linq;
using System.Reflection;

namespace EventBus.InProcess
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddEventBus(this IServiceCollection services)
        {
            services.TryAddSingleton<IEventBusConfig, DefaultEventBusConfig>();
            services.AddSingleton<IEventBusSubscriptionManager, InMemorySubscriptionManager>();
            services.AddSingleton<IChanneslManager, ThreadChanelsManager>();
            services.AddSingleton<IEventBus>(provider =>
            {
                var bus = new EventBusInProcess(
                    provider.GetRequiredService<IEventBusSubscriptionManager>(),
                    provider.GetRequiredService<IChanneslManager>(),
                    provider.GetRequiredService<IServiceScopeFactory>());
                try
                {
                    foreach (var subscription in provider.GetServices<HandlerSubscription>())
                    {
                        subscription.Subscribe(bus);
                    }

                    return bus;
                }
                catch
                {
                    ((IDisposable)bus).Dispose();
                    throw;
                }
            });

            return services;
        }

        /// <summary>Registers and subscribes a handler when the event bus is resolved.</summary>
        public static IServiceCollection AddEventBusHandler<TEvent, THandler>(
            this IServiceCollection services, ServiceLifetime lifetime = ServiceLifetime.Transient)
            where TEvent : IntegrationEvent
            where THandler : class, IIntegrationEventHandler<TEvent>
        {
            return AddHandler(services, typeof(TEvent), typeof(THandler), lifetime);
        }

        /// <summary>Registers and subscribes public, concrete handlers from an assembly.</summary>
        public static IServiceCollection AddEventBusHandlersFromAssembly(
            this IServiceCollection services, Assembly assembly, ServiceLifetime lifetime = ServiceLifetime.Transient)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }
            if (assembly == null)
            {
                throw new ArgumentNullException(nameof(assembly));
            }
            ValidateLifetime(lifetime);

            foreach (var handlerType in assembly.GetExportedTypes().Where(type =>
                type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters))
            {
                foreach (var handlerInterface in handlerType.GetInterfaces().Where(type =>
                    type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IIntegrationEventHandler<>)))
                {
                    AddHandler(services, handlerInterface.GetGenericArguments()[0], handlerType, lifetime);
                }
            }

            return services;
        }

        private static IServiceCollection AddHandler(IServiceCollection services, Type eventType, Type handlerType, ServiceLifetime lifetime)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }
            ValidateLifetime(lifetime);

            services.TryAdd(new ServiceDescriptor(handlerType, handlerType, lifetime));
            if (!services.Any(descriptor => descriptor.ServiceType == typeof(HandlerSubscription) &&
                descriptor.ImplementationInstance is HandlerSubscription subscription &&
                subscription.EventType == eventType && subscription.HandlerType == handlerType))
            {
                var subscriptionType = typeof(HandlerSubscription<,>).MakeGenericType(eventType, handlerType);
                services.AddSingleton(typeof(HandlerSubscription), (HandlerSubscription)Activator.CreateInstance(subscriptionType));
            }

            return services;
        }

        private static void ValidateLifetime(ServiceLifetime lifetime)
        {
            if (!Enum.IsDefined(typeof(ServiceLifetime), lifetime))
            {
                throw new ArgumentOutOfRangeException(nameof(lifetime));
            }
        }

        public static IServiceCollection AddEventBus(this IServiceCollection services, Action<IEventBusConfig> configure)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (configure == null)
            {
                throw new ArgumentNullException(nameof(configure));
            }

            var config = new DefaultEventBusConfig();
            configure(config);
            services.AddSingleton<IEventBusConfig>(config);

            return services.AddEventBus();
        }

        /// <summary>Registers an event bus that uses one channel for all event types.</summary>
        public static IServiceCollection AddEventBusWithSharedChannel(this IServiceCollection services)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddEventBus();
            services.Replace(ServiceDescriptor.Singleton<IChanneslManager, SharedChannelsManager>());
            return services;
        }

        /// <summary>Registers an event bus with one channel for all event types and configures that channel.</summary>
        public static IServiceCollection AddEventBusWithSharedChannel(this IServiceCollection services, Action<IEventBusConfig> configure)
        {
            services.AddEventBus(configure);
            services.Replace(ServiceDescriptor.Singleton<IChanneslManager, SharedChannelsManager>());
            return services;
        }
    }
}
