using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace EventBus.InProcess.Internals.Channels
{
    internal class ThreadChanelsManager : IChanneslManager
    {
        private readonly Dictionary<Type, (object Channel, CancellationTokenSource Cts, Action Complete)> _channels;
        private readonly CancellationTokenSource _internalCts;
        private readonly IEventBusConfig _config;

        public ThreadChanelsManager() : this(new DefaultEventBusConfig())
        {
        }

        public ThreadChanelsManager(IEventBusConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _channels = new Dictionary<Type, (object, CancellationTokenSource, Action)>();
            _internalCts = new CancellationTokenSource();
        }

        public async Task<IChannel<T>> CreateAsync<T>(Func<T, ValueTask> receiver, CancellationToken cancellationToken)
        {
            var eventType = typeof(T);

            if (HasChannel<T>())
            {
                return Get<T>();
            }

            var newChannel = _config.ChannelCapacity.HasValue
                ? Channel.CreateBounded<T>(new BoundedChannelOptions(_config.ChannelCapacity.Value)
                {
                    FullMode = _config.ChannelFullMode,
                    AllowSynchronousContinuations = _config.AllowSynchronousContinuations
                })
                : Channel.CreateUnbounded<T>(new UnboundedChannelOptions
                {
                    AllowSynchronousContinuations = _config.AllowSynchronousContinuations
                });
            var threadChannel = new ThreadChannel<T>(newChannel);

            var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _internalCts.Token);

            // TODO Consider to move from Task per Channel to one Channel for all events
            await Task.Factory.StartNew(async () =>
            {
                try
                {
                    using (linkedCts.Token.Register(threadChannel.Complete))
                    {
                        await threadChannel.ReadUntilCancelledAsync(receiver, linkedCts.Token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (linkedCts.IsCancellationRequested)
                {
                }
                finally
                {
                    threadChannel.Complete();
                }
            },
                linkedCts.Token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).ConfigureAwait(false);

            _channels.Add(eventType, (threadChannel, linkedCts, threadChannel.Complete));

            return threadChannel;
        }

        public IChannel<T> Get<T>()
        {
            var (channel, _, _) = GetChannelWithCts<T>();

            return (ThreadChannel<T>)channel;
        }

        public void DisposeChannel<T>()
        {
            var (_, cts, complete) = GetChannelWithCts<T>();

            using (cts) // Dispose linked CTS
            {
                complete();
                cts.Cancel();
            }

            _channels.Remove(typeof(T));
        }

        private (object, CancellationTokenSource, Action) GetChannelWithCts<T>()
        {
            var eventType = typeof(T);

            if (!_channels.TryGetValue(eventType, out var channelWithCts))
            {
                throw new ArgumentException($"Channel for type {typeof(T).Name} doesn't exists", nameof(T));
            }

            return channelWithCts;
        }

        private bool HasChannel<T>() => _channels.ContainsKey(typeof(T));

        #region IDisposable Support

        private bool disposedValue = false; // To detect redundant calls

        protected virtual void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    _internalCts.Cancel();
                    foreach (var channel in _channels.Values)
                    {
                        channel.Complete();
                        channel.Cts.Dispose();
                    }

                    _channels.Clear();
                    _internalCts.Dispose();
                }

                disposedValue = true;
            }
        }

        // This code added to correctly implement the disposable pattern.
        public void Dispose()
        {
            // Do not change this code. Put cleanup code in Dispose(bool disposing) above.
            Dispose(true);
        }

        #endregion IDisposable Support
    }
}
