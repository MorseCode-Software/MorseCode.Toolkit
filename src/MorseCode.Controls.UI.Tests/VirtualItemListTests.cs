using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using MorseCode.Controls.ViewModels;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Tests;

/// <summary>
///     Checks the list that a virtualizing control gives to its UI framework. The tests
///     read the events that the list raises when the length changes, and the positions that it gives
///     when the rows change.
/// </summary>
public sealed class VirtualItemListTests
{
    [Test]
    public async Task APositionThatTheRowsCoverHoldsItsRowAndEveryOtherPositionHoldsAPlaceholder()
    {
        VirtualItemList items = Items(count: 10, rows: Rows(offset: 3, 3, 4));

        await Assert.That(items.Count).IsEqualTo(expected: 10);
        await Assert.That(items[2]).IsSameReferenceAs(expected: RowPlaceholder.Instance);
        await Assert.That(PositionAt(items: items, index: 3)).IsEqualTo(expected: 3);
        await Assert.That(PositionAt(items: items, index: 4)).IsEqualTo(expected: 4);
        await Assert.That(items[5]).IsSameReferenceAs(expected: RowPlaceholder.Instance);
    }

    [Test]
    public async Task RowsThatEndAfterTheListShowOnlyThePositionsOfTheList()
    {
        VirtualItemList items = Items(count: 4, rows: Rows(offset: 2, 2, 3, 4, 5));

        await Assert.That(items.Count).IsEqualTo(expected: 4);

        await Assert.That(items.Count(predicate: static item => item is VirtualRow))
            .IsEqualTo(expected: 2);
    }

    [Test]
    public async Task APositionOutsideTheListIsRefused()
    {
        VirtualItemList items = Items(count: 3, rows: VirtualRows.Empty);

        await Assert.That(() => items[3]).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task AnUpdateThatChangesNothingRaisesNothing()
    {
        VirtualRows rows = Rows(offset: 1, 1, 2);
        VirtualItemList items = Items(count: 5, rows: rows);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        IEnumerable<ItemChange> changes = items.Update(newRows: rows with { TotalCount = 5 }, positions: EachPosition);

        await Assert.That(events).IsEmpty();
        await Assert.That(changes).IsEmpty();
    }

    [Test]
    public async Task RowsThatMoveRaiseNoEventAndGiveOnlyThePositionsThatChanged()
    {
        VirtualRow shared = new(Position: 2);

        VirtualItemList items =
            Items(
                count: 10,
                rows: new VirtualRows(TotalCount: 0, Offset: 1, Items: [new VirtualRow(Position: 1), shared]));

        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        List<ItemChange> changes =
        [
            .. items.Update(
                newRows: new VirtualRows(TotalCount: 10, Offset: 2, Items: [shared, new VirtualRow(Position: 3)]),
                positions: EachPosition)
        ];

        // Position 1 loses its row, and position 3 gets one. Position 2 keeps the same row.
        await Assert.That(events).IsEmpty();

        await Assert.That(changes.Select(selector: static change => change.Index).ToList())
            .IsEquivalentTo(expected: [1, 3], ordering: CollectionOrdering.Matching);

        await Assert.That((changes[0].Before as VirtualRow)?.Position).IsEqualTo(expected: 1);
        await Assert.That(changes[0].After).IsSameReferenceAs(expected: RowPlaceholder.Instance);
        await Assert.That(changes[1].Before).IsSameReferenceAs(expected: RowPlaceholder.Instance);
        await Assert.That((changes[1].After as VirtualRow)?.Position).IsEqualTo(expected: 3);
    }

    // This test reads each position of the list before and after the update, and compares.
    [Test]
    public async Task TheChangedPositionsOfEachTwoSetsOfRowsAreThePositionsWhoseItemDiffers()
    {
        int[] counts = [0, 5, 20, 40];
        int[] offsets = [0, 1, 3, 8, 17, 25, 39, 45];
        int[] lengths = [0, 1, 4, 10];

        // The new rows from the same pool keep the row object of a position. The new rows from the
        // other pool have a different row object for it.
        VirtualRow[] pool = Pool();
        VirtualRow[] otherPool = Pool();

        List<(VirtualRows Old, VirtualRows New)> cases =
        [
            .. from oldCount in counts
            from newCount in counts
            from oldOffset in offsets
            from newOffset in offsets
            from oldLength in lengths
            from newLength in lengths
            from newPool in new[] { pool, otherPool }
            select (
                Window(pool: pool, count: oldCount, offset: oldOffset, length: oldLength),
                Window(pool: newPool, count: newCount, offset: newOffset, length: newLength))
        ];

        List<string> wrong =
        [
            .. cases.Where(predicate: static pair => !GivesThePositionsThatDiffer(oldRows: pair.Old, newRows: pair.New))
                .Select(
                    selector: static pair =>
                        $"{pair.Old.TotalCount}: {pair.Old.Offset}+{pair.Old.Items.Count} to "
                        + $"{pair.New.TotalCount}: {pair.New.Offset}+{pair.New.Items.Count}")
        ];

        await Assert.That(cases.Count).IsEqualTo(expected: 32768);
        await Assert.That(wrong).IsEmpty();
    }

    // A source can give a row for each position of the list, thus the two sets of rows can be very long. The
    // caller gives the positions that have a container, and an update must read no other row.
    [Test]
    public async Task AnUpdateReadsOnlyThePositionsThatTheCallerGives()
    {
        ReadCountingList before = new(items: [.. Pool()]);
        ReadCountingList after = new(items: [.. Pool()]);

        VirtualItemList items = Items(count: 60, rows: new VirtualRows(TotalCount: 0, Offset: 0, Items: before));

        int readsBefore = before.ItemReads + after.ItemReads;

        List<ItemChange> changes =
        [
            .. items.Update(
                newRows: new VirtualRows(TotalCount: 60, Offset: 0, Items: after),
                positions: static () => [4, 7])
        ];

        // Each row object is new, thus each position changed.
        await Assert.That(changes.Select(selector: static change => change.Index).ToList())
            .IsEquivalentTo(expected: [4, 7], ordering: CollectionOrdering.Matching);

        await Assert.That(before.ItemReads + after.ItemReads - readsBefore).IsEqualTo(expected: 4);
    }

    // The event for the length can give a container to a position, or take one from it.
    [Test]
    public async Task AnUpdateAsksForThePositionsAfterTheEventForTheLength()
    {
        VirtualItemList items = Items(count: 5, rows: VirtualRows.Empty);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);
        List<int> eventsWhenAsked = [];

        items.Update(
            newRows: VirtualRows.Empty with { TotalCount = 3 },
            positions: () =>
            {
                eventsWhenAsked.Add(item: events.Count);

                return [];
            });

        await Assert.That(eventsWhenAsked).IsEquivalentTo(expected: [1], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AReplaceRaisesOneEventForThePosition()
    {
        VirtualItemList items = Items(count: 10, rows: Rows(offset: 1, 1, 2));
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);
        VirtualRow before = new(Position: 7);

        items.Replace(change: new ItemChange(Index: 2, Before: before, After: items[2]));

        await Assert.That(events.Count).IsEqualTo(expected: 1);
        await Assert.That(events[0].Action).IsEqualTo(expected: NotifyCollectionChangedAction.Replace);
        await Assert.That(events[0].NewStartingIndex).IsEqualTo(expected: 2);
        await Assert.That(FirstNewItem(args: events[0])).IsSameReferenceAs(expected: items[2]);
        await Assert.That(events[0].OldItems?[0]).IsSameReferenceAs(expected: before);
    }

    [Test]
    public async Task AListThatGrowsAddsPlaceholdersAtTheEnd()
    {
        VirtualItemList items = Items(count: 3, rows: VirtualRows.Empty);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        items.Update(newRows: VirtualRows.Empty with { TotalCount = 5 }, positions: EachPosition);

        await Assert.That(events.Count).IsEqualTo(expected: 1);
        await Assert.That(events[0].Action).IsEqualTo(expected: NotifyCollectionChangedAction.Add);
        await Assert.That(events[0].NewStartingIndex).IsEqualTo(expected: 3);
        await Assert.That(events[0].NewItems?.Count).IsEqualTo(expected: 2);
        await Assert.That(items.Count).IsEqualTo(expected: 5);
    }

    [Test]
    public async Task AListThatShrinksRemovesTheEnd()
    {
        VirtualItemList items = Items(count: 5, rows: VirtualRows.Empty);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        items.Update(newRows: VirtualRows.Empty with { TotalCount = 2 }, positions: EachPosition);

        await Assert.That(events.Count).IsEqualTo(expected: 1);
        await Assert.That(events[0].Action).IsEqualTo(expected: NotifyCollectionChangedAction.Remove);
        await Assert.That(events[0].OldStartingIndex).IsEqualTo(expected: 2);
        await Assert.That(events[0].OldItems?.Count).IsEqualTo(expected: 3);
    }

    [Test]
    public async Task AListThatGrowsAndFillsItsRowsAddsTheTailAndGivesTheRest()
    {
        VirtualItemList items = Items(count: 2, rows: VirtualRows.Empty);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        List<ItemChange> changes =
            [.. items.Update(newRows: Rows(offset: 1, 1, 2, 3) with { TotalCount = 4 }, positions: EachPosition)];

        await Assert.That(events.Select(selector: static args => args.Action).ToList())
            .IsEquivalentTo(expected: [NotifyCollectionChangedAction.Add], ordering: CollectionOrdering.Matching);

        // Positions 2 and 3 are new and already hold rows. Position 1 was a placeholder.
        await Assert.That(changes.Select(selector: static change => change.Index).ToList())
            .IsEquivalentTo(expected: [1], ordering: CollectionOrdering.Matching);

        await Assert.That(PositionAt(items: items, index: 3)).IsEqualTo(expected: 3);
    }

    // The control shows a changed position in the container that it has, thus the number of changed
    // positions has no limit.
    [Test]
    public async Task AChangeToManyPositionsRaisesNoEvent()
    {
        VirtualItemList items = Items(count: 5000, rows: VirtualRows.Empty);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        List<ItemChange> changes =
        [
            .. items.Update(
                newRows: Rows(offset: 0, positions: [.. Enumerable.Range(start: 0, count: 1000)]) with
                {
                    TotalCount = 5000
                },
                positions: static () => Enumerable.Range(start: 0, count: 5000))
        ];

        await Assert.That(events).IsEmpty();
        await Assert.That(changes.Count).IsEqualTo(expected: 1000);
    }

    [Test]
    public async Task AResetGivesNoPositions()
    {
        VirtualItemList items = Items(count: 100, rows: Rows(offset: 0, 0, 1));
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        IEnumerable<ItemChange> changes =
            items.Update(newRows: Rows(offset: 0, 0, 1) with { TotalCount = 5000 }, positions: EachPosition);

        await Assert.That(events.Count).IsEqualTo(expected: 1);
        await Assert.That(events[0].Action).IsEqualTo(expected: NotifyCollectionChangedAction.Reset);
        await Assert.That(changes).IsEmpty();
    }

    [Test]
    public async Task AListThatGrowsByManyPositionsRaisesOneReset()
    {
        VirtualItemList items = Items(count: 0, rows: VirtualRows.Empty);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        items.Update(newRows: VirtualRows.Empty with { TotalCount = 500_000 }, positions: EachPosition);

        await Assert.That(events.Count).IsEqualTo(expected: 1);
        await Assert.That(events[0].Action).IsEqualTo(expected: NotifyCollectionChangedAction.Reset);
        await Assert.That(items.Count).IsEqualTo(expected: 500_000);
    }

    [Test]
    public async Task AListThatShrinksByManyPositionsRaisesOneReset()
    {
        VirtualItemList items = Items(count: 500_000, rows: VirtualRows.Empty);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        items.Update(newRows: VirtualRows.Empty with { TotalCount = 10 }, positions: EachPosition);

        await Assert.That(events.Count).IsEqualTo(expected: 1);
        await Assert.That(events[0].Action).IsEqualTo(expected: NotifyCollectionChangedAction.Reset);
        await Assert.That(items.Count).IsEqualTo(expected: 10);
    }

    // The largest change that is still one event for the added positions.
    [Test]
    public async Task AListThatGrowsByTheLimitStillRaisesOneAdd()
    {
        VirtualItemList items = Items(count: 100, rows: VirtualRows.Empty);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        items.Update(newRows: VirtualRows.Empty with { TotalCount = 612 }, positions: EachPosition);

        await Assert.That(events.Count).IsEqualTo(expected: 1);
        await Assert.That(events[0].Action).IsEqualTo(expected: NotifyCollectionChangedAction.Add);
        await Assert.That(events[0].NewItems?.Count).IsEqualTo(expected: 512);
    }

    [Test]
    [Arguments(2, 5)]
    [Arguments(5, 2)]
    [Arguments(100, 612)]
    public async Task AFrameworkWithOneEventForEachPositionSeesTheLengthThatGoesWithEachEvent(int before, int after)
    {
        VirtualItemList items = new(hasEventForEachPosition: true);
        items.Update(newRows: VirtualRows.Empty with { TotalCount = before }, positions: EachPosition);

        List<(NotifyCollectionChangedAction Action, int Index, int Items, int Count)> events = [];

        items.CollectionChanged +=
            (_, args) =>
                events.Add(
                    item: args.Action == NotifyCollectionChangedAction.Add
                        ? (args.Action, args.NewStartingIndex, args.NewItems?.Count ?? 0, items.Count)
                        : (args.Action, args.OldStartingIndex, args.OldItems?.Count ?? 0, items.Count));

        items.Update(newRows: VirtualRows.Empty with { TotalCount = after }, positions: EachPosition);

        // An added position is the last one of the list, and a removed one was the last.
        await Assert.That(events)
            .IsEquivalentTo(
                expected: before < after
                    ? Enumerable.Range(start: before, count: after - before)
                        .Select(selector: static index => (NotifyCollectionChangedAction.Add, index, 1, index + 1))
                    : Enumerable.Range(start: after, count: before - after)
                        .Reverse()
                        .Select(selector: static index => (NotifyCollectionChangedAction.Remove, index, 1, index)),
                ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AChangeOfManyPositionsIsOneResetAlsoWithOneEventForEachPosition()
    {
        VirtualItemList items = new(hasEventForEachPosition: true);
        List<NotifyCollectionChangedEventArgs> events = Record(items: items);

        items.Update(newRows: VirtualRows.Empty with { TotalCount = 513 }, positions: EachPosition);

        await Assert.That(events.Select(selector: static args => args.Action).ToList())
            .IsEquivalentTo(expected: [NotifyCollectionChangedAction.Reset], ordering: CollectionOrdering.Matching);

        await Assert.That(items.Count).IsEqualTo(expected: 513);
    }

    [Test]
    public async Task ACopyHasEachPosition()
    {
        VirtualItemList items = Items(count: 4, rows: Rows(offset: 1, 1, 2));
        object?[] copy = new object?[6];

        items.CopyTo(array: copy, index: 1);

        await Assert.That(copy)
            .IsEquivalentTo(expected: [null, .. items, null], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task IndexOfFindsARowAndNeverAPlaceholder()
    {
        VirtualItemList items = Items(count: 10, rows: Rows(offset: 4, 4, 5));
        object? row = items[5];

        await Assert.That(items.IndexOf(value: row)).IsEqualTo(expected: 5);
        await Assert.That(items.IndexOf(value: RowPlaceholder.Instance)).IsEqualTo(expected: -1);
        await Assert.That(items.IndexOf(value: null)).IsEqualTo(expected: -1);
        await Assert.That(items.Contains(value: new VirtualRow(Position: 6))).IsFalse();
    }

    [Test]
    public async Task TheListRefusesEveryEdit()
    {
        IList items = Items(count: 3, rows: VirtualRows.Empty);

        await Assert.That(() => items.Add(value: new object())).Throws<NotSupportedException>();
        await Assert.That(items.Clear).Throws<NotSupportedException>();
        await Assert.That(() => items.Insert(index: 0, value: new object())).Throws<NotSupportedException>();
        await Assert.That(() => items.Remove(value: new object())).Throws<NotSupportedException>();
        await Assert.That(() => items.RemoveAt(index: 0)).Throws<NotSupportedException>();
        await Assert.That(() => items[0] = new object()).Throws<NotSupportedException>();
    }

    private static VirtualRows Rows(int offset, params int[] positions) =>
        new(
            TotalCount: 0,
            Offset: offset,
            Items: [.. positions.Select(selector: static position => new VirtualRow(Position: position))]);

    private static int? PositionAt(VirtualItemList items, int index) => (items[index] as VirtualRow)?.Position;

    private static object? FirstNewItem(NotifyCollectionChangedEventArgs args) => args.NewItems?[0];

    private static VirtualItemList Items(int count, VirtualRows rows)
    {
        VirtualItemList items = new(hasEventForEachPosition: false);
        items.Update(newRows: rows with { TotalCount = count }, positions: EachPosition);

        return items;
    }

    private static List<NotifyCollectionChangedEventArgs> Record(INotifyCollectionChanged items)
    {
        List<NotifyCollectionChangedEventArgs> events = [];
        items.CollectionChanged += (_, args) => events.Add(item: args);

        return events;
    }

    // Each position of the short lists of these tests, and positions outside them, which an update ignores.
    private static IEnumerable<int> EachPosition() => Enumerable.Range(start: -1, count: 62);

    private static VirtualRow[] Pool() =>
    [
        .. Enumerable.Range(start: 0, count: 60)
            .Select(selector: static position => new VirtualRow(Position: position))
    ];

    private static VirtualRows Window(IEnumerable<VirtualRow> pool, int count, int offset, int length) =>
        new(TotalCount: count, Offset: offset, Items: [.. pool.Skip(count: offset).Take(count: length)]);

    // Reads each position of the list before and after the update. A row is a record, thus the test
    // compares the items as references.
    private static bool GivesThePositionsThatDiffer(VirtualRows oldRows, VirtualRows newRows)
    {
        VirtualItemList items = new(hasEventForEachPosition: false);
        items.Update(newRows: oldRows, positions: EachPosition);

        object?[] before = [.. items];
        List<ItemChange> given = [.. items.Update(newRows: newRows, positions: EachPosition)];
        object?[] after = [.. items];

        List<int> expected =
        [
            .. Enumerable.Range(start: 0, count: Math.Min(val1: before.Length, val2: after.Length))
                .Where(predicate: index => !ReferenceEquals(objA: before[index], objB: after[index]))
        ];

        return given.Select(selector: static change => change.Index).SequenceEqual(second: expected)
            && given.All(
                predicate: change =>
                    ReferenceEquals(objA: change.Before, objB: before[change.Index])
                    && ReferenceEquals(objA: change.After, objB: after[change.Index]));
    }

    // A record, thus two rows of one position are equal and are not the same object.
    private sealed record VirtualRow(int Position);
}
