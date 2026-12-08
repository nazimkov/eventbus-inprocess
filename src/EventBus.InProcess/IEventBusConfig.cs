using System.Threading.Channels;

namespace EventBus.InProcess
{
    public interface IEventBusConfig
    {
        /// <summary>Gets or sets each queue's capacity. Null creates an unbounded queue.</summary>
        int? ChannelCapacity { get; set; }

        /// <summary>Gets or sets the behavior when a bounded queue is full. Defaults to Wait.</summary>
        BoundedChannelFullMode ChannelFullMode { get; set; }

        /// <summary>Gets or sets whether channel operations may execute continuations synchronously.</summary>
        bool AllowSynchronousContinuations { get; set; }
    }
}
