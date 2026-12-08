using EventBus.InProcess.Internals;
using EventBus.InProcess.Internals.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System;

namespace EventBus.InProcess
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddEventBus(this IServiceCollection services)
        {
            services.TryAddSingleton<IEventBusConfig, DefaultEventBusConfig>();
            services.AddSingleton<IEventBusSubscriptionManager, InMemorySubscriptionManager>();
            services.AddSingleton<IChanneslManager, ThreadChanelsManager>();
            services.AddSingleton<IEventBus, EventBusInProcess>();

            return services;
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
