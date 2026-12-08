using System;
using System.Threading.Channels;

namespace EventBus.InProcess.Internals
{
    internal sealed class DefaultEventBusConfig : IEventBusConfig
    {
        private int? _channelCapacity;
        private BoundedChannelFullMode _channelFullMode = BoundedChannelFullMode.Wait;

        public int? ChannelCapacity
        {
            get => _channelCapacity;
            set
            {
                if (value.HasValue && value.Value <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), "Channel capacity must be positive.");
                }

                _channelCapacity = value;
            }
        }

        public BoundedChannelFullMode ChannelFullMode
        {
            get => _channelFullMode;
            set
            {
                if (!Enum.IsDefined(typeof(BoundedChannelFullMode), value))
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                _channelFullMode = value;
            }
        }

        public bool AllowSynchronousContinuations { get; set; }
    }
}
