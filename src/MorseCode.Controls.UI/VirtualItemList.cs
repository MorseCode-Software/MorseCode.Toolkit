using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using MorseCode.Controls.ViewModels;

namespace MorseCode.Controls.UI;

/// <summary>
///     The list that a virtualizing control gives to its UI framework. It
///     has one position for each item of the whole list. A position that the rows
///     cover holds one of the rows. Each other position holds a
///     <see cref="RowPlaceholder" />.
/// </summary>
/// <remarks>
///     <para>
///         This list builds nothing and keeps nothing but the rows. Thus, a list of a
///         million positions costs no more than the rows.
///     </para>
///     <para>
///         An update raises an event only for a change of the length. For an event at
///         a position, the framework builds the container of the position again. The control
///         shows a changed item in the container that the position has.
///     </para>
/// </remarks>
/// <param name="hasEventForEachPosition">
///     True for a framework that refuses an event for more than one position. A change of
///     the length then raises one event for each position, and a listener sees the length
///     that goes with the event. False for one event for the whole change.
/// </param>
// ReSharper disable once InheritdocConsiderUsage - The summary of IList does not say what this list holds.
internal sealed class VirtualItemList(in bool hasEventForEachPosition) : IList, IReadOnlyList<object?>, INotifyCollectionChanged
{
    // A change of the length by more positions than this is a reset. A reset also clears the containers,
    // thus the limit is well above any usual change.
    private const int ResetThreshold = 512;

    private readonly bool hasEventForEachPosition = hasEventForEachPosition;

    private VirtualRows rows = VirtualRows.Empty;

    /// <inheritdoc />
    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <inheritdoc cref="IReadOnlyCollection{T}.Count" />
    public int Count { get; private set; }

    /// <inheritdoc />
    public bool IsReadOnly => true;

    /// <inheritdoc />
    public bool IsFixedSize => false;

    /// <inheritdoc />
    public bool IsSynchronized => false;

    /// <inheritdoc />
    public object SyncRoot => this;

    /// <inheritdoc cref="IList.this[int]" />
    public object? this[int index]
    {
        get
        {
            if (index < 0 || index >= this.Count)
            {
                throw new ArgumentOutOfRangeException(paramName: nameof(index));
            }

            return ItemAt(rows: this.rows, index: index);
        }
        set => throw new NotSupportedException();
    }

    /// <summary>
    ///     Changes the length of the list and the rows, and tells the listeners how
    ///     the length changed.
    /// </summary>
    /// <param name="newRows">
    ///     The rows, with the number of positions in the whole list. A negative number counts as zero.
    /// </param>
    /// <param name="positions">
    ///     Gives the positions to compare. The list calls it after the event for the length,
    ///     because that event can change which positions have a container.
    /// </param>
    /// <returns>
    ///     Those of the positions that were in the list before and that hold a different item
    ///     now. The list raises no event for them. After a reset there are none, because
    ///     the framework then builds each container again.
    /// </returns>
    public IEnumerable<ItemChange> Update(VirtualRows newRows, Func<IEnumerable<int>> positions)
    {
        int newCount = Math.Max(val1: 0, val2: newRows.TotalCount);
        int oldCount = this.Count;
        VirtualRows oldRows = this.rows;

        this.rows = newRows;

        // The events for a long run of added or removed positions would hold one item for each of them.
        // That costs memory in proportion to the change, thus a large change is a reset.
        if (Math.Abs(value: newCount - oldCount) > ResetThreshold)
        {
            this.Count = newCount;

            this.Raise(args: new NotifyCollectionChangedEventArgs(action: NotifyCollectionChangedAction.Reset));

            return [];
        }

        // The events for added positions name the items of the new rows, and the events for removed positions name the
        // items of the old rows. A listener that reads the list while it handles an event sees the new rows.
        int step = this.hasEventForEachPosition ? 1 : Math.Abs(value: newCount - oldCount);

        while (this.Count < newCount)
        {
            this.Add(count: step);
        }

        while (this.Count > newCount)
        {
            this.Remove(count: step, oldRows: oldRows);
        }

        // The rows can be a list of any length. A comparison of all of them runs on the UI thread at each edit.
        int shared = Math.Min(val1: oldCount, val2: newCount);

        return positions()
            .Where(predicate: index => index >= 0 && index < shared)
            .Select(
                selector: index =>
                    new ItemChange(
                        Index: index,
                        Before: ItemAt(rows: oldRows, index: index),
                        After: ItemAt(rows: newRows, index: index)))
            .Where(predicate: static change => !ReferenceEquals(objA: change.Before, objB: change.After));
    }

    /// <summary>
    ///     Tells the listeners that the item of a position changed. The framework then builds the
    ///     container of the position again.
    /// </summary>
    /// <param name="change">A change that <see cref="Update" /> gave.</param>
    public void Replace(ItemChange change) =>
        this.Raise(
            args: new NotifyCollectionChangedEventArgs(
                action: NotifyCollectionChangedAction.Replace,
                newItem: change.After,
                oldItem: change.Before,
                index: change.Index));

    /// <inheritdoc />
    public IEnumerator GetEnumerator() => this.Enumerate().GetEnumerator();

    /// <inheritdoc />
    IEnumerator<object?> IEnumerable<object?>.GetEnumerator() => this.Enumerate().GetEnumerator();

    /// <inheritdoc />
    public bool Contains(object? value) => this.IndexOf(value: value) >= 0;

    /// <inheritdoc />
    /// <remarks>
    ///     A placeholder has no index of its own, because it stands for many positions.
    /// </remarks>
    public int IndexOf(object? value)
    {
        if (value is null or RowPlaceholder)
        {
            return -1;
        }

        for (int i = 0; i < this.rows.Items.Count; i++)
        {
            int index = this.rows.Offset + i;

            if (index < this.Count && Equals(objA: this.rows.Items[index: i], objB: value))
            {
                return index;
            }
        }

        return -1;
    }

    /// <inheritdoc />
    public void CopyTo(Array array, int index)
    {
        foreach (object? item in this.Enumerate())
        {
            array.SetValue(value: item, index: index++);
        }
    }

    /// <inheritdoc />
    int IList.Add(object? value) => throw new NotSupportedException();

    /// <inheritdoc />
    void IList.Clear() => throw new NotSupportedException();

    /// <inheritdoc />
    void IList.Insert(int index, object? value) => throw new NotSupportedException();

    /// <inheritdoc />
    void IList.Remove(object? value) => throw new NotSupportedException();

    /// <inheritdoc />
    void IList.RemoveAt(int index) => throw new NotSupportedException();

    // The caller makes sure that the index is inside the list.
    private static object? ItemAt(VirtualRows rows, int index)
    {
        int inRows = index - rows.Offset;

        return inRows >= 0 && inRows < rows.Items.Count ? rows.Items[index: inRows] : RowPlaceholder.Instance;
    }

    private IEnumerable<object?> Enumerate()
    {
        for (int index = 0; index < this.Count; index++)
        {
            yield return ItemAt(rows: this.rows, index: index);
        }
    }

    private static List<object?> ItemsAt(VirtualRows rows, int start, int count) =>
        [.. Enumerable.Range(start: start, count: count).Select(selector: index => ItemAt(rows: rows, index: index))];

    private void Add(int count)
    {
        int start = this.Count;
        this.Count = start + count;

        this.Raise(
            args: new NotifyCollectionChangedEventArgs(
                action: NotifyCollectionChangedAction.Add,
                changedItems: ItemsAt(rows: this.rows, start: start, count: count),
                startingIndex: start));
    }

    private void Remove(int count, VirtualRows oldRows)
    {
        int start = this.Count - count;
        this.Count = start;

        this.Raise(
            args: new NotifyCollectionChangedEventArgs(
                action: NotifyCollectionChangedAction.Remove,
                changedItems: ItemsAt(rows: oldRows, start: start, count: count),
                startingIndex: start));
    }

    private void Raise(NotifyCollectionChangedEventArgs args) => this.CollectionChanged?.Invoke(sender: this, e: args);
}
