using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MorseCode.Mvvm;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Collections;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.ViewModels.Tests;

/// <summary>
///     Checks the sources that <c>CreateVirtualItemsSource</c> makes, without a control. Each test makes
///     its source inside a view model, as production code does, and disposes of the view model.
/// </summary>
public sealed class VirtualItemsSourceExtensionsTests
{
    [Test]
    public async Task TheCellsAndSinksOfTheViewModelAreTheValuesOfTheSource()
    {
        CellSink<VirtualRows> rowsCellSink =
            Cell.CreateSink(
                initialValue: new VirtualRows(TotalCount: 10, Offset: 2, Items: [new VirtualRow(Position: 2)]));

        StreamSink<ReportedRange> reportsStreamSink = Stream.CreateSink<ReportedRange>();
        Cell<ReportedRange> rangeCell = reportsStreamSink.Hold(initialValue: ReportedRange.Empty);
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSource(
                        rowsCell: rowsCellSink,
                        reportedRangesStreamSink: reportsStreamSink,
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        await Assert.That(source.Rows.Value).IsSameReferenceAs(expected: rowsCellSink.Sample());
        await Assert.That(source.Rows.Value.TotalCount).IsEqualTo(expected: 10);

        rowsCellSink.Send(value: rowsCellSink.Sample() with { TotalCount = 12 });
        source.RangeReported.Execute(parameter: Reported(first: 3, count: 4));

        await Assert.That(source.Rows.Value.TotalCount).IsEqualTo(expected: 12);
        await Assert.That(rangeCell.Sample()).IsEqualTo(expected: Reported(first: 3, count: 4));
    }

    [Test]
    public async Task ARequestReachesTheSourceAndTheReportOfTheControlClearsIt()
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSource(
                        rowsCell: Cell.Constant(VirtualRows.Empty),
                        reportedRangesStreamSink: Stream.CreateSink<ReportedRange>(),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);

        requestsStreamSink.Send(value: 5);

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 5, number: 0));

        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 5, Number: 0, Attempt: 0));

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    [Test]
    public async Task AClearOfTheViewModelWithdrawsARequest()
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();
        StreamSink<Unit> clearsStreamSink = Stream.CreateSink<Unit>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSource(
                        rowsCell: Cell.Constant(VirtualRows.Empty),
                        reportedRangesStreamSink: Stream.CreateSink<ReportedRange>(),
                        scrollRequestsStream: requestsStreamSink,
                        clearsStream: clearsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 5);
        clearsStreamSink.Send(value: Unit.Value);

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    // Each other overload that takes clears also gives them to the request. The keys of the collection are
    // their positions, thus a request by key and a request by position give the same value.
    [Test]
    [Arguments("a collection")]
    [Arguments("a collection, with onEvicted")]
    [Arguments("a collection by key")]
    [Arguments("a collection by key, with onEvicted")]
    [Arguments("a whole list")]
    public async Task AClearOfTheViewModelWithdrawsARequestOfEachOtherOverload(string overload)
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();
        StreamSink<Unit> clearsStreamSink = Stream.CreateSink<Unit>();
        ReactiveCollection<int, int, int> collection = Collection(total: 10);

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: IVirtualItemsSource (output) =>
                    overload switch
                    {
                        "a collection" =>
                            output.CreateVirtualItemsSource(
                                collection: collection,
                                project: static key => new VirtualRow(Position: key),
                                scrollRequestsStream: requestsStreamSink,
                                clearsStream: clearsStreamSink),
                        "a collection, with onEvicted" =>
                            output.CreateVirtualItemsSource(
                                collection: collection,
                                project: static key => new VirtualRow(Position: key),
                                onEvicted: static _ => { },
                                scrollRequestsStream: requestsStreamSink,
                                clearsStream: clearsStreamSink),
                        "a collection by key" =>
                            output.CreateVirtualItemsSourceByKey(
                                collection: collection,
                                project: static key => new VirtualRow(Position: key),
                                scrollRequestsStream: requestsStreamSink,
                                clearsStream: clearsStreamSink),
                        "a collection by key, with onEvicted" =>
                            output.CreateVirtualItemsSourceByKey(
                                collection: collection,
                                project: static key => new VirtualRow(Position: key),
                                onEvicted: static _ => { },
                                scrollRequestsStream: requestsStreamSink,
                                clearsStream: clearsStreamSink),
                        "a whole list" =>
                            output.CreateVirtualItemsSource(
                                rowsCell: Cell.Constant(Rows(count: 10)),
                                scrollRequestsStream: requestsStreamSink,
                                clearsStream: clearsStreamSink),
                        _ => throw new ArgumentOutOfRangeException(
                            paramName: nameof(overload),
                            actualValue: overload,
                            message: "The test has no such overload.")
                    });

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 5);
        Maybe<ScrollRequest> beforeTheClear = source.ScrollRequest.Value;

        clearsStreamSink.Send(value: Unit.Value);

        await Assert.That(beforeTheClear).IsEqualTo(expected: Asked(position: 5, number: 0));
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    // A list that has all of its rows. The count is the count of the list, and the rows start at position zero.
    // The list goes into the rows without a copy. A report from the control changes none of them.
    [Test]
    public async Task AWholeListGivesItsRowsFromPositionZeroWithItsCount()
    {
        IReadOnlyList<VirtualRow> first =
            [new(Position: 0), new(Position: 1), new(Position: 2)];

        CellSink<IReadOnlyList<VirtualRow>> rowsCellSink = Cell.CreateSink(initialValue: first);

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(make: output => output.CreateVirtualItemsSource(rowsCell: rowsCellSink));

        using ViewModelBase owner = viewModel;

        await Assert.That(source.Rows.Value.TotalCount).IsEqualTo(expected: 3);
        await Assert.That(source.Rows.Value.Offset).IsEqualTo(expected: 0);
        await Assert.That(source.Rows.Value.Items).IsSameReferenceAs(expected: first);

        IReadOnlyList<VirtualRow> second =
        [
            .. Enumerable.Range(start: 0, count: 5)
                .Select(selector: static position => new VirtualRow(Position: position))
        ];

        rowsCellSink.Send(value: second);
        source.RangeReported.Execute(parameter: Reported(first: 1, count: 2));

        await Assert.That(source.Rows.Value.TotalCount).IsEqualTo(expected: 5);
        await Assert.That(source.Rows.Value.Offset).IsEqualTo(expected: 0);
        await Assert.That(source.Rows.Value.Items).IsSameReferenceAs(expected: second);
    }

    // The stream of scroll positions is optional for a list that has all of its rows. Without one, the source
    // never asks for a scroll.
    [Test]
    public async Task AWholeListAsksForAScrollOnlyWithAStreamOfPositions()
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        Cell<IReadOnlyList<VirtualRow>> rowsCell =
            Cell.Constant<IReadOnlyList<VirtualRow>>([new VirtualRow(Position: 0)]);

        (IVirtualItemsSource withRequests, ViewModelBase first) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSource(rowsCell: rowsCell, scrollRequestsStream: requestsStreamSink));

        (IVirtualItemsSource withoutRequests, ViewModelBase second) =
            Make(make: output => output.CreateVirtualItemsSource(rowsCell: rowsCell));

        using ViewModelBase firstOwner = first;
        using ViewModelBase secondOwner = second;

        requestsStreamSink.Send(value: 0);

        await Assert.That(withRequests.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 0, number: 0));
        await Assert.That(withoutRequests.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    // The source of a list that has all of its rows has the type of the rows. The view model reads the
    // report of the control, and the rows of the list at the positions of the report.
    [Test]
    public async Task AWholeListSourceGivesTheViewModelTheReportAndItsRows()
    {
        IReadOnlyList<VirtualRow> rows = Rows(count: 100);

        (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
            Make(make: output => output.CreateVirtualItemsSource(rowsCell: Cell.Constant(rows)));

        using ViewModelBase owner = viewModel;

        await Assert.That(source.ConstructedRowsCell.Sample()).IsEmpty();
        await Assert.That(source.VisibleRowsCell.Sample()).IsEmpty();

        ReportedRange reported =
            new(
                Visible: new ItemRange(First: 10, Count: 5),
                Constructed: new ItemRange(First: 5, Count: 15),
                FirstVisibilityAmount: 0.25,
                LastVisibilityAmount: 0.75);

        source.RangeReported.Execute(parameter: reported);

        await Assert.That(source.ReportedCell.Sample()).IsEqualTo(expected: reported);
        await Assert.That(source.FirstVisibilityAmountCell.Sample()).IsEqualTo(expected: 0.25);
        await Assert.That(source.LastVisibilityAmountCell.Sample()).IsEqualTo(expected: 0.75);

        // The control has each row. The constructed rows are only the rows at the positions of the report.
        await Assert.That(source.Rows.Value.Items).IsSameReferenceAs(expected: rows);

        await Assert.That(source.ConstructedRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: Enumerable.Range(start: 5, count: 15), ordering: CollectionOrdering.Matching);

        await Assert.That(source.VisibleRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [10, 11, 12, 13, 14], ordering: CollectionOrdering.Matching);

        // The rows are the objects of the list, and not copies.
        await Assert.That(source.ConstructedRowsCell.Sample()[index: 0]).IsSameReferenceAs(expected: rows[index: 5]);
        await Assert.That(source.VisibleRowsCell.Sample()[index: 0]).IsSameReferenceAs(expected: rows[index: 10]);
    }

    // The control reports at each step of a scroll, and the list can change at a position that the report
    // does not have. The rows of the report change only when a different row is at one of its positions.
    // The cell of an amount changes only when the amount is a different number.
    [Test]
    public async Task TheRowsOfAWholeListChangeOnlyWhenADifferentRowIsAtAPositionOfTheReport()
    {
        CellSink<IReadOnlyList<VirtualRow>> rowsCellSink = Cell.CreateSink(initialValue: Rows(count: 100));

        (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
            Make(make: output => output.CreateVirtualItemsSource(rowsCell: rowsCellSink));

        using ViewModelBase owner = viewModel;

        ItemRange visible = new(First: 10, Count: 5);
        ItemRange constructed = new(First: 5, Count: 15);
        source.RangeReported.Execute(parameter: Reported(visible: visible, constructed: constructed));

        List<IReadOnlyList<VirtualRow>> constructedValues = [];
        List<IReadOnlyList<VirtualRow>> visibleValues = [];
        List<double> amounts = [];
        List<double> lastAmounts = [];
        IListener constructedListener = source.ConstructedRowsCell.Updates().Listen(handler: constructedValues.Add);
        IListener visibleListener = source.VisibleRowsCell.Updates().Listen(handler: visibleValues.Add);
        IListener amountListener = source.FirstVisibilityAmountCell.Updates().Listen(handler: amounts.Add);
        IListener lastAmountListener = source.LastVisibilityAmountCell.Updates().Listen(handler: lastAmounts.Add);

        // A different amount of the first row shows. The cell of the amount changes, and the rows do not.
        source.RangeReported.Execute(
            parameter: Reported(visible: visible, constructed: constructed) with { FirstVisibilityAmount = 0.5 });

        // A new list, with a different row at a position that the report does not have.
        rowsCellSink.Send(value: WithANewRowAt(rows: rowsCellSink.Sample(), position: 50));

        await Assert.That(constructedValues).IsEmpty();
        await Assert.That(visibleValues).IsEmpty();

        // The control wants rows for more positions, and the rows that show stay. The amount is the same
        // number.
        source.RangeReported.Execute(
            parameter: Reported(visible: visible, constructed: new ItemRange(First: 4, Count: 17)) with
            {
                FirstVisibilityAmount = 0.5
            });

        await Assert.That(constructedValues.Count).IsEqualTo(expected: 1);
        await Assert.That(visibleValues).IsEmpty();
        await Assert.That(amounts).IsEquivalentTo(expected: [0.5], ordering: CollectionOrdering.Matching);
        await Assert.That(lastAmounts).IsEmpty();

        // A new list, with a different row at a position that shows. A row is a record, and the new row
        // is equal to the row that it replaces. Thus, this fails if the cells compare the rows as values.
        rowsCellSink.Send(value: WithANewRowAt(rows: rowsCellSink.Sample(), position: 12));

        constructedListener.Dispose();
        visibleListener.Dispose();
        amountListener.Dispose();
        lastAmountListener.Dispose();

        await Assert.That(constructedValues.Count).IsEqualTo(expected: 2);
        await Assert.That(visibleValues.Count).IsEqualTo(expected: 1);
        await Assert.That(visibleValues[0][index: 2]).IsSameReferenceAs(expected: rowsCellSink.Sample()[index: 12]);
        await Assert.That(constructedValues[1][index: 8]).IsSameReferenceAs(expected: rowsCellSink.Sample()[index: 12]);
    }

    // The report of the control and the list can be from different instants. A report of positions that
    // the list does not have gives the rows that there are.
    [Test]
    public async Task TheRowsOfAWholeListStopAtTheEndOfTheList()
    {
        CellSink<IReadOnlyList<VirtualRow>> rowsCellSink = Cell.CreateSink(initialValue: Rows(count: 12));

        (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
            Make(make: output => output.CreateVirtualItemsSource(rowsCell: rowsCellSink));

        using ViewModelBase owner = viewModel;

        source.RangeReported.Execute(
            parameter: Reported(
                visible: new ItemRange(First: 10, Count: 5),
                constructed: new ItemRange(First: 5, Count: 15)));

        await Assert.That(source.ConstructedRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [5, 6, 7, 8, 9, 10, 11], ordering: CollectionOrdering.Matching);

        await Assert.That(source.VisibleRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [10, 11], ordering: CollectionOrdering.Matching);

        // The list loses rows at its end before the control reports again. The rows that stay are the
        // same objects. Thus, the new rows of the report are the first rows of the old ones, and only
        // the count is different.
        rowsCellSink.Send(value: [.. rowsCellSink.Sample().Take(count: 7)]);

        await Assert.That(source.ConstructedRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [5, 6], ordering: CollectionOrdering.Matching);

        await Assert.That(source.VisibleRowsCell.Sample()).IsEmpty();
    }

    // A place can start before the list, stop at an end, or start after the list. The rows are the
    // positions of the place that the list has. The test gets the expected positions with a filter, and
    // the code gets them with Math.Min and Math.Max.
    [Test]
    [Arguments(12, 0, 5)]
    [Arguments(12, 7, 5)]
    [Arguments(12, 10, 5)]
    [Arguments(12, 12, 5)]
    [Arguments(12, 20, 5)]
    [Arguments(12, -3, 5)]
    [Arguments(12, -10, 5)]
    [Arguments(12, 0, 0)]
    [Arguments(12, 0, 20)]
    [Arguments(0, 0, 5)]
    public async Task TheRowsOfAWholeListAreThePositionsOfThePlaceThatTheListHas(int total, int first, int count)
    {
        (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
            Make(make: output => output.CreateVirtualItemsSource(rowsCell: Cell.Constant(value: Rows(count: total))));

        using ViewModelBase owner = viewModel;

        source.RangeReported.Execute(parameter: Reported(first: first, count: count));

        int[] expected =
        [
            .. Enumerable.Range(start: 0, count: total)
                .Where(predicate: position => position >= first && position < first + count)
        ];

        await Assert.That(source.ConstructedRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: expected, ordering: CollectionOrdering.Matching);

        await Assert.That(source.VisibleRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: expected, ordering: CollectionOrdering.Matching);
    }

    // The rows of a place are a copy. The second calm compares new rows with the rows of its last value.
    // Thus, an owner that changes its list and sends it again gets new rows, and a consumer cannot
    // change the rows.
    [Test]
    public async Task TheRowsOfAWholeListKeepTheRowsOfTheirInstant()
    {
        List<VirtualRow> list = [.. Rows(count: 12)];

        CellSink<IReadOnlyList<VirtualRow>> rowsCellSink =
            Cell.CreateSink<IReadOnlyList<VirtualRow>>(initialValue: list);

        (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
            Make(make: output => output.CreateVirtualItemsSource(rowsCell: rowsCellSink));

        using ViewModelBase owner = viewModel;

        source.RangeReported.Execute(parameter: Reported(first: 2, count: 5));

        IReadOnlyList<VirtualRow> before = source.VisibleRowsCell.Sample();
        VirtualRow first = before[index: 0];
        list[index: 2] = new VirtualRow(Position: 2);

        await Assert.That(source.VisibleRowsCell.Sample()[index: 0]).IsSameReferenceAs(expected: first);

        rowsCellSink.Send(value: list);

        await Assert.That(source.VisibleRowsCell.Sample()[index: 0]).IsSameReferenceAs(expected: list[index: 2]);

        // An array is also an IList<T>, and it accepts the write. Its IsReadOnly is true, thus this test
        // writes and does not read IsReadOnly.
        IList<VirtualRow>? writable = before as IList<VirtualRow>;

        await Assert.That(() => writable?[index: 0] = list[index: 0]).Throws<NotSupportedException>();
    }

    [Test]
    public async Task ACollectionGivesItsCountAndOnlyTheRowsOfTheRangeAtTheirOffset()
    {
        List<int> built = [];

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSource(
                        collection: Collection(total: 100),
                        project: key =>
                        {
                            built.Add(item: key);

                            return new VirtualRow(Position: key);
                        },
                        scrollRequestsStream: Stream.CreateSink<int>()));

        using ViewModelBase owner = viewModel;

        await Assert.That(source.Rows.Value.TotalCount).IsEqualTo(expected: 100);
        await Assert.That(source.Rows.Value.Items).IsEmpty();
        await Assert.That(built).IsEmpty();

        source.RangeReported.Execute(parameter: Reported(first: 10, count: 5));

        await Assert.That(source.Rows.Value.Offset).IsEqualTo(expected: 10);

        await Assert.That(source.Rows.Value.Items.OfType<VirtualRow>().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [10, 11, 12, 13, 14], ordering: CollectionOrdering.Matching);

        await Assert.That(built)
            .IsEquivalentTo(expected: [10, 11, 12, 13, 14], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task ARowThatStaysInTheViewIsNotBuiltAgain()
    {
        List<int> built = [];

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSource(
                        collection: Collection(total: 100),
                        project: key =>
                        {
                            built.Add(item: key);

                            return new VirtualRow(Position: key);
                        },
                        scrollRequestsStream: Stream.CreateSink<int>()));

        using ViewModelBase owner = viewModel;

        source.RangeReported.Execute(parameter: Reported(first: 10, count: 5));
        source.RangeReported.Execute(parameter: Reported(first: 12, count: 5));

        await Assert.That(built)
            .IsEquivalentTo(expected: [10, 11, 12, 13, 14, 15, 16], ordering: CollectionOrdering.Matching);
    }

    // The position of a key comes from the collection. The keys here are not the positions, thus the test
    // can tell the two apart.
    [Test]
    public async Task ARequestByKeyBecomesARequestForThePositionOfTheKey()
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30, 40]),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 30);

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 2, number: 0));

        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 2, Number: 0, Attempt: 0));
        requestsStreamSink.Send(value: 10);

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 0, number: 1));
    }

    [Test]
    public async Task ARequestByAKeyThatTheCollectionDoesNotHaveMakesNoRequest()
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30]),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 25);

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    // One stream adds a key and asks for it. The source finds the key in the collection after the edit,
    // thus the request is for the new last position.
    [Test]
    public async Task ARequestByKeyCanNameAKeyThatTheSameTransactionAdds()
    {
        StreamSink<int> addedStreamSink = Stream.CreateSink<int>();

        ReactiveCollection<int, int, int> collection =
            Collection(
                keys: [10, 20, 30],
                editsStream: addedStreamSink.Map(
                    f: static key => CollectionEdit<int, int, int>.Add(new Item<int, int>(identity: key, state: 0))));

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: collection,
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: addedStreamSink));

        using ViewModelBase owner = viewModel;

        addedStreamSink.Send(value: 40);

        await Assert.That(source.Rows.Value.TotalCount).IsEqualTo(expected: 4);
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 3, number: 0));
    }

    // A removal and a request in one transaction. The position of key 30 is 1 after the removal of key 10.
    // The position from before the removal is 2, which is past the end of the list.
    [Test]
    public async Task ARequestByKeyReadsTheKeysAfterAnEditInTheSameTransaction()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        Transaction.RunVoid(
            action: () =>
            {
                editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(10));
                requestsStreamSink.Send(value: 30);
            });

        await Assert.That(source.Rows.Value.TotalCount).IsEqualTo(expected: 2);
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 1, number: 0));
    }

    // A request waits until the control reports it, and edits of the collection can come first. The
    // request keeps its key. Thus, its position follows the key with the same number, and the removal of
    // the key leaves no request.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ARequestByKeyThatWaitsFollowsItsKey(bool withOnEvicted)
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        ReactiveCollection<int, int, int> collection =
            Collection(keys: Enumerable.Range(start: 0, count: 100), editsStream: editsStreamSink);

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    withOnEvicted
                        ? output.CreateVirtualItemsSourceByKey(
                            collection: collection,
                            project: static key => new VirtualRow(Position: key),
                            onEvicted: static _ => { },
                            scrollRequestsStream: requestsStreamSink)
                        : output.CreateVirtualItemsSourceByKey(
                            collection: collection,
                            project: static key => new VirtualRow(Position: key),
                            scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 50);
        Maybe<ScrollRequest> atTheRequest = source.ScrollRequest.Value;

        foreach (int key in Enumerable.Range(start: 0, count: 10))
        {
            editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(key));
        }

        Maybe<ScrollRequest> afterTheRemovalsBeforeTheKey = source.ScrollRequest.Value;

        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(50));

        await Assert.That(atTheRequest).IsEqualTo(expected: Asked(position: 50, number: 0));
        await Assert.That(afterTheRemovalsBeforeTheKey).IsEqualTo(expected: Asked(position: 40, number: 0));
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    // The request keeps its key while the collection does not have it. The key comes back at the end of the
    // collection, and the request comes back with it.
    [Test]
    public async Task ARequestByKeyIsNoneOnlyWhileTheCollectionDoesNotHaveItsKey()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30, 40], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 20);
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(20));
        Maybe<ScrollRequest> withoutTheKey = source.ScrollRequest.Value;

        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Add(new Item<int, int>(identity: 20, state: 0)));

        await Assert.That(withoutTheKey).IsEqualTo(expected: Maybe<ScrollRequest>.None);
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 3, number: 0));
    }

    // The request reads the keys of the collection, and most edits do not change it. The source sends a
    // value of the request only when the request changes. Each value posts a refresh to the binding thread.
    [Test]
    public async Task AnEditOfTheCollectionThatDoesNotChangeARequestByKeySendsNoValue()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30, 40, 50], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        List<Maybe<ScrollRequest>> values = [];
        using IListener listener = source.ScrollRequest.Cell.Updates().Listen(handler: values.Add);

        // No request waits.
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(50));
        int withNoRequest = values.Count;

        // The key of the request is before the key that leaves, and then after it.
        requestsStreamSink.Send(value: 30);
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(40));
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(10));

        await Assert.That(withNoRequest).IsEqualTo(expected: 0);

        await Assert.That(values)
            .IsEquivalentTo(
                expected: [Asked(position: 2, number: 0), Asked(position: 1, number: 0)],
                ordering: CollectionOrdering.Matching);
    }

    // The control reports the value that it handled, and an edit can move the key before the report
    // arrives. The control then scrolled to a position that is not the position of the key. Thus, the
    // report does not clear the request, and the request gets the next attempt at the position of the key.
    // The new attempt makes the request a value that the control did not handle.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AReportWithAPositionThatTheKeyLeftGivesTheRequestByKeyTheNextAttempt(bool withOnEvicted)
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        ReactiveCollection<int, int, int> collection = Collection(keys: [10, 20, 30, 40], editsStream: editsStreamSink);

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    withOnEvicted
                        ? output.CreateVirtualItemsSourceByKey(
                            collection: collection,
                            project: static key => new VirtualRow(Position: key),
                            onEvicted: static _ => { },
                            scrollRequestsStream: requestsStreamSink)
                        : output.CreateVirtualItemsSourceByKey(
                            collection: collection,
                            project: static key => new VirtualRow(Position: key),
                            scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 30);
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(10));
        Maybe<ScrollRequest> afterTheEdit = source.ScrollRequest.Value;

        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 2, Number: 0, Attempt: 0));
        Maybe<ScrollRequest> afterTheReportOfTheOldPosition = source.ScrollRequest.Value;

        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 1, Number: 0, Attempt: 1));
        Maybe<ScrollRequest> afterTheReportOfTheNewValue = source.ScrollRequest.Value;

        // A refusal uses no number of the sequence of the requests, and a new request has no attempt.
        requestsStreamSink.Send(value: 40);

        await Assert.That(afterTheEdit).IsEqualTo(expected: Asked(position: 1, number: 0));

        await Assert.That(afterTheReportOfTheOldPosition)
            .IsEqualTo(expected: Asked(position: 1, number: 0, attempt: 1));

        await Assert.That(afterTheReportOfTheNewValue).IsEqualTo(expected: Maybe<ScrollRequest>.None);
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 2, number: 1));
    }

    // The request moved before the control read it. The report has the number of the request and the
    // position of the key, thus it clears the request.
    [Test]
    public async Task AReportWithThePositionOfTheKeyClearsARequestByKeyThatMoved()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30, 40], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 30);
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(10));

        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 1, Number: 0, Attempt: 0));

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    // A report that the source refused used its attempt. A second report with that attempt changes nothing
    // and sends no value, also when it has the position of the key.
    [Test]
    public async Task AReportWithTheAttemptFromBeforeARefusalChangesNothing()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30, 40], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 30);
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(10));
        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 2, Number: 0, Attempt: 0));

        List<Maybe<ScrollRequest>> values = [];
        using IListener listener = source.ScrollRequest.Cell.Updates().Listen(handler: values.Add);

        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 1, Number: 0, Attempt: 0));
        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 2, Number: 0, Attempt: 0));

        await Assert.That(source.ScrollRequest.Value)
            .IsEqualTo(expected: Asked(position: 1, number: 0, attempt: 1));

        await Assert.That(values).IsEmpty();
    }

    // The key goes from position 11 to position 10, and the control reports the value from before the
    // edit. The key then leaves and comes back at position 11. A control does not see a value that is
    // equal to the value that it handled as a new request. Thus, with the attempt of the report, the
    // request stays in the graph. The request has the next attempt here, and the control reports it.
    [Test]
    public async Task AKeyThatReturnsToThePositionOfARefusedReportHasARequestWithTheNextAttempt()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(
                            keys: Enumerable.Range(start: 0, count: 12),
                            editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 11);
        Maybe<ScrollRequest> handledByTheControl = source.ScrollRequest.Value;

        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(0));
        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 11, Number: 0, Attempt: 0));
        Maybe<ScrollRequest> afterTheReport = source.ScrollRequest.Value;

        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Add(new Item<int, int>(identity: 100, state: 0)));
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(11));
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Add(new Item<int, int>(identity: 11, state: 0)));
        Maybe<ScrollRequest> afterTheReturn = source.ScrollRequest.Value;

        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 11, Number: 0, Attempt: 1));

        await Assert.That(handledByTheControl).IsEqualTo(expected: Asked(position: 11, number: 0));
        await Assert.That(afterTheReport).IsEqualTo(expected: Asked(position: 10, number: 0, attempt: 1));
        await Assert.That(afterTheReturn).IsEqualTo(expected: Asked(position: 11, number: 0, attempt: 1));
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    // The key has no position while the collection does not have it. Thus, no report clears the request
    // then, and a report with the number of the request gives it the next attempt. The request stays none
    // and the report sends no value. The key comes back at the position of the report, and only the
    // attempt tells the control that it did not handle this value.
    [Test]
    public async Task AReportWhileTheCollectionDoesNotHaveTheKeyGivesTheRequestByKeyTheNextAttempt()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30, 40], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 40);
        Maybe<ScrollRequest> handledByTheControl = source.ScrollRequest.Value;

        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(40));

        List<Maybe<ScrollRequest>> valuesOfTheReport = [];

        using (source.ScrollRequest.Cell.Updates().Listen(handler: valuesOfTheReport.Add))
        {
            source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 3, Number: 0, Attempt: 0));
        }

        Maybe<ScrollRequest> afterTheReport = source.ScrollRequest.Value;

        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Add(new Item<int, int>(identity: 40, state: 0)));

        await Assert.That(handledByTheControl).IsEqualTo(expected: Asked(position: 3, number: 0));
        await Assert.That(afterTheReport).IsEqualTo(expected: Maybe<ScrollRequest>.None);
        await Assert.That(valuesOfTheReport).IsEmpty();
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 3, number: 0, attempt: 1));
    }

    // The action runs inside the transaction of a removal. It sends the report after that transaction,
    // in a transaction of its own. Thus, the source compares the report with the position after the
    // removal, which is 1 for key 30, and refuses the report of position 2.
    [Test]
    public async Task AReportFromInsideTheTransactionOfAnEditIsComparedWithTheKeysAfterTheEdit()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 30);

        Transaction.RunVoid(
            action: () =>
            {
                editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(10));
                source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 2, Number: 0, Attempt: 0));
            });

        await Assert.That(source.ScrollRequest.Value)
            .IsEqualTo(expected: Asked(position: 1, number: 0, attempt: 1));
    }

    // A report that is on its way cannot clear a newer request, also when an edit gives the newer request
    // the position of the report.
    [Test]
    public async Task AReportOfAnOlderRequestByKeyLeavesTheNewerRequest()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30, 40], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 30);
        requestsStreamSink.Send(value: 40);
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(10));

        source.ScrollHandled.Execute(parameter: new ScrollRequest(Position: 2, Number: 0, Attempt: 0));

        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 2, number: 1));
    }

    // Only a key that the collection has makes a request. The source drops a key that the collection does
    // not have. Thus, the key makes no request when the collection gets it after the request. It takes no
    // number, and it does not replace the request that is there.
    [Test]
    public async Task ARequestByAKeyThatTheCollectionDoesNotHaveIsDropped()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(keys: [10, 20, 30], editsStream: editsStreamSink),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: requestsStreamSink));

        using ViewModelBase owner = viewModel;

        requestsStreamSink.Send(value: 25);
        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Add(new Item<int, int>(identity: 25, state: 0)));
        Maybe<ScrollRequest> afterTheKeyArrived = source.ScrollRequest.Value;

        requestsStreamSink.Send(value: 30);
        requestsStreamSink.Send(value: 35);

        await Assert.That(afterTheKeyArrived).IsEqualTo(expected: Maybe<ScrollRequest>.None);
        await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Asked(position: 2, number: 0));
    }

    [Test]
    public async Task ANullArgumentOfTheMethodByKeyIsRefusedAndNamed()
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();
        ReactiveCollection<int, int, int> collection = Collection(total: 1);

        // ReSharper disable NullableWarningSuppressionIsUsed - The null is the input under test.
        Func<int, VirtualRow> noProject = null!;
        ReactiveCollection<int, int, int> noCollection = null!;
        Stream<int> noRequestsStream = null!;
        ViewModelBase.IOutput noOutput = null!;

        // ReSharper restore NullableWarningSuppressionIsUsed

        Exception[] refused =
        [
            Catch(
                action: () => noOutput.CreateVirtualItemsSourceByKey(
                    collection: collection,
                    project: static key => new VirtualRow(Position: key),
                    scrollRequestsStream: requestsStreamSink)),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSourceByKey(
                collection: noCollection,
                project: static key => new VirtualRow(Position: key),
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSourceByKey(
                collection: collection,
                project: noProject,
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSourceByKey(
                collection: collection,
                project: static key => new VirtualRow(Position: key),
                scrollRequestsStream: noRequestsStream)))
        ];

        await Assert.That(refused.Select(selector: static exception => (exception as ArgumentNullException)?.ParamName ?? string.Empty))
            .IsEquivalentTo(
                expected: ["output", "collection", "project", "scrollRequestsStream"],
                ordering: CollectionOrdering.Matching);
    }

    // The caller does not dispose of the rows. The output of the view model does it.
    [Test]
    public async Task DisposingOfTheViewModelReleasesTheRowsThatTheSourceHolds()
    {
        List<int> evicted = [];

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSource(
                        collection: Collection(total: 100),
                        project: static key => new VirtualRow(Position: key),
                        onEvicted: row => evicted.Add(item: row.Position),
                        scrollRequestsStream: Stream.CreateSink<int>()));

        source.RangeReported.Execute(parameter: Reported(first: 10, count: 3));

        await Assert.That(evicted).IsEmpty();

        viewModel.Dispose();

        await Assert.That(evicted.OrderBy(keySelector: static position => position))
            .IsEquivalentTo(expected: [10, 11, 12], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task DisposingOfTheViewModelReleasesTheRowsThatTheSourceByKeyHolds()
    {
        List<int> evicted = [];

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(total: 100),
                        project: static key => new VirtualRow(Position: key),
                        onEvicted: row => evicted.Add(item: row.Position),
                        scrollRequestsStream: Stream.CreateSink<int>()));

        source.RangeReported.Execute(parameter: Reported(first: 10, count: 3));

        await Assert.That(evicted).IsEmpty();

        viewModel.Dispose();

        await Assert.That(evicted.OrderBy(keySelector: static position => position))
            .IsEquivalentTo(expected: [10, 11, 12], ordering: CollectionOrdering.Matching);
    }

    // The overloads without onEvicted give the map the retained count. The slice moves from the first
    // three keys to three other keys and back. With three keys retained, the map keeps the first rows.
    // With none, it removes them, and builds them again.
    [Test]
    [Arguments(false, 3, 1)]
    [Arguments(false, 0, 2)]
    [Arguments(true, 3, 1)]
    [Arguments(true, 0, 2)]
    public async Task AnOverloadWithoutOnEvictedGivesTheMapTheRetainedCount(
        bool byKey,
        int retainedBeyondTheView,
        int buildsOfTheFirstKey)
    {
        List<int> built = [];

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    byKey
                        ? output.CreateVirtualItemsSourceByKey(
                            collection: Collection(total: 100),
                            project: Project,
                            scrollRequestsStream: Stream.CreateSink<int>(),
                            retainedBeyondTheView: retainedBeyondTheView)
                        : output.CreateVirtualItemsSource(
                            collection: Collection(total: 100),
                            project: Project,
                            scrollRequestsStream: Stream.CreateSink<int>(),
                            retainedBeyondTheView: retainedBeyondTheView));

        source.RangeReported.Execute(parameter: Reported(first: 0, count: 3));
        source.RangeReported.Execute(parameter: Reported(first: 10, count: 3));
        source.RangeReported.Execute(parameter: Reported(first: 0, count: 3));

        await Assert.That(built.Count(predicate: static key => key == 0)).IsEqualTo(expected: buildsOfTheFirstKey);

        viewModel.Dispose();

        return;

        VirtualRow Project(int key)
        {
            built.Add(item: key);

            return new VirtualRow(Position: key);
        }
    }

    // The overloads with onEvicted give the map the retained count. The slice moves away from the first
    // three keys. With none retained, the map removes their rows and gives each to onEvicted. With three
    // retained, it keeps them. No control is necessary: the report is the only input.
    [Test]
    [Arguments(false, 0, 3)]
    [Arguments(false, 3, 0)]
    [Arguments(true, 0, 3)]
    [Arguments(true, 3, 0)]
    public async Task AnOverloadWithOnEvictedGivesTheMapTheRetainedCount(
        bool byKey,
        int retainedBeyondTheView,
        int evictedRows)
    {
        List<int> evicted = [];

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    byKey
                        ? output.CreateVirtualItemsSourceByKey(
                            collection: Collection(total: 100),
                            project: static key => new VirtualRow(Position: key),
                            onEvicted: row => evicted.Add(item: row.Position),
                            scrollRequestsStream: Stream.CreateSink<int>(),
                            retainedBeyondTheView: retainedBeyondTheView)
                        : output.CreateVirtualItemsSource(
                            collection: Collection(total: 100),
                            project: static key => new VirtualRow(Position: key),
                            onEvicted: row => evicted.Add(item: row.Position),
                            scrollRequestsStream: Stream.CreateSink<int>(),
                            retainedBeyondTheView: retainedBeyondTheView));

        source.RangeReported.Execute(parameter: Reported(first: 0, count: 3));
        source.RangeReported.Execute(parameter: Reported(first: 10, count: 3));

        // Dispose releases each row that is left, thus the test reads the rows before it.
        int[] evictedBeforeDispose = [.. evicted.OrderBy(keySelector: static position => position)];

        viewModel.Dispose();

        await Assert.That(evictedBeforeDispose)
            .IsEquivalentTo(
                expected: Enumerable.Range(start: 0, count: evictedRows),
                ordering: CollectionOrdering.Matching);
    }

    // The control wants rows for positions after the end of the list. The slice has those positions,
    // thus the row of a key that the collection gets there comes in the value that has the new count.
    [Test]
    public async Task ARowAtAPositionThatTheControlWantsAfterTheEndComesWithTheCount()
    {
        StreamSink<CollectionEdit<int, int, int>> editsStreamSink = Stream.CreateSink<CollectionEdit<int, int, int>>();

        ReactiveCollection<int, int, int> collection =
            ReactiveCollection<int, int, int>.Create(
                keySelector: static identity => identity,
                initialItems:
                [
                    .. Enumerable.Range(start: 0, count: 5)
                        .Select(selector: static key => new Item<int, int>(identity: key, state: 0))
                ],
                editsStreamSink);

        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: output =>
                    output.CreateVirtualItemsSource(
                        collection: collection,
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: Stream.CreateSink<int>()));

        using ViewModelBase owner = viewModel;

        source.RangeReported.Execute(parameter: Reported(first: 0, count: 5) with { Ahead = 2 });

        List<VirtualRows> values = [];
        IListener listener = source.Rows.Cell.Updates().Listen(handler: values.Add);

        editsStreamSink.Send(value: CollectionEdit<int, int, int>.Add(new Item<int, int>(identity: 5, state: 0)));
        listener.Dispose();

        await Assert.That(values.Count).IsEqualTo(expected: 1);
        await Assert.That(values[0].TotalCount).IsEqualTo(expected: 6);

        await Assert.That(values[0].Items.OfType<VirtualRow>().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [0, 1, 2, 3, 4, 5], ordering: CollectionOrdering.Matching);
    }

    // The control also reports when only the positions that show change. The slice is the same then.
    [Test]
    public async Task AReportThatChangesOnlyThePositionsThatShowBringsNoRows()
    {
        (IVirtualItemsSource source, ViewModelBase viewModel) =
            Make(
                make: static output =>
                    output.CreateVirtualItemsSource(
                        collection: Collection(total: 100),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: Stream.CreateSink<int>()));

        using ViewModelBase owner = viewModel;

        ItemRange constructed = new(First: 5, Count: 15);

        source.RangeReported.Execute(
            parameter: Reported(visible: new ItemRange(First: 10, Count: 5), constructed: constructed));

        List<VirtualRows> values = [];
        IListener listener = source.Rows.Cell.Updates().Listen(handler: values.Add);

        // A different row shows, and then a different amount of a row.
        ReportedRange next = Reported(visible: new ItemRange(First: 11, Count: 5), constructed: constructed);
        source.RangeReported.Execute(parameter: next);
        source.RangeReported.Execute(parameter: next with { FirstVisibilityAmount = 0.5 });
        listener.Dispose();

        await Assert.That(values).IsEmpty();
    }

    // The source of a collection has the type of the rows. The view model reads the report of the
    // control, the rows that the control wants, and the rows that show.
    [Test]
    public async Task ACollectionSourceGivesTheViewModelTheReportAndItsRows()
    {
        (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
            Make(
                make: static output =>
                    output.CreateVirtualItemsSource(
                        collection: Collection(total: 100),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: Stream.CreateSink<int>()));

        (IVirtualItemsSource<VirtualRow> keySource, ViewModelBase keyViewModel) =
            Make(
                make: static output =>
                    output.CreateVirtualItemsSourceByKey(
                        collection: Collection(total: 100),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: Stream.CreateSink<int>()));

        using ViewModelBase owner = viewModel;
        using ViewModelBase keyOwner = keyViewModel;

        ReportedRange reported =
            new(
                Visible: new ItemRange(First: 10, Count: 5),
                Constructed: new ItemRange(First: 5, Count: 15),
                FirstVisibilityAmount: 0.25,
                LastVisibilityAmount: 0.75);

        source.RangeReported.Execute(parameter: reported);
        keySource.RangeReported.Execute(parameter: reported);

        await Assert.That(source.ReportedCell.Sample()).IsEqualTo(expected: reported);
        await Assert.That(keySource.ReportedCell.Sample()).IsEqualTo(expected: reported);
        await Assert.That(source.FirstVisibilityAmountCell.Sample()).IsEqualTo(expected: 0.25);
        await Assert.That(source.LastVisibilityAmountCell.Sample()).IsEqualTo(expected: 0.75);
        await Assert.That(keySource.FirstVisibilityAmountCell.Sample()).IsEqualTo(expected: 0.25);
        await Assert.That(keySource.LastVisibilityAmountCell.Sample()).IsEqualTo(expected: 0.75);

        // The constructed rows are the list that the control gets, and not a copy.
        await Assert.That(source.ConstructedRowsCell.Sample()).IsSameReferenceAs(expected: source.Rows.Value.Items);

        await Assert.That(source.ConstructedRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: Enumerable.Range(start: 5, count: 15), ordering: CollectionOrdering.Matching);

        await Assert.That(source.VisibleRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [10, 11, 12, 13, 14], ordering: CollectionOrdering.Matching);

        await Assert.That(keySource.VisibleRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [10, 11, 12, 13, 14], ordering: CollectionOrdering.Matching);
    }

    // The control reports at each step of a scroll. The rows that show change only when a different
    // row shows.
    [Test]
    public async Task TheRowsThatShowChangeOnlyWhenADifferentRowShows()
    {
        (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
            Make(
                make: static output =>
                    output.CreateVirtualItemsSource(
                        collection: Collection(total: 100),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: Stream.CreateSink<int>()));

        using ViewModelBase owner = viewModel;

        ItemRange visible = new(First: 10, Count: 5);

        source.RangeReported.Execute(
            parameter: Reported(visible: visible, constructed: new ItemRange(First: 5, Count: 15)));

        List<IReadOnlyList<VirtualRow>> values = [];
        List<double> amounts = [];
        List<double> lastAmounts = [];
        IListener listener = source.VisibleRowsCell.Updates().Listen(handler: values.Add);
        IListener amountListener = source.FirstVisibilityAmountCell.Updates().Listen(handler: amounts.Add);
        IListener lastAmountListener = source.LastVisibilityAmountCell.Updates().Listen(handler: lastAmounts.Add);

        // A different amount of the first row shows. The cell of the amount changes, and the rows do not.
        source.RangeReported.Execute(
            parameter: Reported(visible: visible, constructed: new ItemRange(First: 5, Count: 15)) with
            {
                FirstVisibilityAmount = 0.5
            });

        // The slice moves, and the rows that show stay. The amount is the same number.
        source.RangeReported.Execute(
            parameter: Reported(visible: visible, constructed: new ItemRange(First: 4, Count: 17)) with
            {
                FirstVisibilityAmount = 0.5
            });

        await Assert.That(values).IsEmpty();
        await Assert.That(amounts).IsEquivalentTo(expected: [0.5], ordering: CollectionOrdering.Matching);
        await Assert.That(lastAmounts).IsEmpty();

        // A different row shows.
        source.RangeReported.Execute(
            parameter: Reported(
                visible: new ItemRange(First: 11, Count: 5),
                constructed: new ItemRange(First: 4, Count: 17)));

        listener.Dispose();
        amountListener.Dispose();
        lastAmountListener.Dispose();

        await Assert.That(values.Count).IsEqualTo(expected: 1);

        await Assert.That(values[0].Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [11, 12, 13, 14, 15], ordering: CollectionOrdering.Matching);
    }

    // The report of the control and the rows of the slice can be from different instants. A report of
    // positions that the rows do not have gives the rows that there are.
    [Test]
    public async Task TheRowsThatShowStopAtTheRowsThatTheSourceHas()
    {
        (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
            Make(
                make: static output =>
                    output.CreateVirtualItemsSource(
                        collection: Collection(total: 12),
                        project: static key => new VirtualRow(Position: key),
                        scrollRequestsStream: Stream.CreateSink<int>()));

        using ViewModelBase owner = viewModel;

        source.RangeReported.Execute(
            parameter: Reported(
                visible: new ItemRange(First: 10, Count: 5),
                constructed: new ItemRange(First: 5, Count: 15)));

        await Assert.That(source.VisibleRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [10, 11], ordering: CollectionOrdering.Matching);

        // A view model can make a report in a test, and the positions that show can start before the
        // rows. Positions 3 and 4 have no row then.
        source.RangeReported.Execute(
            parameter: Reported(
                visible: new ItemRange(First: 3, Count: 5),
                constructed: new ItemRange(First: 5, Count: 7)));

        await Assert.That(source.VisibleRowsCell.Sample().Select(selector: static row => row.Position))
            .IsEquivalentTo(expected: [5, 6, 7], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task ANullArgumentIsRefusedAndNamed()
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();
        ReactiveCollection<int, int, int> collection = Collection(total: 1);
        StreamSink<ReportedRange> reportsStreamSink = Stream.CreateSink<ReportedRange>();
        Cell<IReadOnlyList<VirtualRow>> wholeListCell = Cell.Constant<IReadOnlyList<VirtualRow>>([]);

        // The nulls are typed variables and not arguments with a null-forgiving operator, which the
        // named argument order check of MorseCode.Analyzers cannot place in the middle of a call.
        // ReSharper disable NullableWarningSuppressionIsUsed - The null is the input under test.
        Func<int, VirtualRow> noProject = null!;
        ReactiveCollection<int, int, int> noCollection = null!;
        Cell<VirtualRows> noRowsCell = null!;
        StreamSink<ReportedRange> noReportsStreamSink = null!;
        Stream<int> noRequestsStream = null!;
        ViewModelBase.IOutput noOutput = null!;
        Cell<IReadOnlyList<VirtualRow>> noWholeListCell = null!;

        // ReSharper restore NullableWarningSuppressionIsUsed

        // Each call has one null, which is the input under test: the method must refuse it at run time.
        // The output closes when the view model is built, so the calls that need a live one run inside Make.
        Exception[] refused =
        [
            Catch(
                action: () => noOutput.CreateVirtualItemsSource(
                    collection: collection,
                    project: static key => new VirtualRow(Position: key),
                    scrollRequestsStream: requestsStreamSink)),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                collection: noCollection,
                project: static key => new VirtualRow(Position: key),
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                collection: collection,
                project: noProject,
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                collection: collection,
                project: static key => new VirtualRow(Position: key),
                scrollRequestsStream: noRequestsStream))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                rowsCell: noRowsCell,
                reportedRangesStreamSink: reportsStreamSink,
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                rowsCell: Cell.Constant(VirtualRows.Empty),
                reportedRangesStreamSink: noReportsStreamSink,
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => noOutput.CreateVirtualItemsSource(rowsCell: wholeListCell)),
            Catch(
                action: () =>
                    MakeAndRefuse(make: output => output.CreateVirtualItemsSource(rowsCell: noWholeListCell)))
        ];

        await Assert.That(refused.Select(selector: static exception => (exception as ArgumentNullException)?.ParamName ?? string.Empty))
            .IsEquivalentTo(
                expected:
                [
                    "output", "collection", "project", "scrollRequestsStream", "rowsCell", "reportedRangesStreamSink",
                    "output", "rowsCell"
                ],
                ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task ANullArgumentOfAnOverloadWithOnEvictedIsRefusedAndNamed()
    {
        StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();
        ReactiveCollection<int, int, int> collection = Collection(total: 1);

        // ReSharper disable NullableWarningSuppressionIsUsed - The null is the input under test.
        Func<int, VirtualRow> noProject = null!;
        Action<VirtualRow> noOnEvicted = null!;
        ReactiveCollection<int, int, int> noCollection = null!;
        Stream<int> noRequestsStream = null!;
        ViewModelBase.IOutput noOutput = null!;

        // ReSharper restore NullableWarningSuppressionIsUsed

        Exception[] refused =
        [
            Catch(
                action: () => noOutput.CreateVirtualItemsSource(
                    collection: collection,
                    project: static key => new VirtualRow(Position: key),
                    onEvicted: static _ => { },
                    scrollRequestsStream: requestsStreamSink)),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                collection: noCollection,
                project: static key => new VirtualRow(Position: key),
                onEvicted: static _ => { },
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                collection: collection,
                project: noProject,
                onEvicted: static _ => { },
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                collection: collection,
                project: static key => new VirtualRow(Position: key),
                onEvicted: noOnEvicted,
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSource(
                collection: collection,
                project: static key => new VirtualRow(Position: key),
                onEvicted: static _ => { },
                scrollRequestsStream: noRequestsStream))),
            Catch(
                action: () => noOutput.CreateVirtualItemsSourceByKey(
                    collection: collection,
                    project: static key => new VirtualRow(Position: key),
                    onEvicted: static _ => { },
                    scrollRequestsStream: requestsStreamSink)),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSourceByKey(
                collection: noCollection,
                project: static key => new VirtualRow(Position: key),
                onEvicted: static _ => { },
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSourceByKey(
                collection: collection,
                project: noProject,
                onEvicted: static _ => { },
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSourceByKey(
                collection: collection,
                project: static key => new VirtualRow(Position: key),
                onEvicted: noOnEvicted,
                scrollRequestsStream: requestsStreamSink))),
            Catch(action: () => MakeAndRefuse(make: output => output.CreateVirtualItemsSourceByKey(
                collection: collection,
                project: static key => new VirtualRow(Position: key),
                onEvicted: static _ => { },
                scrollRequestsStream: noRequestsStream)))
        ];

        await Assert.That(refused.Select(selector: static exception => (exception as ArgumentNullException)?.ParamName ?? string.Empty))
            .IsEquivalentTo(
                expected:
                [
                    "output", "collection", "project", "onEvicted", "scrollRequestsStream",
                    "output", "collection", "project", "onEvicted", "scrollRequestsStream"
                ],
                ordering: CollectionOrdering.Matching);
    }

    private static Maybe<ScrollRequest> Asked(int position, long number, int attempt = 0) =>
        Maybe<ScrollRequest>.Some(
            value: new ScrollRequest(Position: position, Number: number, Attempt: attempt));

    // A report of a control with no positions on each side: it wants rows for the positions that show.
    private static ReportedRange Reported(int first, int count) =>
        Reported(
            visible: new ItemRange(First: first, Count: count),
            constructed: new ItemRange(First: first, Count: count));

    // A report in which each row that shows is there in full.
    private static ReportedRange Reported(ItemRange visible, ItemRange constructed) =>
        new(Visible: visible, Constructed: constructed, FirstVisibilityAmount: 1.0, LastVisibilityAmount: 1.0);

    // The value that the construction returns carries the result and the view model out.
    private static (T Result, ViewModelBase ViewModel) Make<T>(Func<ViewModelBase.IOutput, T> make) =>
        ViewModelBase.CreateBase(
            bindingScheduler: BindingScheduler.Immediate,
            continuation: (output, construct) =>
                construct.Construct(constructor: viewModelBase => (make(output), viewModelBase)));

    // The exception of the make function leaves the construction, and the base releases its registrations.
    private static void MakeAndRefuse(Func<ViewModelBase.IOutput, IVirtualItemsSource> make) =>
        Make(make: make).ViewModel.Dispose();

    // A list that has all of its rows. The row of a position has that position.
    private static IReadOnlyList<VirtualRow> Rows(int count) =>
    [
        .. Enumerable.Range(start: 0, count: count)
            .Select(selector: static position => new VirtualRow(Position: position))
    ];

    // The same rows in a new list, with a new object for the row of one position.
    private static IReadOnlyList<VirtualRow> WithANewRowAt(IEnumerable<VirtualRow> rows, int position) =>
        [.. rows.Select(selector: row => row.Position == position ? new VirtualRow(Position: position) : row)];

    private static ReactiveCollection<int, int, int> Collection(int total) =>
        Collection(keys: Enumerable.Range(start: 0, count: total));

    private static ReactiveCollection<int, int, int> Collection(IEnumerable<int> keys) =>
        Collection(keys: keys, editsStream: Stream.CreateSink<CollectionEdit<int, int, int>>());

    private static ReactiveCollection<int, int, int> Collection(
        IEnumerable<int> keys,
        Stream<CollectionEdit<int, int, int>> editsStream) =>
        ReactiveCollection<int, int, int>.Create(
            keySelector: static identity => identity,
            initialItems: [.. keys.Select(selector: static key => new Item<int, int>(identity: key, state: 0))],
            editsStream);

    private static Exception Catch(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            return exception;
        }

        throw new InvalidOperationException(message: "The action did not throw an exception.");
    }
}
