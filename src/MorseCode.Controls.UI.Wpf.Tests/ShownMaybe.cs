using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SodaFlow.Functional;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A <see cref="MaybeSelectionView" /> with its model, on a thread of its own.
///     It needs no window, because a binding runs without one.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IDisposable does not say what this closes.
internal sealed class ShownMaybe : IDisposable
{
    // WPF reads the markup of each view from one package in memory, and two threads cannot read from it at the same
    // time. An application has one thread for its views, but each test here has its own.
    // ReSharper disable once ChangeFieldTypeToSystemThreadingLock - The project also targets .NET 4.7.2 and .NET 8, which do not have System.Threading.Lock.
    private static readonly object MarkupLock = new();

    private readonly DispatcherThread thread = new();
    private readonly MaybeSelectionView view;

    /// <summary>
    ///     Makes the view and its model.
    /// </summary>
    /// <param name="items">The list of the model.</param>
    /// <param name="selected">The first selected item of the model.</param>
    public ShownMaybe(IReadOnlyList<object> items, Maybe<string> selected)
    {
        this.Model = new MaybeSelectionModel(items: items, selected: selected);

        lock (MarkupLock)
        {
            this.view = this.thread.Dispatcher.Invoke(callback: () => new MaybeSelectionView(model: this.Model));
        }
    }

    /// <summary>
    ///     Gets the model.
    /// </summary>
    public MaybeSelectionModel Model { get; }

    /// <summary>
    ///     Makes a change on the thread of the view, and waits until the bindings are done.
    /// </summary>
    /// <param name="change">The change, which gets the view and the model.</param>
    /// <returns>The task of the change.</returns>
    public async Task Change(Action<MaybeSelectionView, MaybeSelectionModel> change)
    {
        await this.thread.Settle();
        await this.thread.Dispatcher.InvokeAsync(callback: () => change(arg1: this.view, arg2: this.Model));
        await this.thread.Settle();
    }

    /// <summary>
    ///     Reads from the view after the bindings are done.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="read">Reads from the view.</param>
    /// <returns>The result.</returns>
    public async Task<T> Read<T>(Func<MaybeSelectionView, T> read)
    {
        await this.thread.Settle();

        return await this.thread.Dispatcher.InvokeAsync(callback: () => read(arg: this.view));
    }

    /// <summary>
    ///     Gets a value that says if a binding of an element shows an error.
    /// </summary>
    /// <param name="element">Gets the element from the view.</param>
    /// <returns>True when a binding of the element shows an error.</returns>
    public Task<bool> HasError(Func<MaybeSelectionView, DependencyObject> element) =>
        this.Read(read: shownView => Validation.GetHasError(element: element(arg: shownView)));

    /// <inheritdoc />
    public void Dispose() => this.thread.Dispose();
}
