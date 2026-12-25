using System.Collections.Generic;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Functional;

namespace MorseCode.Controls.ViewModels;

/// <summary>
///     A source with the type of its rows. It has the values of an <see cref="IVirtualItemsSource" />,
///     and the cells that the view model reads.
/// </summary>
/// <typeparam name="TRow">The type of a row.</typeparam>
// ReSharper disable once InheritdocConsiderUsage - The summary of IVirtualItemsSource does not say how this class makes the source.
internal sealed class VirtualItemsSource<TRow>(
    in IVirtualItemsSource values,
    in Cell<IReadOnlyList<TRow>> constructedRowsCell,
    in Cell<IReadOnlyList<TRow>> visibleRowsCell,
    in Cell<double> firstVisibilityAmountCell,
    in Cell<double> lastVisibilityAmountCell,
    in Cell<ReportedRange> reportedCell) : IVirtualItemsSource<TRow>
    where TRow : class
{
    /// <inheritdoc />
    public IOneWayBindableValue<VirtualRows> Rows { get; } = values.Rows;

    /// <inheritdoc />
    public IBindableAction<ReportedRange> RangeReported { get; } = values.RangeReported;

    /// <inheritdoc />
    public IOneWayBindableValue<Maybe<ScrollRequest>> ScrollRequest { get; } = values.ScrollRequest;

    /// <inheritdoc />
    public IBindableAction<ScrollRequest> ScrollHandled { get; } = values.ScrollHandled;

    /// <inheritdoc />
    public Cell<IReadOnlyList<TRow>> ConstructedRowsCell { get; } = constructedRowsCell;

    /// <inheritdoc />
    public Cell<IReadOnlyList<TRow>> VisibleRowsCell { get; } = visibleRowsCell;

    /// <inheritdoc />
    public Cell<double> FirstVisibilityAmountCell { get; } = firstVisibilityAmountCell;

    /// <inheritdoc />
    public Cell<double> LastVisibilityAmountCell { get; } = lastVisibilityAmountCell;

    /// <inheritdoc />
    public Cell<ReportedRange> ReportedCell { get; } = reportedCell;
}
