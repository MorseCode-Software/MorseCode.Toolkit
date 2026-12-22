using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls.Primitives;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks the snap points that <see cref="RowSnapPoints" /> reads from a <see cref="RowLengths" />.
/// </summary>
public sealed class RowSnapPointsTests
{
    private const double FirstEstimate = 25;

    [Test]
    [Arguments(SnapPointsAlignment.Near, new[] { 0.0, 10, 30, 60, 100 })]
    [Arguments(SnapPointsAlignment.Center, new[] { 5.0, 20, 45, 80, 125 })]
    [Arguments(SnapPointsAlignment.Far, new[] { 10.0, 30, 60, 100, 150 })]
    public async Task EachPointIsTheStartTheCenterOrTheEndOfItsPosition(
        SnapPointsAlignment alignment,
        double[] expected)
    {
        RowLengths lengths = Lengths(10, 20, 30, 40, 50);
        // ReSharper disable once CollectionNeverUpdated.Local - RowSnapPoints is read-only. It reads its points from the lengths.
        RowSnapPoints points = new(lengths: lengths, alignment: alignment);
        double[] copy = new double[6];
        points.CopyTo(array: copy, arrayIndex: 1);

        await Assert.That(points.Count).IsEqualTo(expected: 5);
        await Assert.That(points).IsEquivalentTo(expected: expected, ordering: CollectionOrdering.Matching);
        await Assert.That(copy.Skip(count: 1)).IsEquivalentTo(expected: expected, ordering: CollectionOrdering.Matching);
        await Assert.That(() => points[5]).Throws<ArgumentOutOfRangeException>();
    }

    // The list keeps no point. Thus, a new length moves the points after it immediately.
    [Test]
    public async Task ThePointsFollowTheLengths()
    {
        RowLengths lengths = Lengths(10, 20, 30);
        // ReSharper disable once CollectionNeverUpdated.Local - RowSnapPoints is read-only. It reads its points from the lengths.
        RowSnapPoints points = new(lengths: lengths, alignment: SnapPointsAlignment.Near);

        lengths.Set(index: 0, length: 15);
        lengths.Insert(index: 3, count: 1);

        await Assert.That(points.Count).IsEqualTo(expected: 4);
        await Assert.That(points[2]).IsEqualTo(expected: 35);
    }

    // Rows of no length give equal points. IndexOf finds the first of them, as on a list that keeps its items.
    [Test]
    public async Task IndexOfFindsTheFirstPointAtADistance()
    {
        // ReSharper disable once CollectionNeverUpdated.Local - RowSnapPoints is read-only. It reads its points from the lengths.
        RowSnapPoints points = new(lengths: Lengths(10, 0, 0, 5), alignment: SnapPointsAlignment.Near);

        await Assert.That(points.IndexOf(item: 10)).IsEqualTo(expected: 1);
        await Assert.That(points.IndexOf(item: 0)).IsEqualTo(expected: 0);
        await Assert.That(points.IndexOf(item: 7)).IsEqualTo(expected: -1);
        await Assert.That(points.IndexOf(item: 20)).IsEqualTo(expected: -1);
        await Assert.That(points.Contains(item: 10)).IsTrue();
        await Assert.That(points.Contains(item: 15)).IsFalse();
    }

    [Test]
    public async Task TheListIsReadOnly()
    {
        IList<double> points = new RowSnapPoints(lengths: Lengths(10, 20), alignment: SnapPointsAlignment.Near);

        await Assert.That(points.IsReadOnly).IsTrue();
        await Assert.That(() => points.Add(item: 1)).Throws<NotSupportedException>();
        await Assert.That(points.Clear).Throws<NotSupportedException>();
        await Assert.That(() => points.Insert(index: 0, item: 1)).Throws<NotSupportedException>();
        await Assert.That(() => points.Remove(item: 10)).Throws<NotSupportedException>();
        await Assert.That(() => points.RemoveAt(index: 0)).Throws<NotSupportedException>();
        await Assert.That(() => points[0] = 1).Throws<NotSupportedException>();
        await Assert.That(() => points.CopyTo(array: new double[1], arrayIndex: 0)).Throws<ArgumentException>();
    }

#if !NETFRAMEWORK // net472 does not have GC.GetAllocatedBytesForCurrentThread.
    // The scroll presenter of Avalonia does a binary search over the points, and it calls Enumerable.Last on them.
    // On a list of int.MaxValue positions, the two calls do not read each point, and they do not allocate.
    [Test]
    public async Task AListOfTheLargestCountReadsOnlyThePointsThatACallerAsksFor()
    {
        const int last = int.MaxValue - 1;
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: int.MaxValue);
        lengths.Set(index: 0, length: 10);
        lengths.Set(index: last, length: 40);
        // ReSharper disable once CollectionNeverUpdated.Local - RowSnapPoints is read-only. It reads its points from the lengths.
        RowSnapPoints points = new(lengths: lengths, alignment: SnapPointsAlignment.Far);
        double end = lengths.Total;

        double lastPoint = points.Last();
        int index = points.IndexOf(item: end);

        // The runtime of net6.0 allocates one time for itself, on one of the first calls. The least count of some
        // rounds does not have that. A call that allocates each time is in each count.
        Action round = () => _ = points.IndexOf(item: points.Last());
        long allocated = Enumerable.Range(start: 0, count: 5).Min(selector: _ => AllocatedBy(action: round));

        await Assert.That(points.Count).IsEqualTo(expected: int.MaxValue);
        await Assert.That(lastPoint).IsEqualTo(expected: end);
        await Assert.That(index).IsEqualTo(expected: last);
        await Assert.That(allocated).IsEqualTo(expected: 0);
    }

    private static long AllocatedBy(Action action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
#endif

    private static RowLengths Lengths(params double[] measured)
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: measured.Length);

        for (int index = 0; index < measured.Length; index++)
        {
            lengths.Set(index: index, length: measured[index]);
        }

        return lengths;
    }
}
