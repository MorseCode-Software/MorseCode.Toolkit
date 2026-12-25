using System.Collections;
using System.Collections.Generic;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     A list that counts each read of an item by its position.
/// </summary>
/// <param name="items">The items.</param>
// ReSharper disable once InheritdocConsiderUsage - The summary of IReadOnlyList does not say what this list counts.
internal sealed class ReadCountingList(in IReadOnlyList<object?> items) : IReadOnlyList<object?>
{
    private readonly IReadOnlyList<object?> items = items;

    /// <summary>
    ///     Gets the number of reads.
    /// </summary>
    public int ItemReads { get; private set; }

    /// <inheritdoc />
    public int Count => this.items.Count;

    /// <inheritdoc />
    public object? this[int index]
    {
        get
        {
            this.ItemReads++;

            return this.items[index: index];
        }
    }

    /// <inheritdoc />
    public IEnumerator<object?> GetEnumerator() => this.items.GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
}
