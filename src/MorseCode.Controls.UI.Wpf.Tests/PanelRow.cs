using System.ComponentModel;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A row with a length that a test can change.
/// </summary>
/// <param name="id">The number of the row, which does not change when the row moves.</param>
/// <param name="length">The first length of the row.</param>
// ReSharper disable once InheritdocConsiderUsage - The summary of INotifyPropertyChanged does not say what this row has.
internal sealed class PanelRow(in int id, in double length) : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     Gets the number of the row.
    /// </summary>
    public int Id { get; } = id;

    /// <summary>
    ///     Gets or sets the length of the row in the direction of the list.
    /// </summary>
    public double Length
    {
        get;
        set
        {
            field = value;

            this.PropertyChanged?.Invoke(
                sender: this,
                e: new PropertyChangedEventArgs(propertyName: nameof(this.Length)));
        }
    } = length;
}
