using System;

namespace EventBus.InProcess
{
    public class EventRemovedArgs(Type @event) : EventArgs
    {
        public Type Event { get; } = @event;
    }
}