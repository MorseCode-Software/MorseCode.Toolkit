using System.Collections.Generic;
using System.ComponentModel;
using SodaFlow.Functional;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A view model with a list and a selected item that is a
///     <see cref="Maybe{T}" />, as a view model on SodaFlow has. It records each
///     value that the view writes back.
/// </summary>
/// <param name="items">The list. An item that is not a string is a mistake that a test makes.</param>
/// <param name="selected">The first selected item.</param>
// ReSharper disable once InheritdocConsiderUsage - The summary of INotifyPropertyChanged does not say what this model records.
internal sealed class MaybeSelectionModel(in IReadOnlyList<object> items, in Maybe<string> selected)
    : INotifyPropertyChanged
{
    private Maybe<string> selected = selected;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     Gets the list.
    /// </summary>
    public IReadOnlyList<object> Items { get; } = items;

    /// <summary>
    ///     Gets or sets the selected item. Only the view calls the setter. A test
    ///     changes the value with <see cref="SetSelected" />.
    /// </summary>
    public Maybe<string> Selected
    {
        get => this.selected;
        set
        {
            this.Writes.Add(item: value);
            this.selected = value;
        }
    }

    /// <summary>
    ///     Gets each value that the view wrote back, in sequence.
    /// </summary>
    public List<Maybe<string>> Writes { get; } = [];

    /// <summary>
    ///     Gives the selected item a new value and announces it.
    /// </summary>
    /// <param name="value">The new value.</param>
    public void SetSelected(Maybe<string> value)
    {
        this.selected = value;

        this.PropertyChanged?.Invoke(
            sender: this,
            e: new PropertyChangedEventArgs(propertyName: nameof(this.Selected)));
    }
}
