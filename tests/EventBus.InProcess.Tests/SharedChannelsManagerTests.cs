using EventBus.InProcess.Internals;
using EventBus.InProcess.Internals.Channels;
using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Xunit;

namespace EventBus.InProcess.Tests
{
    public class SharedChannelsManagerTests
    {
        [Fact]
        public async Task DisposeChannel_CancelsItsWaitingWrites_WithoutStoppingOtherTypes()
        {
            using var manager = new SharedChannelsManager(new DefaultEventBusConfig { ChannelCapacity = 1 });
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var received = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = await manager.CreateAsync<string>(async _ =>
            {
                started.TrySetResult(true);
                await release.Task;
            }, CancellationToken.None);
            var second = await manager.CreateAsync<int>(value =>
            {
                received.TrySetResult(value);
                return default;
            }, CancellationToken.None);

            await first.WriteAsync("first", CancellationToken.None);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await second.WriteAsync(42, CancellationToken.None);
            var waiting = first.WriteAsync("waiting", CancellationToken.None).AsTask();
            Assert.False(waiting.IsCompleted);
            manager.DisposeChannel<string>();
            await Assert.ThrowsAsync<ChannelClosedException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(10)));
            await Assert.ThrowsAsync<ChannelClosedException>(() => first.WriteAsync("closed", CancellationToken.None).AsTask());

            release.TrySetResult(true);
            Assert.Equal(42, await received.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        }

        [Fact]
        public async Task DisposeChannel_DiscardsItsQueuedEvents_AfterReregistration()
        {
            using var manager = new SharedChannelsManager(new DefaultEventBusConfig());
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var oldDeliveries = 0;
            var blocker = await manager.CreateAsync<int>(async _ =>
            {
                started.TrySetResult(true);
                await release.Task;
            }, CancellationToken.None);
            var oldChannel = await manager.CreateAsync<string>(_ =>
            {
                Interlocked.Increment(ref oldDeliveries);
                return default;
            }, CancellationToken.None);
            await blocker.WriteAsync(1, CancellationToken.None);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await oldChannel.WriteAsync("old", CancellationToken.None);
            manager.DisposeChannel<string>();
            var newChannel = await manager.CreateAsync<string>(value =>
            {
                received.TrySetResult(value);
                return default;
            }, CancellationToken.None);
            await newChannel.WriteAsync("new", CancellationToken.None);

            release.TrySetResult(true);
            Assert.Equal("new", await received.Task.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal(0, oldDeliveries);
        }
    }
}
