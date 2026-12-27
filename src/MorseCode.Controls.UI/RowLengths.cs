using System;
using System.Collections.Generic;
using System.Linq;

namespace MorseCode.Controls.UI;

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
///         The lengths are in blocks. Only a block that holds a measured row has storage. The measured blocks
///         are in the order of their positions, with a tree of their sums. A run of positions between two
///         measured blocks gets the estimate by multiplication. Thus, the memory grows with the measured
///         blocks, and not with the count. The time for the start of a position, and for the position at a
///         distance, grows with the logarithm of the number of measured blocks. A new measured block builds
///         the tree again, in a time that grows with the number of measured blocks.
///     </para>
/// </remarks>
internal sealed class RowLengths
{
    private const int BlockLength = 256;

    // The sums of the tree and the sums one length at a time can be different in the last bits. A distance in this
    // tolerance of the start of a position is at that start.
    private const double Tolerance = 1e-6;

    // The measured blocks, in the order of their positions. Each list has one item for each measured block. The items
    // of one block are at the same index in each list. A slot of a block that has no measured length holds NaN.
    private readonly List<int> blockIndexes = [];
    private readonly List<double[]> blocks = [];
    private readonly List<double> blockSums = [];
    private readonly List<int> blockCounts = [];

    // Two Fenwick trees over the measured blocks. One holds the sums of the measured lengths, and the other holds the
    // numbers of the measured positions. The trees start at index 1. An array can be longer than the trees.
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

    // The estimate that stays as it is while the panel holds it.
    private double? heldEstimate;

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
    ///     the last estimate. A row that the panel measures does not change it between
    ///     <see cref="HoldEstimate" /> and <see cref="ReleaseEstimate" />.
    /// </summary>
    public double Estimate => this.heldEstimate ?? this.Average;

    private double Average =>
        this.measuredCount > 0
            ? this.measuredSum / this.measuredCount
            : this.placeholderCount > 0
                ? this.placeholderSum / this.placeholderCount
                : this.lastEstimate;

    /// <summary>
    ///     Keeps the estimate as it is now. The rows that the panel measures then do not move the positions
    ///     that have no measured row.
    /// </summary>
    public void HoldEstimate() => this.heldEstimate ??= this.Average;

    /// <summary>
    ///     Makes the estimate the average length again.
    /// </summary>
    /// <returns>True when the estimate was held.</returns>
    public bool ReleaseEstimate()
    {
        bool wasHeld = this.heldEstimate.HasValue;

        this.heldEstimate = null;

        return wasHeld;
    }

    /// <summary>
    ///     Gets the sum of the lengths of all positions.
    /// </summary>
    public double Total => this.PositionOf(index: this.Count);

    /// <summary>
    ///     Gets a value that says if the position has the length of a measured row.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <returns>True when the panel measured the row of the position.</returns>
    public bool IsMeasured(int index) => !double.IsNaN(d: this.MeasuredLengthOf(index: index));

    /// <summary>
    ///     Gets the length of a position: the length of its measured row, or the estimate.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <returns>The length.</returns>
    public double LengthOf(int index) =>
        this.MeasuredLengthOf(index: index) is var length && !double.IsNaN(d: length) ? length : this.Estimate;

    /// <summary>
    ///     Sets the measured length of the row of a position.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <param name="length">The length.</param>
    public void Set(int index, double length)
    {
        int blockIndex = index / BlockLength;
        int slot = index % BlockLength;
        int rank = this.blockIndexes.BinarySearch(item: blockIndex);

        if (rank < 0)
        {
            rank = ~rank;
            this.blockIndexes.Insert(index: rank, item: blockIndex);
            this.blocks.Insert(index: rank, item: NewBlock());
            this.blockSums.Insert(index: rank, item: 0.0);
            this.blockCounts.Insert(index: rank, item: 0);
            this.BuildTrees();
        }

        this.Clear(rank: rank, slot: slot);

        this.blocks[index: rank][slot] = length;
        this.Add(rank: rank, sum: length, count: 1);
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
        int rank = this.blockIndexes.BinarySearch(item: index / BlockLength);

        if (rank >= 0)
        {
            this.Clear(rank: rank, slot: index % BlockLength);
        }
    }

    /// <summary>
    ///     Gets the start of a position: the sum of the lengths of the positions before it.
    /// </summary>
    /// <param name="index">The position, from 0 to <see cref="Count" />.</param>
    /// <returns>The start.</returns>
    public double PositionOf(int index)
    {
        int rank = this.blockIndexes.BinarySearch(item: index / BlockLength);
        (double sum, int count) = this.Prefix(ranks: rank >= 0 ? rank : ~rank);

        if (rank >= 0)
        {
            double[] block = this.blocks[index: rank];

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
        double most = distance + Tolerance;
        int measuredBlocks = this.blockIndexes.Count;
        int whole = 0;
        double sum = 0.0;
        int count = 0;

        // A descent of the Fenwick trees finds the most measured blocks that end at or before the distance.
        for (int step = HighestPowerOfTwo(value: measuredBlocks); step > 0; step >>= 1)
        {
            int next = whole + step;

            if (next > measuredBlocks)
            {
                continue;
            }

            double nextSum = sum + this.sumTree[next];
            int nextCount = count + this.countTree[next];

            if (nextSum + (this.EndOfBlocks(ranks: next) - nextCount) * estimate <= most)
            {
                whole = next;
                sum = nextSum;
                count = nextCount;
            }
        }

        // The positions from the end of those blocks to the next measured block all have the estimate.
        int index = this.EndOfBlocks(ranks: whole);
        double start = sum + (index - count) * estimate;

        int run =
            (whole < measuredBlocks
                ? StartOfBlock(blockIndex: this.blockIndexes[index: whole], most: this.Count)
                : this.Count)
            - index;

        int starts = StartsInRun(distance: most - start, estimate: estimate, run: run);

        if (starts >= 0)
        {
            return Math.Max(val1: index + starts - 1, val2: 0);
        }

        index += run;
        start += run * estimate;

        if (index >= this.Count)
        {
            return this.Count - 1;
        }

        while (index < this.Count - 1)
        {
            double length = this.LengthOf(index: index);

            if (start + length > most)
            {
                break;
            }

            start += length;
            index++;
        }

        return index;
    }

    /// <summary>
    ///     Finds the first position that shows on a screen that starts at a distance. When rows with no length
    ///     start at the distance, it is the first of them. Otherwise, it is the position that covers the
    ///     distance.
    /// </summary>
    /// <param name="distance">The distance from the start of the first position.</param>
    /// <returns>The position, or -1 when there is no position.</returns>
    public int FirstIndexAt(double distance)
    {
        int last = this.IndexAt(distance: distance);
        double least = distance - Tolerance;

        if (last <= 0 || this.PositionOf(index: last) < least)
        {
            return last;
        }

        int first = 0;

        // The starts are in order. Thus, a binary search finds the first position that starts at the distance.
        while (first < last)
        {
            int middle = first + (last - first) / 2;

            if (this.PositionOf(index: middle) < least)
            {
                first = middle + 1;
            }
            else
            {
                last = middle;
            }
        }

        return first;
    }

    /// <summary>
    ///     Gives the list a new count, and removes each measured length. The estimate stays.
    /// </summary>
    /// <param name="count">The new count.</param>
    public void Reset(int count)
    {
        this.lastEstimate = this.Average;
        this.heldEstimate = null;
        this.placeholderSum = 0.0;
        this.placeholderCount = 0;
        this.Rebuild(count: count, measured: []);
    }

    /// <summary>
    ///     Adds positions with no measured length. The positions after them move up by the number added.
    /// </summary>
    /// <param name="index">The first new position.</param>
    /// <param name="count">The number of new positions.</param>
    public void Insert(int index, int count)
    {
        // A list that a user follows at its end gets each new row here, and each row before it has a measured length.
        // No measured length moves then.
        if (index > this.LastMeasured())
        {
            this.Count += count;

            return;
        }

        this.Rebuild(
            count: this.Count + count,
            measured: this.Measured(move: position => position >= index ? position + count : position));
    }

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

    private static double[] NewBlock() => [.. Enumerable.Repeat(element: double.NaN, count: BlockLength)];

    // The first position of a block, or the most position when that is less. The product can be more than
    // the largest int.
    private static int StartOfBlock(int blockIndex, int most) =>
        blockIndex <= most / BlockLength ? blockIndex * BlockLength : most;

    // Each position of a run is as long as the estimate. The result is the number of positions of the run that start
    // at or before the distance from the start of the run. It is -1 when the position after the run also starts there.
    private static int StartsInRun(double distance, double estimate, int run)
    {
        if (distance < 0.0)
        {
            return 0;
        }

        if (estimate <= 0.0)
        {
            return -1;
        }

        double starts = Math.Floor(d: distance / estimate) + 1;

        return starts > run ? -1 : Convert.ToInt32(value: starts);
    }

    private static int HighestPowerOfTwo(int value)
    {
        int power = 1;

        while (power <= value / 2)
        {
            power <<= 1;
        }

        return value == 0 ? 0 : power;
    }

    // The position after the first measured blocks, in the order of their positions.
    private int EndOfBlocks(int ranks) =>
        ranks == 0 ? 0 : StartOfBlock(blockIndex: this.blockIndexes[index: ranks - 1] + 1, most: this.Count);

    // The measured length of a position, or NaN.
    private double MeasuredLengthOf(int index)
    {
        int rank = this.blockIndexes.BinarySearch(item: index / BlockLength);

        return rank >= 0 ? this.blocks[index: rank][index % BlockLength] : double.NaN;
    }

    // The last position that has a measured length, or -1.
    private int LastMeasured()
    {
        for (int rank = this.blocks.Count - 1; rank >= 0; rank--)
        {
            int slot =
                Array.FindLastIndex(
                    array: this.blocks[index: rank],
                    match: static length => !double.IsNaN(d: length));

            if (slot >= 0)
            {
                return this.blockIndexes[index: rank] * BlockLength + slot;
            }
        }

        return -1;
    }

    // The measured lengths, at the positions that the function gives. A negative position drops a length.
    private List<(int Index, double Length)> Measured(Func<int, int> move)
    {
        List<(int Index, double Length)> measured = [];

        for (int rank = 0; rank < this.blocks.Count; rank++)
        {
            double[] block = this.blocks[index: rank];

            for (int slot = 0; slot < BlockLength; slot++)
            {
                if (double.IsNaN(d: block[slot]))
                {
                    continue;
                }

                int index = move(arg: this.blockIndexes[index: rank] * BlockLength + slot);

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
        this.Count = count;
        this.blockIndexes.Clear();
        this.blocks.Clear();
        this.blockSums.Clear();
        this.blockCounts.Clear();
        this.measuredSum = 0.0;
        this.measuredCount = 0;

        // The lengths come in the order of their positions. Thus, each new block goes at the end, and the trees are
        // built one time.
        foreach ((int index, double length) in measured)
        {
            if (index >= count)
            {
                continue;
            }

            int blockIndex = index / BlockLength;
            int last = this.blockIndexes.Count - 1;

            if (last < 0 || this.blockIndexes[index: last] < blockIndex)
            {
                this.blockIndexes.Add(item: blockIndex);
                this.blocks.Add(item: NewBlock());
                this.blockSums.Add(item: 0.0);
                this.blockCounts.Add(item: 0);
                last++;
            }

            this.blocks[index: last][index % BlockLength] = length;
            this.blockSums[index: last] += length;
            this.blockCounts[index: last]++;
            this.measuredSum += length;
            this.measuredCount++;
        }

        this.BuildTrees();
    }

    // Builds the two trees from the sums and the numbers of the blocks, in a time that grows with the number of
    // blocks.
    private void BuildTrees()
    {
        int measuredBlocks = this.blockIndexes.Count;

        if (this.sumTree.Length <= measuredBlocks)
        {
            int length = Math.Max(val1: measuredBlocks + 1, val2: 2 * this.sumTree.Length);
            this.sumTree = new double[length];
            this.countTree = new int[length];
        }
        else
        {
            Array.Clear(array: this.sumTree, index: 0, length: measuredBlocks + 1);
            Array.Clear(array: this.countTree, index: 0, length: measuredBlocks + 1);
        }

        for (int node = 1; node <= measuredBlocks; node++)
        {
            this.sumTree[node] += this.blockSums[index: node - 1];
            this.countTree[node] += this.blockCounts[index: node - 1];

            int parent = node + (node & -node);

            if (parent <= measuredBlocks)
            {
                this.sumTree[parent] += this.sumTree[node];
                this.countTree[parent] += this.countTree[node];
            }
        }
    }

    private void Clear(int rank, int slot)
    {
        double[] block = this.blocks[index: rank];
        double length = block[slot];

        if (double.IsNaN(d: length))
        {
            return;
        }

        block[slot] = double.NaN;
        this.Add(rank: rank, sum: -length, count: -1);
    }

    private void Add(int rank, double sum, int count)
    {
        this.measuredSum += sum;
        this.measuredCount += count;
        this.blockSums[index: rank] += sum;
        this.blockCounts[index: rank] += count;

        for (int node = rank + 1; node <= this.blockIndexes.Count; node += node & -node)
        {
            this.sumTree[node] += sum;
            this.countTree[node] += count;
        }
    }

    // The sums over the first measured blocks.
    private (double Sum, int Count) Prefix(int ranks)
    {
        double sum = 0.0;
        int count = 0;

        for (int node = ranks; node > 0; node -= node & -node)
        {
            sum += this.sumTree[node];
            count += this.countTree[node];
        }

        return (sum, count);
    }
}
