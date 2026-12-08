using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System;
using System.Collections.Generic;

namespace EventBus.InProcess.Tests.Mocks
{
    internal static class ServiceScopeFactorySubstitute
    {
        public static IServiceScopeFactory Create(IDictionary<Type, object> services)
        {
            var serviceProvider = Substitute.For<IServiceProvider>();

            foreach (var service in services)
            {
                serviceProvider.GetService(service.Key).Returns(service.Value);
            }

            var serviceScope = Substitute.For<IServiceScope>();
            serviceScope.ServiceProvider.Returns(serviceProvider);

            var serviceScopeFactory = Substitute.For<IServiceScopeFactory>();
            serviceScopeFactory.CreateScope().Returns(serviceScope);

            serviceProvider.GetService(typeof(IServiceScopeFactory)).Returns(serviceScopeFactory);

            return serviceScopeFactory;
        }
    }
}
