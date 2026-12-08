using EventBus.InProcess.Tests.Common.Data;
using System;
using System.Threading.Tasks;
using Xunit;

namespace EventBus.InProcess.Tests.Integration
{
    public class EventBusInProcessTests(ServiceCollectionFixture fixture) : IClassFixture<ServiceCollectionFixture>
    {
        [Fact]
        public async Task PublishAsync_EventWithHandler_HandlerReceivesEvent()
        {
            // Arrange
            var sendedEvent = new TestEvent();
            var completion = new TaskCompletionSource<TestEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.RegisterHandler(new TestEventHandler(e => completion.TrySetResult(e)));

            var bus = fixture.GetEventBus();

            // Act
            bus.Subscribe<TestEvent, TestEventHandler>();
            await bus.PublishAsync(sendedEvent);

            // Assert
            var receivedEvent = await completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotNull(receivedEvent);
            AssertEventsEqual(sendedEvent, receivedEvent);
        }

        [Fact]
        public async Task PublishAsync_EventWithMultipleHandlers_AllHandlersReceiveEvent()
        {
            // Arrange
            var sendedEvent = new TestEvent();
            var firstCompletion = new TaskCompletionSource<TestEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondCompletion = new TaskCompletionSource<TestEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.RegisterHandler(new TestEventHandler(e => firstCompletion.TrySetResult(e)));
            fixture.RegisterHandler(new SecondTestEventHandler(e => secondCompletion.TrySetResult(e)));

            var bus = fixture.GetEventBus();

            // Act
            bus.Subscribe<TestEvent, TestEventHandler>();
            bus.Subscribe<TestEvent, SecondTestEventHandler>();
            await bus.PublishAsync(sendedEvent);

            // Assert
            var receivedEvents = await Task.WhenAll(firstCompletion.Task, secondCompletion.Task)
                .WaitAsync(TimeSpan.FromSeconds(10));

            foreach (var receivedEvent in receivedEvents)
            {
                Assert.NotNull(receivedEvent);
                AssertEventsEqual(sendedEvent, receivedEvent);
            }
        }

        private void AssertEventsEqual(IntegrationEvent expected, IntegrationEvent given)
        {
            Assert.Equal(expected.Id, given.Id);
            Assert.Equal(expected.CreationDate, given.CreationDate);
        }
    }
}
