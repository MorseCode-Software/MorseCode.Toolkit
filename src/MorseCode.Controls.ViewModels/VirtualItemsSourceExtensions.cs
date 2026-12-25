using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using JetBrains.Annotations;
using MorseCode.Mvvm;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Collections;
using SodaFlow.Functional;

namespace MorseCode.Controls.ViewModels;

/// <summary>
///     Makes the <see cref="IVirtualItemsSource" /> that a view model gives to a
///     <c>VirtualizingItemsControl</c>.
/// </summary>
[PublicAPI]
public static class VirtualItemsSourceExtensions
{
    /// <summary>
    ///     Makes the source of a collection. A <c>Slice</c> of the collection follows the range that the
    ///     control wants rows for, and a <c>Map</c> after it builds a row for each key in the slice. This
    ///     overload releases nothing when the map removes a row. For rows that hold resources, such as
    ///     bindables, use the overload that takes <c>onEvicted</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The count of the control is the number of keys in the collection. The count, the rows,
    ///         and their offset always agree.
    ///     </para>
    ///     <para>
    ///         <see cref="IVirtualItemsSource.ScrollRequest" /> is none at first. Each position on
    ///         <paramref name="scrollRequestsStream" /> makes it a request for that position, with the next
    ///         number. A report of the control clears the request only if it is the request that is
    ///         there now. Each value on <paramref name="clearsStream" /> sets the request to none.
    ///     </para>
    ///     <para>
    ///         The <c>Map</c> keeps a row for a key that left the slice until more than
    ///         <paramref name="retainedBeyondTheView" /> keys have left. Then it removes the row of the
    ///         oldest. When you dispose of the view model, the output disposes of the map.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the keys of the collection.</typeparam>
    /// <typeparam name="TIdentity">The type of the immutable part of an item.</typeparam>
    /// <typeparam name="TState">The type of the mutable part of an item.</typeparam>
    /// <typeparam name="TRow">
    ///     The type of the row for a key.
    /// </typeparam>
    /// <param name="output">The output of the view model. The source uses its factory, and the output disposes of the map.</param>
    /// <param name="collection">The collection to show.</param>
    /// <param name="project">Builds the row for a key. It runs one time for each key that the map keeps.</param>
    /// <param name="scrollRequestsStream">The positions to scroll to.</param>
    /// <param name="clearsStream">The events that withdraw a request that the control did not use yet. None by default.</param>
    /// <param name="retainedBeyondTheView">The number of keys that left the slice, for which the map keeps a row.</param>
    /// <returns>
    ///     The source. Expose it on the view model as an <see cref="IVirtualItemsSource" />, and bind
    ///     <c>VirtualizingItemsControl.Source</c> to it. The view model reads its rows from it.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="output" />, <paramref name="collection" />, <paramref name="project" />,
    ///     or <paramref name="scrollRequestsStream" /> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="retainedBeyondTheView" /> is negative.
    /// </exception>
    public static IVirtualItemsSource<TRow> CreateVirtualItemsSource<TKey, TIdentity, TState, TRow>(
        this ViewModelBase.IOutput output,
        ReactiveCollection<TKey, TIdentity, TState> collection,
        Func<TKey, TRow> project,
        Stream<int> scrollRequestsStream,
        Stream<Unit>? clearsStream = null,
        int retainedBeyondTheView = MappedItems.DefaultRetainedBeyondTheView)
        where TKey : notnull
        where TIdentity : notnull
        where TRow : class
    {
        Argument.ThrowIfNull(argument: output, paramName: nameof(output));
        Argument.ThrowIfNull(argument: collection, paramName: nameof(collection));
        Argument.ThrowIfNull(argument: project, paramName: nameof(project));
        Argument.ThrowIfNull(argument: scrollRequestsStream, paramName: nameof(scrollRequestsStream));

        return Create(
            output: output,
            collection: collection,
            scroll: ByPosition(scrollRequestsStream: scrollRequestsStream, clearsStream: clearsStream),
            map: slice => slice.Map(project: project, retainedBeyondTheView: retainedBeyondTheView));
    }

    /// <summary>
    ///     Makes the source of a collection. A <c>Slice</c> of the collection follows the range that the
    ///     control wants rows for, and a <c>Map</c> after it builds a row for each key in the slice.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The count of the control is the number of keys in the collection. The count, the rows,
    ///         and their offset always agree.
    ///     </para>
    ///     <para>
    ///         <see cref="IVirtualItemsSource.ScrollRequest" /> is none at first. Each position on
    ///         <paramref name="scrollRequestsStream" /> makes it a request for that position, with the next
    ///         number. A report of the control clears the request only if it is the request that is
    ///         there now. Each value on <paramref name="clearsStream" /> sets the request to none.
    ///     </para>
    ///     <para>
    ///         The <c>Map</c> keeps a row for a key that left the slice until more than
    ///         <paramref name="retainedBeyondTheView" /> keys have left. Then it calls
    ///         <paramref name="onEvicted" /> for the oldest. When you dispose of the view model, the output
    ///         releases the rows that are still in use.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the keys of the collection.</typeparam>
    /// <typeparam name="TIdentity">The type of the immutable part of an item.</typeparam>
    /// <typeparam name="TState">The type of the mutable part of an item.</typeparam>
    /// <typeparam name="TRow">
    ///     The type of the row for a key.
    /// </typeparam>
    /// <param name="output">The output of the view model. The source uses its factory, and the output releases the rows.</param>
    /// <param name="collection">The collection to show.</param>
    /// <param name="project">Builds the row for a key. It runs one time for each key that the map keeps.</param>
    /// <param name="onEvicted">Receives a row that the map removed. Release its resources here.</param>
    /// <param name="scrollRequestsStream">The positions to scroll to.</param>
    /// <param name="clearsStream">The events that withdraw a request that the control did not use yet. None by default.</param>
    /// <param name="retainedBeyondTheView">The number of keys that left the slice, for which the map keeps a row.</param>
    /// <returns>
    ///     The source. Expose it on the view model as an <see cref="IVirtualItemsSource" />, and bind
    ///     <c>VirtualizingItemsControl.Source</c> to it. The view model reads its rows from it.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="output" />, <paramref name="collection" />, <paramref name="project" />,
    ///     <paramref name="onEvicted" />, or <paramref name="scrollRequestsStream" /> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="retainedBeyondTheView" /> is negative.
    /// </exception>
    public static IVirtualItemsSource<TRow> CreateVirtualItemsSource<TKey, TIdentity, TState, TRow>(
        this ViewModelBase.IOutput output,
        ReactiveCollection<TKey, TIdentity, TState> collection,
        Func<TKey, TRow> project,
        Action<TRow> onEvicted,
        Stream<int> scrollRequestsStream,
        Stream<Unit>? clearsStream = null,
        int retainedBeyondTheView = MappedItems.DefaultRetainedBeyondTheView)
        where TKey : notnull
        where TIdentity : notnull
        where TRow : class
    {
        Argument.ThrowIfNull(argument: output, paramName: nameof(output));
        Argument.ThrowIfNull(argument: collection, paramName: nameof(collection));
        Argument.ThrowIfNull(argument: project, paramName: nameof(project));
        Argument.ThrowIfNull(argument: onEvicted, paramName: nameof(onEvicted));
        Argument.ThrowIfNull(argument: scrollRequestsStream, paramName: nameof(scrollRequestsStream));

        return Create(
            output: output,
            collection: collection,
            scroll: ByPosition(scrollRequestsStream: scrollRequestsStream, clearsStream: clearsStream),
            map: slice =>
                slice.Map(project: project, onEvicted: onEvicted, retainedBeyondTheView: retainedBeyondTheView));
    }

    // The method by key has its own name. A collection with keys of type int would make an overload by position
    // and an overload by key the same method.
    /// <summary>
    ///     Makes the source of a collection, as
    ///     <see cref="CreateVirtualItemsSource{TKey,TIdentity,TState,TRow}(ViewModelBase.IOutput,ReactiveCollection{TKey,TIdentity,TState},Func{TKey,TRow},Stream{int},Stream{Unit},int)" />
    ///     does, with scroll requests by key and not by position. This overload releases nothing when the
    ///     map removes a row. For rows that hold resources, such as bindables, use the overload that takes
    ///     <c>onEvicted</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The source keeps the key of a request, and the position of the request is the
    ///         position of that key in the collection. Thus, the view model does not keep positions,
    ///         which move when the collection changes. While a request waits for the control, its
    ///         position follows the key and its number stays. While the collection does not have
    ///         the key, the request is none.
    ///     </para>
    ///     <para>
    ///         When an edit moves the key after the control scrolled, and before the report of the
    ///         control, the request stays. It keeps its number and gets the next attempt. Thus, the
    ///         control scrolls again, to the position of the key, unless the user scrolled away.
    ///     </para>
    ///     <para>
    ///         The source reads the keys after the edits of the transaction of the request. Thus, a
    ///         request can name a key that the same transaction adds. A key that the collection does
    ///         not have after the transaction makes no request.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the keys of the collection.</typeparam>
    /// <typeparam name="TIdentity">The type of the immutable part of an item.</typeparam>
    /// <typeparam name="TState">The type of the mutable part of an item.</typeparam>
    /// <typeparam name="TRow">
    ///     The type of the row for a key.
    /// </typeparam>
    /// <param name="output">The output of the view model. The source uses its factory, and the output disposes of the map.</param>
    /// <param name="collection">The collection to show.</param>
    /// <param name="project">Builds the row for a key. It runs one time for each key that the map keeps.</param>
    /// <param name="scrollRequestsStream">The keys to scroll to.</param>
    /// <param name="clearsStream">The events that withdraw a request that the control did not use yet. None by default.</param>
    /// <param name="retainedBeyondTheView">The number of keys that left the slice, for which the map keeps a row.</param>
    /// <returns>
    ///     The source. Expose it on the view model as an <see cref="IVirtualItemsSource" />, and bind
    ///     <c>VirtualizingItemsControl.Source</c> to it. The view model reads its rows from it.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="output" />, <paramref name="collection" />, <paramref name="project" />,
    ///     or <paramref name="scrollRequestsStream" /> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="retainedBeyondTheView" /> is negative.
    /// </exception>
    public static IVirtualItemsSource<TRow> CreateVirtualItemsSourceByKey<TKey, TIdentity, TState, TRow>(
        this ViewModelBase.IOutput output,
        ReactiveCollection<TKey, TIdentity, TState> collection,
        Func<TKey, TRow> project,
        Stream<TKey> scrollRequestsStream,
        Stream<Unit>? clearsStream = null,
        int retainedBeyondTheView = MappedItems.DefaultRetainedBeyondTheView)
        where TKey : notnull
        where TIdentity : notnull
        where TRow : class
    {
        Argument.ThrowIfNull(argument: output, paramName: nameof(output));
        Argument.ThrowIfNull(argument: collection, paramName: nameof(collection));
        Argument.ThrowIfNull(argument: project, paramName: nameof(project));
        Argument.ThrowIfNull(argument: scrollRequestsStream, paramName: nameof(scrollRequestsStream));

        return Create(
            output: output,
            collection: collection,
            scroll: ByKey(
                scrollRequestsStream: scrollRequestsStream,
                clearsStream: clearsStream,
                collection: collection),
            map: slice => slice.Map(project: project, retainedBeyondTheView: retainedBeyondTheView));
    }

    /// <summary>
    ///     Makes the source of a collection, as
    ///     <see cref="CreateVirtualItemsSource{TKey,TIdentity,TState,TRow}(ViewModelBase.IOutput,ReactiveCollection{TKey,TIdentity,TState},Func{TKey,TRow},Action{TRow},Stream{int},Stream{Unit},int)" />
    ///     does, with scroll requests by key and not by position.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The source keeps the key of a request, and the position of the request is the
    ///         position of that key in the collection. Thus, the view model does not keep positions,
    ///         which move when the collection changes. While a request waits for the control, its
    ///         position follows the key and its number stays. While the collection does not have
    ///         the key, the request is none.
    ///     </para>
    ///     <para>
    ///         When an edit moves the key after the control scrolled, and before the report of the
    ///         control, the request stays. It keeps its number and gets the next attempt. Thus, the
    ///         control scrolls again, to the position of the key, unless the user scrolled away.
    ///     </para>
    ///     <para>
    ///         The source reads the keys after the edits of the transaction of the request. Thus, a
    ///         request can name a key that the same transaction adds. A key that the collection does
    ///         not have after the transaction makes no request.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the keys of the collection.</typeparam>
    /// <typeparam name="TIdentity">The type of the immutable part of an item.</typeparam>
    /// <typeparam name="TState">The type of the mutable part of an item.</typeparam>
    /// <typeparam name="TRow">
    ///     The type of the row for a key.
    /// </typeparam>
    /// <param name="output">The output of the view model. The source uses its factory, and the output releases the rows.</param>
    /// <param name="collection">The collection to show.</param>
    /// <param name="project">Builds the row for a key. It runs one time for each key that the map keeps.</param>
    /// <param name="onEvicted">Receives a row that the map removed. Release its resources here.</param>
    /// <param name="scrollRequestsStream">The keys to scroll to.</param>
    /// <param name="clearsStream">The events that withdraw a request that the control did not use yet. None by default.</param>
    /// <param name="retainedBeyondTheView">The number of keys that left the slice, for which the map keeps a row.</param>
    /// <returns>
    ///     The source. Expose it on the view model as an <see cref="IVirtualItemsSource" />, and bind
    ///     <c>VirtualizingItemsControl.Source</c> to it. The view model reads its rows from it.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="output" />, <paramref name="collection" />, <paramref name="project" />,
    ///     <paramref name="onEvicted" />, or <paramref name="scrollRequestsStream" /> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="retainedBeyondTheView" /> is negative.
    /// </exception>
    public static IVirtualItemsSource<TRow> CreateVirtualItemsSourceByKey<TKey, TIdentity, TState, TRow>(
        this ViewModelBase.IOutput output,
        ReactiveCollection<TKey, TIdentity, TState> collection,
        Func<TKey, TRow> project,
        Action<TRow> onEvicted,
        Stream<TKey> scrollRequestsStream,
        Stream<Unit>? clearsStream = null,
        int retainedBeyondTheView = MappedItems.DefaultRetainedBeyondTheView)
        where TKey : notnull
        where TIdentity : notnull
        where TRow : class
    {
        Argument.ThrowIfNull(argument: output, paramName: nameof(output));
        Argument.ThrowIfNull(argument: collection, paramName: nameof(collection));
        Argument.ThrowIfNull(argument: project, paramName: nameof(project));
        Argument.ThrowIfNull(argument: onEvicted, paramName: nameof(onEvicted));
        Argument.ThrowIfNull(argument: scrollRequestsStream, paramName: nameof(scrollRequestsStream));

        return Create(
            output: output,
            collection: collection,
            scroll: ByKey(
                scrollRequestsStream: scrollRequestsStream,
                clearsStream: clearsStream,
                collection: collection),
            map: slice =>
                slice.Map(project: project, onEvicted: onEvicted, retainedBeyondTheView: retainedBeyondTheView));
    }

    /// <summary>
    ///     Makes the source from a cell and a sink that the view model already has. Use this when the
    ///     rows do not come from a <c>ReactiveCollection</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The view model holds what the control reports on <paramref name="reportedRangesStreamSink" />,
    ///         with <see cref="ReportedRange.Empty" /> as the first value, and answers in
    ///         <paramref name="rowsCell" />. Make the count, the rows, and their offset from one cell, so
    ///         that they always agree.
    ///     </para>
    ///     <para>
    ///         Build rows for <see cref="ReportedRange.Constructed" />. That range is inside the list
    ///         as the control knew it at the report, and the count can be different by then. Thus,
    ///         stop at the count of the view model.
    ///     </para>
    ///     <para>
    ///         The control reports at each step of a scroll, because the amount of a row that shows
    ///         changes then. Calm <see cref="ReportedRange.Constructed" /> before the rows are built
    ///         from it. If not, each step builds the rows again.
    ///     </para>
    /// </remarks>
    /// <param name="output">The output of the view model. The source makes its values with the factory of the output.</param>
    /// <param name="rowsCell">The rows for some of the positions, with the position of the first and the number of positions in the whole list.</param>
    /// <param name="reportedRangesStreamSink">The sink that receives each report of the control.</param>
    /// <param name="scrollRequestsStream">The positions to scroll to.</param>
    /// <param name="clearsStream">The events that withdraw a request that the control did not use yet. None by default.</param>
    /// <returns>
    ///     The source. Expose it on the view model, and bind <c>VirtualizingItemsControl.Source</c> to it.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="output" />, <paramref name="rowsCell" />, <paramref name="reportedRangesStreamSink" />, or
    ///     <paramref name="scrollRequestsStream" /> is null.
    /// </exception>
    public static IVirtualItemsSource CreateVirtualItemsSource(
        this ViewModelBase.IOutput output,
        Cell<VirtualRows> rowsCell,
        StreamSink<ReportedRange> reportedRangesStreamSink,
        Stream<int> scrollRequestsStream,
        Stream<Unit>? clearsStream = null)
    {
        Argument.ThrowIfNull(argument: output, paramName: nameof(output));
        Argument.ThrowIfNull(argument: rowsCell, paramName: nameof(rowsCell));
        Argument.ThrowIfNull(argument: reportedRangesStreamSink, paramName: nameof(reportedRangesStreamSink));
        Argument.ThrowIfNull(argument: scrollRequestsStream, paramName: nameof(scrollRequestsStream));

        return Transaction.Run(
            f: () =>
                Build(
                    bindableFactory: output.BindableFactory,
                    rowsCell: rowsCell,
                    reportedRangesStreamSink: reportedRangesStreamSink,
                    scroll: ByPosition(scrollRequestsStream: scrollRequestsStream, clearsStream: clearsStream)));
    }

    // The overload that takes a sink of the report requires it. With a report that goes nowhere, the rows of a list
    // never load. Here the source has the sink, thus this is an overload of its own.
    // The type of the row is a class so that the list fits VirtualRows without a copy.
    /// <summary>
    ///     Makes the source of a list that has all of its rows. Use this when the view model holds each row,
    ///     and wants only the virtualization of the row views.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The count of the control is the count of the list, and the rows start at position zero. The
    ///         control has each row, thus no row waits for the report. The source keeps the report, and
    ///         the view model can read it, with the rows at its positions, from the source.
    ///     </para>
    ///     <para>
    ///         A view model that makes its rows for the report uses the overload that takes a sink of the
    ///         report.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TRow">
    ///     The type of a row.
    /// </typeparam>
    /// <param name="output">The output of the view model. The source makes its values with the factory of the output.</param>
    /// <param name="rowsCell">All the rows of the list, in their order.</param>
    /// <param name="scrollRequestsStream">The positions to scroll to. None by default.</param>
    /// <param name="clearsStream">The events that withdraw a request that the control did not use yet. None by default.</param>
    /// <returns>
    ///     The source. Expose it on the view model as an <see cref="IVirtualItemsSource" />, and bind
    ///     <c>VirtualizingItemsControl.Source</c> to it. The view model reads the rows that show
    ///     from it.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="output" /> or <paramref name="rowsCell" /> is null.
    /// </exception>
    public static IVirtualItemsSource<TRow> CreateVirtualItemsSource<TRow>(
        this ViewModelBase.IOutput output,
        Cell<IReadOnlyList<TRow>> rowsCell,
        Stream<int>? scrollRequestsStream = null,
        Stream<Unit>? clearsStream = null)
        where TRow : class
    {
        Argument.ThrowIfNull(argument: output, paramName: nameof(output));
        Argument.ThrowIfNull(argument: rowsCell, paramName: nameof(rowsCell));

        return Transaction.Run(
            f: () =>
            {
                StreamSink<ReportedRange> reportsStreamSink = Stream.CreateSink<ReportedRange>();
                Cell<ReportedRange> rangeCell = reportsStreamSink.Hold(initialValue: ReportedRange.Empty);

                // The rows start at position zero. Thus, a range of the report is a place in the list.
                return new VirtualItemsSource<TRow>(
                    values: Build(
                        bindableFactory: output.BindableFactory,
                        rowsCell: rowsCell.Map(
                            f: static list => new VirtualRows(TotalCount: list.Count, Offset: 0, Items: list)),
                        reportedRangesStreamSink: reportsStreamSink,
                        scroll: ByPosition(
                            scrollRequestsStream: scrollRequestsStream ?? Stream.Never<int>(),
                            clearsStream: clearsStream)),
                    constructedRowsCell: RowsAt(
                        itemsCell: rowsCell,
                        placeCell: rangeCell.Map(f: static reported => reported.Constructed)),
                    visibleRowsCell: RowsAt(
                        itemsCell: rowsCell,
                        placeCell: rangeCell.Map(f: static reported => reported.Visible)),
                    firstVisibilityAmountCell: rangeCell
                        .Map(f: static reported => reported.FirstVisibilityAmount)
                        .Calm(),
                    lastVisibilityAmountCell: rangeCell
                        .Map(f: static reported => reported.LastVisibilityAmount)
                        .Calm(),
                    reportedCell: rangeCell);
            });
    }

    // The source of a collection. The overloads are different only in the map. SodaFlow.Collections has a
    // map without onEvicted and a map that requires it, and each overload here calls one of the two.
    private static VirtualItemsSource<TRow> Create<TKey, TIdentity, TState, TRow>(
        ViewModelBase.IOutput output,
        ReactiveCollection<TKey, TIdentity, TState> collection,
        Func<IBindableFactory, ScrollRequestBindables> scroll,
        Func<ReactiveCollection<TKey, TIdentity, TState>, MappedItems<TRow>> map)
        where TKey : notnull
        where TIdentity : notnull
        where TRow : class =>
        // One transaction, so that the count, the slice, and the rows start from one instant.
        Transaction.Run(
            f: () =>
            {
                StreamSink<ReportedRange> reportsStreamSink = Stream.CreateSink<ReportedRange>();
                Cell<ReportedRange> rangeCell = reportsStreamSink.Hold(initialValue: ReportedRange.Empty);

                // The offset and the limit are two views of the one cell. Thus, the slice always reads
                // both values of the same report. The limit also has the positions that the control
                // wants after the end of the list. Thus, a key that the collection gets at its end is in
                // the slice already, and its row comes with the new count. A report that changes only
                // the positions that show does not change the slice.
                Cell<int> offsetCell = rangeCell.Map(f: static reported => reported.Constructed.First).Calm();

                Cell<int> limitCell =
                    rangeCell.Map(f: static reported => reported.Constructed.Count + reported.Ahead).Calm();

                ReactiveCollection<TKey, TIdentity, TState> slice =
                    collection.Slice(offsetCell: offsetCell, limitCell: limitCell);

                // The output disposes of the map with the view model. A caller cannot forget it.
                MappedItems<TRow> mapped = output.AddDisposable(disposable: map(arg: slice));

                // The count, the offset, and the rows are one value. Thus, they always agree, and the
                // control applies them in one update.
                Cell<VirtualRows> rowsCell =
                    offsetCell.Lift(
                        cell2: mapped.Items,
                        cell3: collection.KeysCell,
                        f: static (first, items, keys) =>
                            new VirtualRows(TotalCount: keys.Count, Offset: first, Items: items));

                // The place of the rows that show in the rows of the slice.
                Cell<ItemRange> shownCell =
                    rangeCell.Map(
                        f: static reported =>
                            reported.Visible with { First = reported.Visible.First - reported.Constructed.First });

                return new VirtualItemsSource<TRow>(
                    values: Build(
                        bindableFactory: output.BindableFactory,
                        rowsCell: rowsCell,
                        reportedRangesStreamSink: reportsStreamSink,
                        scroll: scroll),
                    constructedRowsCell: mapped.Items,
                    visibleRowsCell: RowsAt(itemsCell: mapped.Items, placeCell: shownCell),
                    firstVisibilityAmountCell: rangeCell
                        .Map(f: static reported => reported.FirstVisibilityAmount)
                        .Calm(),
                    lastVisibilityAmountCell: rangeCell
                        .Map(f: static reported => reported.LastVisibilityAmount)
                        .Calm(),
                    reportedCell: rangeCell);
            });

    // The request of a source by position. A caller that gives no clears gets a request that only the
    // control clears.
    private static Func<IBindableFactory, ScrollRequestBindables> ByPosition(
        Stream<int> scrollRequestsStream,
        Stream<Unit>? clearsStream) =>
        bindableFactory =>
            bindableFactory.CreateScrollRequest(
                requestsStream: scrollRequestsStream,
                clearsStream: clearsStream ?? Stream.Never<Unit>());

    // The request of a source by key. It reads the keys of the collection that the source makes its rows
    // from, thus the position of the request and the rows agree.
    private static Func<IBindableFactory, ScrollRequestBindables> ByKey<TKey, TIdentity, TState>(
        Stream<TKey> scrollRequestsStream,
        Stream<Unit>? clearsStream,
        ReactiveCollection<TKey, TIdentity, TState> collection)
        where TKey : notnull
        where TIdentity : notnull =>
        bindableFactory =>
            bindableFactory.CreateScrollRequestByKey(
                requestsStream: scrollRequestsStream,
                clearsStream: clearsStream ?? Stream.Never<Unit>(),
                keysCell: collection.KeysCell);

    // The rows of a place in a list, where the two change. The control reports at each step of a scroll,
    // and most steps do not move the place. The first calm stops those steps. The list can change while
    // the rows of the place stay. The second calm stops a value that has the same rows.
    private static Cell<IReadOnlyList<TRow>> RowsAt<TRow>(
        Cell<IReadOnlyList<TRow>> itemsCell,
        Cell<ItemRange> placeCell)
        where TRow : class =>
        placeCell.Calm()
            .Lift(cell2: itemsCell, f: static IReadOnlyList<TRow> (range, list) => RowsAt(items: list, place: range))
            .Calm(areEqual: static (left, right) => HaveTheSameRows(left: left, right: right));

    // The two lists have the same objects in the same sequence. ReferenceEqualityComparer does not exist
    // on netstandard2.0 and net472.
    private static bool HaveTheSameRows<TRow>(IReadOnlyList<TRow> left, IReadOnlyList<TRow> right)
        where TRow : class =>
        left.Count == right.Count
        && left.Zip(second: right, resultSelector: static (a, b) => ReferenceEquals(objA: a, objB: b))
            .All(predicate: static same => same);

    // The rows of a place in a list. The place stops at the two ends of the list. The report of the
    // control and the rows of the slice can be from different instants.
    private static ReadOnlyCollection<TRow> RowsAt<TRow>(IReadOnlyList<TRow> items, ItemRange place)
    {
        // Math.Clamp does not exist on netstandard2.0 and net472.
        int first = Math.Max(val1: 0, val2: Math.Min(val1: place.First, val2: items.Count));
        int end = Math.Max(val1: first, val2: Math.Min(val1: place.First + place.Count, val2: items.Count));

        // On .NET Framework, Skip reads each item before the place. At the end of an ImmutableList of
        // 100,000 rows, that was 6.8 ms for each cell. The index reads only the rows of the place.
        // The rows are a copy and not a view of the list, because the second calm compares them with the
        // rows of the next value.
        TRow[] rows = new TRow[end - first];

        for (int index = 0; index < rows.Length; index++)
        {
            rows[index] = items[index: first + index];
        }

        return Array.AsReadOnly(array: rows);
    }

    private static VirtualItemsSource Build(
        IBindableFactory bindableFactory,
        Cell<VirtualRows> rowsCell,
        StreamSink<ReportedRange> reportedRangesStreamSink,
        Func<IBindableFactory, ScrollRequestBindables> scroll)
    {
        ScrollRequestBindables request = scroll(arg: bindableFactory);

        return new VirtualItemsSource(
            rows: bindableFactory.CreateOneWay(cell: rowsCell),
            rangeReported: bindableFactory.CreateBindableAction(firingsStreamSink: reportedRangesStreamSink),
            scrollRequest: request.Request,
            scrollHandled: request.Handled);
    }
}
