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
    }
}
