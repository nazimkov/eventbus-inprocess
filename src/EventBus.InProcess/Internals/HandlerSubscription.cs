using System;

namespace EventBus.InProcess.Internals
{
    internal abstract class HandlerSubscription
    {
        public abstract Type EventType { get; }
        public abstract Type HandlerType { get; }
        public abstract void Subscribe(IEventBus bus);
    }

    internal sealed class HandlerSubscription<TEvent, THandler> : HandlerSubscription
        where TEvent : IntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        public override Type EventType => typeof(TEvent);
        public override Type HandlerType => typeof(THandler);
        public override void Subscribe(IEventBus bus) => bus.Subscribe<TEvent, THandler>();
    }
}
