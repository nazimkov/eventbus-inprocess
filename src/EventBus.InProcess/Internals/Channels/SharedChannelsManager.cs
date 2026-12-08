using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace EventBus.InProcess.Internals.Channels
{
    internal sealed class SharedChannelsManager : IChanneslManager
    {
        private readonly object _gate = new object();
        private readonly Dictionary<Type, (object Channel, CancellationTokenSource Cts)> _channels =
            new Dictionary<Type, (object, CancellationTokenSource)>();
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly Channel<Func<ValueTask>> _channel;
        private bool _disposed;

        public SharedChannelsManager(IEventBusConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            _channel = config.ChannelCapacity.HasValue
                ? Channel.CreateBounded<Func<ValueTask>>(new BoundedChannelOptions(config.ChannelCapacity.Value)
                {
                    FullMode = config.ChannelFullMode,
                    AllowSynchronousContinuations = config.AllowSynchronousContinuations,
                    SingleReader = true
                })
                : Channel.CreateUnbounded<Func<ValueTask>>(new UnboundedChannelOptions
                {
                    AllowSynchronousContinuations = config.AllowSynchronousContinuations,
                    SingleReader = true
                });

            var token = _cts.Token;
            _ = Task.Run(() => ProcessAsync(token));
        }

        public Task<IChannel<T>> CreateAsync<T>(Func<T, ValueTask> receiver, CancellationToken cancellationToken)
        {
            if (receiver == null)
            {
                throw new ArgumentNullException(nameof(receiver));
            }

            lock (_gate)
            {
                ThrowIfDisposed();
                if (_channels.TryGetValue(typeof(T), out var existing))
                {
                    return Task.FromResult((IChannel<T>)existing.Channel);
                }

                var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _cts.Token);
                var channel = new SharedChannel<T>(_channel.Writer, receiver, cts.Token);
                _channels.Add(typeof(T), (channel, cts));
                return Task.FromResult<IChannel<T>>(channel);
            }
        }

        public IChannel<T> Get<T>()
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                return (IChannel<T>)GetRegistration<T>().Channel;
            }
        }

        public void DisposeChannel<T>()
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                var registration = GetRegistration<T>();
                _channels.Remove(typeof(T));
                registration.Cts.Cancel();
                registration.Cts.Dispose();
            }
        }

        private (object Channel, CancellationTokenSource Cts) GetRegistration<T>()
        {
            if (!_channels.TryGetValue(typeof(T), out var registration))
            {
                throw new ArgumentException($"Channel for type {typeof(T).Name} doesn't exists", nameof(T));
            }

            return registration;
        }

        private async Task ProcessAsync(CancellationToken token)
        {
            try
            {
                while (await _channel.Reader.WaitToReadAsync(token).ConfigureAwait(false))
                {
                    while (!token.IsCancellationRequested && _channel.Reader.TryRead(out var work))
                    {
                        await work().ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            finally
            {
                _channel.Writer.TryComplete();
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _cts.Cancel();
                _channel.Writer.TryComplete();
                foreach (var registration in _channels.Values)
                {
                    registration.Cts.Dispose();
                }

                _channels.Clear();
                _cts.Dispose();
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(SharedChannelsManager));
            }
        }

        private sealed class SharedChannel<T> : IChannel<T>
        {
            private readonly ChannelWriter<Func<ValueTask>> _writer;
            private readonly Func<T, ValueTask> _receiver;
            private readonly CancellationToken _token;

            public SharedChannel(ChannelWriter<Func<ValueTask>> writer, Func<T, ValueTask> receiver, CancellationToken token)
            {
                _writer = writer;
                _receiver = receiver;
                _token = token;
            }

            public async ValueTask WriteAsync(T @event, CancellationToken cancellationToken)
            {
                if (@event == null)
                {
                    throw new ArgumentNullException(nameof(@event));
                }

                if (_token.IsCancellationRequested)
                {
                    throw new ChannelClosedException();
                }

                using (var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_token, cancellationToken))
                {
                    try
                    {
                        await _writer.WriteAsync(() => _token.IsCancellationRequested ? default : _receiver(@event),
                            linkedCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (_token.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                    {
                        throw new ChannelClosedException();
                    }
                }
            }

            public ValueTask ReadUntilCancelledAsync(Func<T, ValueTask> receiver, CancellationToken cancellationToken)
            {
                throw new NotSupportedException("The shared channel is read by its manager.");
            }
        }
    }
}
