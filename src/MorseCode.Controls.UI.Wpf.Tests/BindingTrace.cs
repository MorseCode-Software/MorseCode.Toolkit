using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Collects the errors in the data binding trace of WPF until its disposal.
///     The trace is one object for the process. Thus, a test that uses this class
///     looks for its own message, and does not run beside another such test.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IDisposable does not say what this collects.
internal sealed class BindingTrace : IDisposable
{
    /// <summary>
    ///     The key that keeps two tests that use this class from running together.
    /// </summary>
    public const string Key = nameof(BindingTrace);

    private readonly Collector collector = new();
    private readonly SourceLevels levelBefore;

    /// <summary>
    ///     Starts to collect.
    /// </summary>
    public BindingTrace()
    {
        TraceSource source = PresentationTraceSources.DataBindingSource;

        // The trace is off in a process with no debugger.
        this.levelBefore = source.Switch.Level;
        source.Switch.Level = SourceLevels.Error;
        source.Listeners.Add(listener: this.collector);
    }

    /// <summary>
    ///     Gets the messages.
    /// </summary>
    public IReadOnlyCollection<string> Messages => this.collector.Messages;

    /// <summary>
    ///     Makes the trace before the first test.
    /// </summary>
    // WPF makes the trace at the first read, with no lock. When two tests read it first at the same time, each can
    // get a trace of its own, and WPF keeps only one of them. A listener on the other one gets no message.
    [Before(hookType: HookType.TestSession)]
    public static void Start() => _ = PresentationTraceSources.DataBindingSource;

    /// <inheritdoc />
    public void Dispose()
    {
        TraceSource source = PresentationTraceSources.DataBindingSource;

        source.Listeners.Remove(listener: this.collector);
        source.Switch.Level = this.levelBefore;
        this.collector.Dispose();
    }

    private sealed class Collector : TraceListener
    {
        private readonly ConcurrentQueue<string> messages = new();

        public IReadOnlyCollection<string> Messages => this.messages;

        public override void Write(string? message)
        {
            // This is only the text before a message: the name of the source and the type of the event.
        }

        public override void WriteLine(string? message) => this.messages.Enqueue(item: message ?? string.Empty);
    }
}
