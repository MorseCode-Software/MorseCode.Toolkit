using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Tests;

/// <summary>
///     Checks <see cref="RowLengths" /> against a list that keeps each length and adds them one at a time.
/// </summary>
public sealed class RowLengthsTests
{
    private const double FirstEstimate = 25;

    // The count crosses the edges of the blocks, which are 256 positions long.
    [Test]
    [Arguments(1)]
    [Arguments(7)]
    [Arguments(256)]
    [Arguments(257)]
    [Arguments(1000)]
    public async Task EachPositionStartsAtTheSumOfTheLengthsBeforeIt(int count)
    {
        Random random = new(Seed: count);
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        Model model = new(count: count);
        lengths.Reset(count: count);

        for (int step = 0; step < 200; step++)
        {
            int index = random.Next(maxValue: count);
            double length = random.Next(minValue: 1, maxValue: 100);

            if (random.Next(maxValue: 4) == 0)
            {
                lengths.Forget(index: index);
                model.Lengths[key: index] = double.NaN;
            }
            else
            {
                lengths.Set(index: index, length: length);
                model.Lengths[key: index] = length;
            }
        }

        await TheSame(lengths: lengths, model: model);
    }

    // A held estimate does not follow the rows that the panel measures. The measured rows still have their own lengths.
    [Test]
    public async Task AHeldEstimateStaysUntilItsRelease()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: 1000);
        lengths.Set(index: 0, length: 40);
        lengths.HoldEstimate();
        lengths.Set(index: 1, length: 100);
        lengths.HoldEstimate();

        await Assert.That(lengths.Estimate).IsEqualTo(expected: 40);
        await Assert.That(lengths.LengthOf(index: 1)).IsEqualTo(expected: 100);
        await Assert.That(lengths.PositionOf(index: 10)).IsEqualTo(expected: 40 + 100 + 8 * 40);
        await Assert.That(lengths.IndexAt(distance: 40 + 100 + 8 * 40)).IsEqualTo(expected: 10);
        await Assert.That(lengths.ReleaseEstimate()).IsTrue();
        await Assert.That(lengths.Estimate).IsEqualTo(expected: 70);
        await Assert.That(lengths.PositionOf(index: 10)).IsEqualTo(expected: 40 + 100 + 8 * 70);
        await Assert.That(lengths.ReleaseEstimate()).IsFalse();
    }

    // A new list starts with the average of the last one, and not with an estimate that was held.
    [Test]
    public async Task AResetEndsTheHoldOfTheEstimate()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: 10);
        lengths.Set(index: 0, length: 40);
        lengths.HoldEstimate();
        lengths.Set(index: 1, length: 100);
        lengths.Reset(count: 20);

        await Assert.That(lengths.Estimate).IsEqualTo(expected: 70);

        lengths.Set(index: 0, length: 10);

        await Assert.That(lengths.Estimate).IsEqualTo(expected: 10);
        await Assert.That(lengths.ReleaseEstimate()).IsFalse();
    }

    // The distance at the start of a position finds the position. Each distance in the position also finds it.
    [Test]
    [Arguments(7)]
    [Arguments(1000)]
    public async Task ThePositionAtADistanceIsThePositionThatCoversIt(int count)
    {
        Random random = new(Seed: count);
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: count);

        for (int index = 0; index < count; index += 3)
        {
            lengths.Set(index: index, length: random.Next(minValue: 1, maxValue: 100));
        }

        for (int index = 0; index < count; index++)
        {
            double start = lengths.PositionOf(index: index);
            double middle = start + lengths.LengthOf(index: index) / 2;

            await Assert.That(lengths.IndexAt(distance: start)).IsEqualTo(expected: index);
            await Assert.That(lengths.IndexAt(distance: middle)).IsEqualTo(expected: index);
        }

        await Assert.That(lengths.IndexAt(distance: -1)).IsEqualTo(expected: 0);
        await Assert.That(lengths.IndexAt(distance: lengths.Total + 1)).IsEqualTo(expected: count - 1);
    }

    // The estimate is the average of the measured rows. Before a row, the placeholders give it. Before a row and a
    // placeholder, the estimate from before the last reset gives it.
    [Test]
    public async Task TheEstimateComesFromTheRowsThenThePlaceholdersThenTheLastEstimate()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: 10);

        await Assert.That(lengths.Estimate).IsEqualTo(expected: FirstEstimate);

        lengths.SetPlaceholder(length: 10);
        lengths.SetPlaceholder(length: 20);

        await Assert.That(lengths.Estimate).IsEqualTo(expected: 15);

        lengths.Set(index: 2, length: 40);
        lengths.Set(index: 3, length: 60);

        await Assert.That(lengths.Estimate).IsEqualTo(expected: 50);
        await Assert.That(lengths.Total).IsEqualTo(expected: 500);

        lengths.Reset(count: 4);

        await Assert.That(lengths.Estimate).IsEqualTo(expected: 50);
        await Assert.That(lengths.IsMeasured(index: 2)).IsFalse();
    }

    // An Insert and a Remove move the measured lengths after them with their positions.
    [Test]
    public async Task AnInsertAndARemoveMoveTheLengthsAfterThem()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        Model model = new(count: 600);
        lengths.Reset(count: 600);

        int[] measured = [0, 1, 255, 256, 300, 599];

        foreach (int index in measured)
        {
            lengths.Set(index: index, length: index + 1);
            model.Lengths[key: index] = index + 1;
        }

        lengths.Insert(index: 256, count: 10);
        model.Insert(index: 256, count: 10);

        await TheSame(lengths: lengths, model: model);

        lengths.Remove(index: 1, count: 300);
        model.Remove(index: 1, count: 300);

        await TheSame(lengths: lengths, model: model);
    }

    // A list with no position has no position at a distance.
    [Test]
    public async Task AListWithNoPositionHasNoPositionAtADistance()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);

        await Assert.That(lengths.IndexAt(distance: 0)).IsEqualTo(expected: -1);

        lengths.Reset(count: 3);
        lengths.Reset(count: 0);

        await Assert.That(lengths.IndexAt(distance: 10)).IsEqualTo(expected: -1);
        await Assert.That(lengths.FirstIndexAt(distance: 10)).IsEqualTo(expected: -1);
    }

    // Rows of no length give the estimate 0. Each position then starts at 0, and the position at the
    // distance 0 is the last one.
    [Test]
    public async Task RowsOfNoLengthPutEachPositionAtTheSameStart()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: 600);
        lengths.Set(index: 0, length: 0);
        lengths.Set(index: 300, length: 0);

        await Assert.That(lengths.Estimate).IsEqualTo(expected: 0);
        await Assert.That(lengths.Total).IsEqualTo(expected: 0);
        await Assert.That(lengths.IndexAt(distance: 0)).IsEqualTo(expected: 599);
        await Assert.That(lengths.FirstIndexAt(distance: 0)).IsEqualTo(expected: 0);
        await Assert.That(lengths.IndexAt(distance: -1)).IsEqualTo(expected: 0);
    }

    // Most rows have no length, so many positions have the same start. The first position at a distance is the first
    // one that starts there. When none starts there, it is the position that covers the distance.
    [Test]
    public async Task TheFirstPositionAtADistanceIsTheFirstOfTheRowsThatStartThere()
    {
        const int count = 900;
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: count);

        await Assert.That(lengths.FirstIndexAt(distance: FirstEstimate)).IsEqualTo(expected: 1);

        double[] rows =
        [
            .. Enumerable.Range(start: 0, count: count).Select(selector: static i => i % 37 == 5 ? i % 4 * 7.5 : 0.0)
        ];

        double start = 0.0;
        int first = 0;

        for (int index = 0; index < count; index++)
        {
            lengths.Set(index: index, length: rows[index]);
        }

        for (int index = 0; index < count; index++)
        {
            await Assert.That(lengths.FirstIndexAt(distance: start)).IsEqualTo(expected: first);

            if (rows[index] > 0)
            {
                await Assert.That(lengths.FirstIndexAt(distance: start + rows[index] / 2)).IsEqualTo(expected: index);

                start += rows[index];
                first = index + 1;
            }
        }
    }

    // A list can have as many positions as an int can count. A sum of a block length and a position then
    // can be more than the largest int.
    [Test]
    public async Task AListOfTheLargestCountHasAPositionAtEachDistance()
    {
        const int last = int.MaxValue - 1;
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: int.MaxValue);
        lengths.Set(index: 0, length: 10);
        lengths.Set(index: last, length: 40);

        double estimate = lengths.Estimate;
        double startOfTheLast = 10 + (last - 1) * estimate;

        await Assert.That(estimate).IsEqualTo(expected: 25);
        await Assert.That(lengths.PositionOf(index: last)).IsEqualTo(expected: startOfTheLast);
        await Assert.That(lengths.Total).IsEqualTo(expected: startOfTheLast + 40);
        await Assert.That(lengths.IndexAt(distance: startOfTheLast)).IsEqualTo(expected: last);
        await Assert.That(lengths.IndexAt(distance: lengths.Total)).IsEqualTo(expected: last);
        await Assert.That(lengths.IndexAt(distance: startOfTheLast - 1)).IsEqualTo(expected: last - 1);
    }

#if !NETFRAMEWORK // net472 does not have GC.GetAllocatedBytesForCurrentThread.
    // The lengths use memory for the blocks that hold a measured row, and not for the count.
    [Test]
    public async Task TheMemoryGrowsWithTheMeasuredRowsAndNotWithTheCount()
    {
        const long mostBytes = 1024 * 1024;
        long start = GC.GetAllocatedBytesForCurrentThread();

        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: int.MaxValue - 1);

        for (int index = 1_000_000_000; index < 1_000_000_020; index++)
        {
            lengths.Set(index: index, length: 30);
        }

        lengths.Insert(index: 0, count: 1);
        lengths.Remove(index: 0, count: 1);

        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;

        await Assert.That(lengths.PositionOf(index: 1_000_000_020))
            .IsEqualTo(expected: 1_000_000_020 * 30.0);

        await Assert.That(allocated).IsLessThan(maximum: mostBytes);
    }

    // A list that a user follows at its end gets new positions after each measured row. No length moves. Thus, the list
    // copies none.
    [Test]
    [Arguments(1_000)]
    [Arguments(100_000)]
    public async Task ANewPositionAfterTheMeasuredRowsCopiesNoLength(int count)
    {
        const int appends = 100;
        const long mostBytes = 100 * 1024;

        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: count);

        for (int index = 0; index < count; index++)
        {
            lengths.Set(index: index, length: 30);
        }

        long start = GC.GetAllocatedBytesForCurrentThread();

        for (int append = 0; append < appends; append++)
        {
            lengths.Insert(index: lengths.Count, count: 1);
            lengths.Set(index: lengths.Count - 1, length: 30);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;

        await Assert.That(lengths.Total).IsEqualTo(expected: (count + appends) * 30.0);
        await Assert.That(allocated).IsLessThan(maximum: mostBytes);
    }
#endif

    // Positions that come at each place around the last measured row, and with no measured row.
    [Test]
    [Arguments(0)]
    [Arguments(299)]
    [Arguments(300)]
    [Arguments(301)]
    [Arguments(400)]
    public async Task NewPositionsNearTheLastMeasuredRowMoveOnlyTheRowsAfterThem(int index)
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        lengths.Reset(count: 400);
        lengths.Insert(index: index, count: 3);

        await Assert.That(lengths.Count).IsEqualTo(expected: 403);
        await Assert.That(lengths.Total).IsEqualTo(expected: 403 * FirstEstimate);

        lengths.Reset(count: 400);
        lengths.Set(index: 10, length: 40);
        lengths.Set(index: 300, length: 60);
        lengths.Insert(index: index, count: 3);

        int last = index <= 300 ? 303 : 300;

        await Assert.That(lengths.Count).IsEqualTo(expected: 403);
        await Assert.That(lengths.IsMeasured(index: last)).IsTrue();
        await Assert.That(lengths.LengthOf(index: last)).IsEqualTo(expected: 60);
        await Assert.That(lengths.Total).IsEqualTo(expected: 401 * 50.0 + 40 + 60);

        // The last measured row goes. A new position then can come before it with no other measured row after.
        lengths.Forget(index: last);
        lengths.Insert(index: 200, count: 1);

        await Assert.That(lengths.Count).IsEqualTo(expected: 404);
        await Assert.That(lengths.LengthOf(index: index <= 10 ? 13 : 10)).IsEqualTo(expected: 40);
    }

    // Measured blocks far apart, with no block between them. Each position and each distance agrees with
    // the lengths one at a time.
    [Test]
    public async Task MeasuredBlocksFarApartGiveEachPositionItsStart()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        Model model = new(count: 5000);
        lengths.Reset(count: 5000);

        int[] measured = [3, 4, 1000, 1001, 1279, 1280, 4999];

        foreach (int index in measured)
        {
            lengths.Set(index: index, length: index % 7 + 1);
            model.Lengths[key: index] = index % 7 + 1;
        }

        await EachStartAndDistanceAgree(lengths: lengths, model: model);
    }

    // An Insert, a Remove, and a Reset between measured blocks that are far apart.
    [Test]
    public async Task ACountChangeBetweenMeasuredBlocksMovesTheBlocksAfterIt()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        Model model = new(count: 3000);
        lengths.Reset(count: 3000);

        int[] measured = [10, 11, 2500, 2900];

        foreach (int index in measured)
        {
            lengths.Set(index: index, length: 40 + index % 3);
            model.Lengths[key: index] = 40 + index % 3;
        }

        lengths.Insert(index: 1000, count: 700);
        model.Insert(index: 1000, count: 700);

        await EachStartAndDistanceAgree(lengths: lengths, model: model);

        lengths.Remove(index: 500, count: 1500);
        model.Remove(index: 500, count: 1500);

        await EachStartAndDistanceAgree(lengths: lengths, model: model);

        double estimate = lengths.Estimate;
        lengths.Reset(count: 3000);

        await Assert.That(lengths.IsMeasured(index: 10)).IsFalse();
        await Assert.That(lengths.Total).IsEqualTo(expected: 3000 * estimate);
    }

    // When the last measured row of a block is no longer measured, each position of the block gets the estimate.
    [Test]
    public async Task AForgottenLastRowOfABlockGivesTheBlockTheEstimate()
    {
        RowLengths lengths = new(firstEstimate: FirstEstimate);
        Model model = new(count: 1000);
        lengths.Reset(count: 1000);

        lengths.Set(index: 5, length: 10);
        model.Lengths[key: 5] = 10;
        lengths.Set(index: 600, length: 90);
        model.Lengths[key: 600] = 90;

        lengths.Forget(index: 600);
        model.Lengths.Remove(key: 600);

        await Assert.That(lengths.IsMeasured(index: 600)).IsFalse();
        await EachStartAndDistanceAgree(lengths: lengths, model: model);

        lengths.Set(index: 600, length: 50);
        model.Lengths[key: 600] = 50;

        await EachStartAndDistanceAgree(lengths: lengths, model: model);
    }

    // The start of each position, and the position at its start and at 0.5 before its end, from the lengths
    // one at a time.
    private static async Task EachStartAndDistanceAgree(RowLengths lengths, Model model)
    {
        double estimate = model.Estimate;
        double start = 0.0;

        await Assert.That(lengths.Estimate).IsEqualTo(expected: estimate);

        for (int index = 0; index < model.Count; index++)
        {
            double length =
                model.Lengths.TryGetValue(key: index, value: out double measured) && !double.IsNaN(d: measured)
                    ? measured
                    : estimate;

            await Assert.That(lengths.PositionOf(index: index)).IsEqualTo(expected: start).Within(tolerance: 1e-6);
            await Assert.That(lengths.IndexAt(distance: start)).IsEqualTo(expected: index);
            await Assert.That(lengths.IndexAt(distance: start + length - 0.5)).IsEqualTo(expected: index);

            start += length;
        }

        await Assert.That(lengths.Total).IsEqualTo(expected: start).Within(tolerance: 1e-6);
    }

    private static async Task TheSame(RowLengths lengths, Model model)
    {
        await Assert.That(lengths.Count).IsEqualTo(expected: model.Count);
        await Assert.That(lengths.Estimate).IsEqualTo(expected: model.Estimate);

        for (int index = 0; index <= model.Count; index++)
        {
            await Assert.That(lengths.PositionOf(index: index))
                .IsEqualTo(expected: model.PositionOf(index: index))
                .Within(tolerance: 1e-6);
        }
    }

    // The lengths one at a time, with no tree. NaN is a position with no measured length.
    private sealed class Model(in int count)
    {
        public int Count { get; private set; } = count;

        public Dictionary<int, double> Lengths { get; private set; } = [];

        public double Estimate =>
            this.Measured.Any() ? this.Measured.Average(selector: static pair => pair.Value) : FirstEstimate;

        private IEnumerable<KeyValuePair<int, double>> Measured =>
            this.Lengths.Where(predicate: pair => !double.IsNaN(d: pair.Value) && pair.Key < this.Count);

        public double PositionOf(int index)
        {
            double sum = 0.0;

            for (int position = 0; position < index; position++)
            {
                sum +=
                    this.Lengths.TryGetValue(key: position, value: out double length) && !double.IsNaN(d: length)
                        ? length
                        : this.Estimate;
            }

            return sum;
        }

        public void Insert(int index, int count)
        {
            this.Lengths =
                this.Lengths.ToDictionary(
                    keySelector: pair => pair.Key >= index ? pair.Key + count : pair.Key,
                    elementSelector: static pair => pair.Value);

            this.Count += count;
        }

        public void Remove(int index, int count)
        {
            this.Lengths =
                this.Lengths.Where(predicate: pair => pair.Key < index || pair.Key >= index + count)
                    .ToDictionary(
                        keySelector: pair => pair.Key >= index + count ? pair.Key - count : pair.Key,
                        elementSelector: static pair => pair.Value);

            this.Count -= count;
        }
    }
}
