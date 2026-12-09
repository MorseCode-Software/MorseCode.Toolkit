using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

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
