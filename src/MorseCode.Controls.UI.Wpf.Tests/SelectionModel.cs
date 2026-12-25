using System.Collections.Generic;
using System.ComponentModel;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A view model with a list and a selected item. It records each value that
///     the view writes back.
/// </summary>
/// <param name="items">The first list.</param>
/// <param name="selected">The first selected item, or null for no item.</param>
// ReSharper disable once InheritdocConsiderUsage - The summary of INotifyPropertyChanged does not say what this model records.
internal sealed class SelectionModel(in IReadOnlyList<string> items, in string? selected) : INotifyPropertyChanged
{
    private string? selected = selected;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     Gets the list.
    /// </summary>
    public IReadOnlyList<string> Items { get; private set; } = items;

    /// <summary>
    ///     Gets or sets the selected item. Only the view calls the setter. A test
    ///     changes the value with <see cref="SetSelected" />.
    /// </summary>
    public string? Selected
    {
        get => this.selected;
        set
        {
            this.Writes.Add(item: value ?? "null");
            this.selected = value;
        }
    }

    /// <summary>
    ///     Gets each value that the view wrote back, in sequence. A null value shows
    ///     as "null".
    /// </summary>
    public List<string> Writes { get; } = [];

    /// <summary>
    ///     Gives the list a new value and announces it.
    /// </summary>
    /// <param name="value">The new list.</param>
    public void SetItems(params IReadOnlyList<string> value)
    {
        this.Items = value;
        this.PropertyChanged?.Invoke(sender: this, e: new PropertyChangedEventArgs(propertyName: nameof(this.Items)));
    }

    /// <summary>
    ///     Gives the selected item a new value and announces it.
    /// </summary>
    /// <param name="value">The new selected item, or null for no item.</param>
    public void SetSelected(string? value)
    {
        this.selected = value;

        this.PropertyChanged?.Invoke(
            sender: this,
            e: new PropertyChangedEventArgs(propertyName: nameof(this.Selected)));
    }

    /// <summary>
    ///     Gives the list and the selected item new values.
    /// </summary>
    /// <param name="items">The new list.</param>
    /// <param name="selected">The new selected item, or null for no item.</param>
    /// <param name="listFirst">True to announce the list before the selected item.</param>
    public void SetBoth(IReadOnlyList<string> items, string? selected, bool listFirst)
    {
        if (listFirst)
        {
            this.SetItems(value: items);
            this.SetSelected(value: selected);
        }
        else
        {
            this.SetSelected(value: selected);
            this.SetItems(value: items);
        }
    }
}
