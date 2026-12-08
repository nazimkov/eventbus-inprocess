using EventBus.InProcess.Internals;
using EventBus.InProcess.Internals.Channels;
using EventBus.InProcess.Tests.Mocks;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System;
using System.Collections.Generic;
using Xunit;

namespace EventBus.InProcess.Tests
{
    public class EventBusInProcessTests
    {
        private readonly IEventBusSubscriptionManager _subManager;
        private readonly IChanneslManager _channelsManager;
        private readonly IServiceScopeFactory _scopeFactory;

        public EventBusInProcessTests()
        {
            _subManager = Substitute.For<IEventBusSubscriptionManager>();
            _channelsManager = Substitute.For<IChanneslManager>();
            _scopeFactory = ServiceScopeFactorySubstitute.Create(new Dictionary<Type, object>());
        }

        [Theory]
        [MemberData(nameof(GetCtorExceptionTestData))]
        public void Ctor_OneOfParameterIsNull_ThrowsArgumentNullException(
            IEventBusSubscriptionManager subsManager,
            IChanneslManager channelManager,
            IServiceScopeFactory scopeFactory)
        {
            // Act
            // Assert
            Assert.Throws<ArgumentNullException>(() => new EventBusInProcess(subsManager, channelManager, scopeFactory));
        }

        [Fact]
        public void Ctor_AllParametersPassed_InstanceCreated()
        {
            // Act
            var bus = new EventBusInProcess(_subManager, _channelsManager, _scopeFactory);

            // Assert
            Assert.NotNull(bus);
        }

        public static IEnumerable<object[]> GetCtorExceptionTestData()
        {
            var subManagerEmpty = Substitute.For<IEventBusSubscriptionManager>();
            var channelManagerEmpty = Substitute.For<IChanneslManager>();
            var scopeFactoryEmpty = Substitute.For<IServiceScopeFactory>();

            yield return new object[] { null, channelManagerEmpty, scopeFactoryEmpty };
            yield return new object[] { subManagerEmpty, null, scopeFactoryEmpty };
            yield return new object[] { subManagerEmpty, channelManagerEmpty, null };
        }
    }
}
