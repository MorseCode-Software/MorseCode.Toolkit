using System;
using System.Collections.Generic;

namespace MorseCode.Controls.UI.Avalonia;

/// <summary>
///     The length of each position of a list in the direction of its panel. A position whose row the panel
///     measured has the length of that row. Each other position gets the estimate, which is the average
///     length of the measured rows. Each position starts at the sum of the lengths before it.
/// </summary>
/// <remarks>
///     <para>
///         A placeholder is not a row. Thus, a position that shows a placeholder keeps the estimate, and the
///         length of its row when the panel measured one. Then, a placeholder that is lower than the rows
///         does not make the list shorter. A row that comes moves the rows after it only by its difference
///         from the estimate.
///     </para>
///     <para>
///         The lengths are in blocks. A block has storage only after the panel measures a position in it.
///         A tree of the sums of the blocks gives the start of a position and the position at a distance.
///         The time for each grows with the logarithm of the count. Thus, a list of millions of positions
///         costs memory only for the positions that showed.
///     </para>
/// </remarks>
internal sealed class RowLengths
{
    private const int BlockLength = 256;

    // The sums of the tree and the sums one length at a time can be different in the last bits. A distance in this
    // tolerance of the start of a position is at that start.
    private const double Tolerance = 1e-6;

    // The blocks, and two Fenwick trees over them. One tree holds the sum of the measured lengths in each block. The
    // other holds the number of the measured positions in each block. The trees start at index 1.
    private double[]?[] blocks = [];
    private double[] sumTree = [0.0];
    private int[] countTree = [0];

    // The sum and the number of all measured rows. They give the estimate.
    private double measuredSum;
    private int measuredCount;

    // The sum and the number of the measured placeholders. A list with no measured row uses their average.
    private double placeholderSum;
    private int placeholderCount;

    // The estimate before the last reset. A list with no measured row and no measured placeholder uses it.
    private double lastEstimate;

    /// <summary>
    ///     Initializes a new instance of the <see cref="RowLengths" /> class with no position.
    /// </summary>
    /// <param name="firstEstimate">The estimate before the panel measures a position.</param>
    public RowLengths(double firstEstimate) => this.lastEstimate = firstEstimate;

    /// <summary>
    ///     Gets the number of positions.
    /// </summary>
    public int Count { get; private set; }

    /// <summary>
    ///     Gets the length of a position that has no measured row: the average length of the measured rows.
    ///     With no measured row, the average of the measured placeholders. With no row and no placeholder,
    ///     the last estimate.
    /// </summary>
    public double Estimate =>
        this.measuredCount > 0
            ? this.measuredSum / this.measuredCount
            : this.placeholderCount > 0
                ? this.placeholderSum / this.placeholderCount
                : this.lastEstimate;

    /// <summary>
    ///     Gets the sum of the lengths of all positions.
    /// </summary>
    public double Total => this.PositionOf(index: this.Count);

    /// <summary>
    ///     Gets a value that says if the position has the length of a measured row.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <returns>True when the panel measured the row of the position.</returns>
    public bool IsMeasured(int index) =>
        this.blocks[index / BlockLength] is { } block && !double.IsNaN(d: block[index % BlockLength]);

    /// <summary>
    ///     Gets the length of a position: the length of its measured row, or the estimate.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <returns>The length.</returns>
    public double LengthOf(int index) =>
        this.blocks[index / BlockLength] is { } block
        && block[index % BlockLength] is var length
        && !double.IsNaN(d: length)
            ? length
            : this.Estimate;

    /// <summary>
    ///     Sets the measured length of the row of a position.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <param name="length">The length.</param>
    public void Set(int index, double length)
    {
        int blockIndex = index / BlockLength;
        int slot = index % BlockLength;
        double[] block = this.blocks[blockIndex] ??= NewBlock();

        this.Clear(block: block, blockIndex: blockIndex, slot: slot);

        block[slot] = length;
        this.Add(blockIndex: blockIndex, sum: length, count: 1);
    }

    /// <summary>
    ///     Adds the measured length of a placeholder to the estimate of a list that has no measured row.
    /// </summary>
    /// <param name="length">The length.</param>
    public void SetPlaceholder(double length)
    {
        this.placeholderSum += length;
        this.placeholderCount++;
    }

    /// <summary>
    ///     Removes the measured length of a position. The position then gets the estimate.
    /// </summary>
    /// <param name="index">The position.</param>
    public void Forget(int index)
    {
        int blockIndex = index / BlockLength;

        if (this.blocks[blockIndex] is { } block)
        {
            this.Clear(block: block, blockIndex: blockIndex, slot: index % BlockLength);
        }
    }

    /// <summary>
    ///     Gets the start of a position: the sum of the lengths of the positions before it.
    /// </summary>
    /// <param name="index">The position, from 0 to <see cref="Count" />.</param>
    /// <returns>The start.</returns>
    public double PositionOf(int index)
    {
        int blockIndex = index / BlockLength;
        (double sum, int count) = this.Prefix(blocks: blockIndex);

        if (blockIndex < this.blocks.Length && this.blocks[blockIndex] is { } block)
        {
            for (int slot = 0; slot < index % BlockLength; slot++)
            {
                double length = block[slot];

                if (!double.IsNaN(d: length))
                {
                    sum += length;
                    count++;
                }
            }
        }

        return sum + (index - count) * this.Estimate;
    }

    /// <summary>
    ///     Finds the position that covers a distance from the start: the last position whose start is not
    ///     after the distance.
    /// </summary>
    /// <param name="distance">The distance from the start of the first position.</param>
    /// <returns>The position, or -1 when there is no position.</returns>
    public int IndexAt(double distance)
    {
        if (this.Count == 0)
        {
            return -1;
        }

        double estimate = this.Estimate;
        int whole = 0;
        double sum = 0.0;
        int count = 0;

        // A descent of the Fenwick trees finds the most full blocks that end at or before the distance.
        for (int step = HighestPowerOfTwo(value: this.blocks.Length); step > 0; step >>= 1)
        {
            int next = whole + step;

            if (next > this.blocks.Length)
            {
                continue;
            }

            double nextSum = sum + this.sumTree[next];
            int nextCount = count + this.countTree[next];
            int positions = StartOfBlock(blockIndex: next, most: this.Count);

            if (nextSum + (positions - nextCount) * estimate <= distance + Tolerance)
            {
                whole = next;
                sum = nextSum;
                count = nextCount;
            }
        }

        int index = StartOfBlock(blockIndex: whole, most: this.Count - 1);
        double start = sum + (index - count) * estimate;

        while (index < this.Count - 1)
        {
            double length = this.LengthOf(index: index);

            if (start + length > distance + Tolerance)
            {
                break;
            }

            start += length;
            index++;
        }

        return index;
    }

    /// <summary>
    ///     Gives the list a new count, and removes each measured length. The estimate stays.
    /// </summary>
    /// <param name="count">The new count.</param>
    public void Reset(int count)
    {
        this.lastEstimate = this.Estimate;
        this.placeholderSum = 0.0;
        this.placeholderCount = 0;
        this.Rebuild(count: count, measured: []);
    }

    /// <summary>
    ///     Adds positions with no measured length. The positions after them move up by the number added.
    /// </summary>
    /// <param name="index">The first new position.</param>
    /// <param name="count">The number of new positions.</param>
    public void Insert(int index, int count) =>
        this.Rebuild(
            count: this.Count + count,
            measured: this.Measured(move: position => position >= index ? position + count : position));

    /// <summary>
    ///     Removes positions. The positions after them move down by the number removed.
    /// </summary>
    /// <param name="index">The first removed position.</param>
    /// <param name="count">The number of removed positions.</param>
    public void Remove(int index, int count) =>
        this.Rebuild(
            count: this.Count - count,
            measured: this.Measured(
                move: position =>
                    position < index
                        ? position
                        : position >= index + count
                            ? position - count
                            : -1));

    private static double[] NewBlock()
    {
        double[] block = new double[BlockLength];
        Array.Fill(array: block, value: double.NaN);

        return block;
    }

    // The first position of a block, or the most position when that is less. The product can be more than
    // the largest int.
    private static int StartOfBlock(int blockIndex, int most) =>
        blockIndex <= most / BlockLength ? blockIndex * BlockLength : most;

    private static int HighestPowerOfTwo(int value)
    {
        int power = 1;

        while (power <= value / 2)
        {
            power <<= 1;
        }

        return value == 0 ? 0 : power;
    }

    // The measured lengths, at the positions that the function gives. A negative position drops a length.
    private List<(int Index, double Length)> Measured(Func<int, int> move)
    {
        List<(int Index, double Length)> measured = [];

        for (int blockIndex = 0; blockIndex < this.blocks.Length; blockIndex++)
        {
            if (this.blocks[blockIndex] is not { } block)
            {
                continue;
            }

            for (int slot = 0; slot < BlockLength; slot++)
            {
                if (double.IsNaN(d: block[slot]))
                {
                    continue;
                }

                int index = move(arg: blockIndex * BlockLength + slot);

                if (index >= 0)
                {
                    measured.Add(item: (index, block[slot]));
                }
            }
        }

        return measured;
    }

    private void Rebuild(int count, IEnumerable<(int Index, double Length)> measured)
    {
        // The sum of the count and a block length can be more than the largest int.
        int blockCount = count / BlockLength + (count % BlockLength > 0 ? 1 : 0);

        this.Count = count;
        this.blocks = new double[]?[blockCount];
        this.sumTree = new double[blockCount + 1];
        this.countTree = new int[blockCount + 1];
        this.measuredSum = 0.0;
        this.measuredCount = 0;

        foreach ((int index, double length) in measured)
        {
            if (index < count)
            {
                this.Set(index: index, length: length);
            }
        }
    }

    private void Clear(Span<double> block, int blockIndex, int slot)
    {
        double length = block[slot];

        if (double.IsNaN(d: length))
        {
            return;
        }

        block[slot] = double.NaN;
        this.Add(blockIndex: blockIndex, sum: -length, count: -1);
    }

    private void Add(int blockIndex, double sum, int count)
    {
        this.measuredSum += sum;
        this.measuredCount += count;

        for (int node = blockIndex + 1; node < this.sumTree.Length; node += node & -node)
        {
            this.sumTree[node] += sum;
            this.countTree[node] += count;
        }
    }

    // The sums over the first blocks.
    private (double Sum, int Count) Prefix(int blocks)
    {
        double sum = 0.0;
        int count = 0;

        for (int node = Math.Min(val1: blocks, val2: this.blocks.Length); node > 0; node -= node & -node)
        {
            sum += this.sumTree[node];
            count += this.countTree[node];
        }

        return (sum, count);
    }
}
