using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A combo box that binds to a <see cref="SelectionModel" />, on a thread of its
///     own. It needs no window, because a binding runs without one.
/// </summary>
/// <typeparam name="TBox">The type of the combo box.</typeparam>
// ReSharper disable once InheritdocConsiderUsage - The summary of IDisposable does not say what this closes.
internal sealed class ShownComboBox<TBox> : IDisposable
    where TBox : System.Windows.Controls.ComboBox, new()
{
    private readonly DispatcherThread thread = new();
    private readonly TBox box;

    /// <summary>
    ///     Makes the combo box, and gives it its bindings.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="bind">Gives the combo box its bindings. It does nothing for one that has them in markup.</param>
    public ShownComboBox(SelectionModel model, Action<TBox> bind)
    {
        this.Model = model;

        this.box =
            this.thread.Dispatcher.Invoke(
                callback: () =>
                {
                    TBox made = Markup.Load(make: static () => new TBox());
                    made.DataContext = model;
                    bind(obj: made);

                    return made;
                });

        this.thread.Settle().GetAwaiter().GetResult();
    }

    /// <summary>
    ///     Makes the combo box, and binds its list and one property of its
    ///     selection.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="selection">The property that the selected item of the model binds to.</param>
    // ReSharper disable once InheritdocConsiderUsage - The other constructor does not say which properties this one binds.
    public ShownComboBox(SelectionModel model, DependencyProperty selection)
        : this(
            model: model,
            bind: box =>
            {
                box.SetBinding(
                    dp: ItemsControl.ItemsSourceProperty,
                    binding: new Binding(path: nameof(SelectionModel.Items)));

                box.SetBinding(dp: selection, binding: new Binding(path: nameof(SelectionModel.Selected)));
            })
    {
    }

    /// <summary>
    ///     Makes the combo box, and binds its list and its selected item.
    /// </summary>
    /// <param name="model">The model.</param>
    // ReSharper disable once InheritdocConsiderUsage - The other constructor does not say which properties this one binds.
    public ShownComboBox(SelectionModel model)
        : this(model: model, selection: Selector.SelectedItemProperty)
    {
    }

    /// <summary>
    ///     Gets the model.
    /// </summary>
    public SelectionModel Model { get; }

    /// <summary>
    ///     Runs an action in one item of the dispatcher, and waits until the control applied the changes.
    /// </summary>
    /// <remarks>
    ///     SodaFlow's SynchronizationContextBindingScheduler gives the changes of one
    ///     transaction in one item too.
    /// </remarks>
    /// <param name="action">The action, which gets the combo box and the model.</param>
    /// <returns>The task of the action.</returns>
    public async Task Turn(Action<TBox, SelectionModel> action)
    {
        await this.thread.Dispatcher.InvokeAsync(callback: () => action(arg1: this.box, arg2: this.Model));
        await this.thread.Settle();
    }

    /// <summary>
    ///     Records each change of the selection from now on, as the items that left
    ///     and the items that came.
    /// </summary>
    /// <returns>The list of the changes, which grows with each change.</returns>
    public async Task<IReadOnlyList<string>> RecordSelectionChanges()
    {
        List<string> changes = [];

        await this.Turn(
            action: (shownBox, _) =>
                shownBox.SelectionChanged += (_, args) =>
                    changes.Add(item: $"-{Text(items: args.RemovedItems)} +{Text(items: args.AddedItems)}"));

        return changes;

        static string Text(IList items) => items.Count == 0 ? string.Empty : $"{items[index: 0]}";
    }

    /// <summary>
    ///     Reads from the combo box.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="read">Reads from the combo box.</param>
    /// <returns>The result.</returns>
    public async Task<T> Read<T>(Func<TBox, T> read) =>
        await this.thread.Dispatcher.InvokeAsync(callback: () => read(arg: this.box));

    /// <inheritdoc />
    public void Dispose() => this.thread.Dispose();
}
