using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A thread that runs a WPF dispatcher, as the thread of the user interface
///     does.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IDisposable does not say which thread this is.
internal sealed class DispatcherThread : IDisposable
{
    private readonly Thread thread;
    private readonly ConcurrentQueue<Exception> unhandled = new();

    /// <summary>
    ///     Starts the thread, and waits until its dispatcher is there.
    /// </summary>
    public DispatcherThread()
    {
        TaskCompletionSource<Dispatcher> started = new();

        this.thread = new Thread(
            start: () =>
            {
                Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

                dispatcher.UnhandledException += (_, args) =>
                {
                    this.unhandled.Enqueue(item: args.Exception);
                    args.Handled = true;
                };

                started.SetResult(result: dispatcher);
                Dispatcher.Run();
            }) { IsBackground = true };

        this.thread.SetApartmentState(state: ApartmentState.STA);
        this.thread.Start();
        this.Dispatcher = started.Task.GetAwaiter().GetResult();
    }

    /// <summary>
    ///     Gets the dispatcher of the thread.
    /// </summary>
    public Dispatcher Dispatcher { get; }

    /// <summary>
    ///     Gets each exception that a handler threw into the dispatcher.
    /// </summary>
    public IReadOnlyCollection<Exception> Unhandled => this.unhandled;

    /// <summary>
    ///     Waits until the dispatcher ran each action that is in its queue now.
    /// </summary>
    /// <returns>The task of the wait.</returns>
    public Task Settle() =>
        this.Dispatcher.InvokeAsync(callback: static () => { }, priority: DispatcherPriority.ApplicationIdle).Task;

    /// <inheritdoc />
    public void Dispose()
    {
        this.Dispatcher.InvokeShutdown();
        this.thread.Join();
    }
}
