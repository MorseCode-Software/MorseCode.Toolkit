using System;
using System.Collections;
using System.Collections.Generic;
using Avalonia.Controls.Primitives;

namespace MorseCode.Controls.UI.Avalonia;

/// <summary>
///     The snap points of a <see cref="VirtualizingRowPanel" /> in the direction of its list. Each position has one
///     point: its start, its center, or its end, as the alignment tells.
/// </summary>
/// <remarks>
///     <para>
///         The list does not keep the points. It reads each point from the lengths when a caller asks for it. Thus,
///         a list of millions of positions costs no memory for each position, and the points follow each change of
///         the lengths.
///     </para>
///     <para>
///         The list is also an <see cref="IList{T}" />. The scroll presenter of Avalonia calls
///         <c>Enumerable.Last</c> on the points, which then reads only the last point. On only an
///         <see cref="IReadOnlyList{T}" />, it reads all the points.
///     </para>
/// </remarks>
/// <param name="lengths">The lengths of the positions of the panel.</param>
/// <param name="alignment">The part of each position that is its snap point.</param>
// ReSharper disable once InheritdocConsiderUsage - The summary of IReadOnlyList does not say where the points come from.
internal sealed class RowSnapPoints(in RowLengths lengths, in SnapPointsAlignment alignment)
    : IReadOnlyList<double>, IList<double>
{
    private readonly RowLengths lengths = lengths;
    private readonly SnapPointsAlignment alignment = alignment;

    // Each position has one point.
    /// <inheritdoc cref="IReadOnlyCollection{T}.Count" />
    public int Count => this.lengths.Count;

    /// <inheritdoc />
    bool ICollection<double>.IsReadOnly => true;

    // The point is a distance from the start of the list.
    /// <inheritdoc cref="IReadOnlyList{T}.this" />
    public double this[int index]
    {
        get
        {
            if (index < 0 || index >= this.Count)
            {
                throw new ArgumentOutOfRangeException(paramName: nameof(index));
            }

            // The end of a position is the start of the next. Thus, the points do not decrease.
            return this.alignment switch
            {
                SnapPointsAlignment.Near => this.lengths.PositionOf(index: index),
                SnapPointsAlignment.Center =>
                    (this.lengths.PositionOf(index: index) + this.lengths.PositionOf(index: index + 1)) / 2,
                SnapPointsAlignment.Far => this.lengths.PositionOf(index: index + 1),
                _ => throw new InvalidOperationException(message: "The alignment of the snap points is not known.")
            };
        }
    }

    /// <inheritdoc />
    double IList<double>.this[int index]
    {
        get => this[index: index];
        set => throw ReadOnly();
    }

    // The points do not decrease. Thus, a binary search finds the first point at the distance.
    /// <inheritdoc />
    public int IndexOf(double item)
    {
        int low = 0;
        int high = this.Count;

        while (low < high)
        {
            int middle = low + (high - low) / 2;

            if (this[index: middle] < item)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low < this.Count && this[index: low].Equals(obj: item) ? low : -1;
    }

    /// <inheritdoc />
    public bool Contains(double item) => this.IndexOf(item: item) >= 0;

    /// <inheritdoc />
    public void CopyTo(double[] array, int arrayIndex)
    {
        if (arrayIndex < 0 || array.Length - arrayIndex < this.Count)
        {
            throw new ArgumentException(message: "The array is too short for the points.", paramName: nameof(array));
        }

        for (int index = 0; index < this.Count; index++)
        {
            array[arrayIndex + index] = this[index: index];
        }
    }

    /// <inheritdoc />
    public IEnumerator<double> GetEnumerator()
    {
        for (int index = 0; index < this.Count; index++)
        {
            yield return this[index: index];
        }
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

    /// <inheritdoc />
    void ICollection<double>.Add(double item) => throw ReadOnly();

    /// <inheritdoc />
    void ICollection<double>.Clear() => throw ReadOnly();

    /// <inheritdoc />
    bool ICollection<double>.Remove(double item) => throw ReadOnly();

    /// <inheritdoc />
    void IList<double>.Insert(int index, double item) => throw ReadOnly();

    /// <inheritdoc />
    void IList<double>.RemoveAt(int index) => throw ReadOnly();

    private static NotSupportedException ReadOnly() =>
        new(message: "The snap points come from the lengths of the rows. A caller cannot change them.");
}
