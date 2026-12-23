using System.Collections.Generic;

// ReSharper disable WithExpressionModifiesAllMembers - Each init accessor must run here, and a call of the constructor runs none.

namespace MorseCode.Controls.ViewModels.NetStandardClient;

/// <summary>
///     Copies the values of MorseCode.Controls.ViewModels with a change, as a view model does. Together,
///     the methods set each property that has an init accessor.
/// </summary>
public static class ValueEdits
{
    /// <summary>
    ///     Sets each property of a range.
    /// </summary>
    /// <param name="range">The range to copy.</param>
    /// <param name="first">The first position.</param>
    /// <param name="count">The number of positions.</param>
    /// <returns>The changed copy.</returns>
    public static ItemRange Edit(ItemRange range, int first, int count) =>
        range with { First = first, Count = count };

    /// <summary>
    ///     Sets each property of a report.
    /// </summary>
    /// <param name="report">The report to copy.</param>
    /// <param name="visible">The positions that show.</param>
    /// <param name="constructed">The positions that the control wants rows for.</param>
    /// <param name="firstVisibilityAmount">How much of the first row shows.</param>
    /// <param name="lastVisibilityAmount">How much of the last row shows.</param>
    /// <param name="ahead">The number of positions after the end of the list.</param>
    /// <returns>The changed copy.</returns>
    public static ReportedRange Edit(
        ReportedRange report,
        ItemRange visible,
        ItemRange constructed,
        double firstVisibilityAmount,
        double lastVisibilityAmount,
        int ahead) =>
        report with
        {
            Visible = visible,
            Constructed = constructed,
            FirstVisibilityAmount = firstVisibilityAmount,
            LastVisibilityAmount = lastVisibilityAmount,
            Ahead = ahead
        };

    /// <summary>
    ///     Sets each property of a scroll request.
    /// </summary>
    /// <param name="request">The request to copy.</param>
    /// <param name="position">The position to show.</param>
    /// <param name="number">The number of the request.</param>
    /// <param name="attempt">The number of reports that the source refused.</param>
    /// <returns>The changed copy.</returns>
    public static ScrollRequest Edit(ScrollRequest request, int position, long number, int attempt) =>
        request with { Position = position, Number = number, Attempt = attempt };

    /// <summary>
    ///     Sets each property of the rows.
    /// </summary>
    /// <param name="rows">The rows to copy.</param>
    /// <param name="totalCount">The number of positions in the whole list.</param>
    /// <param name="offset">The position of the first row.</param>
    /// <param name="items">The rows.</param>
    /// <returns>The changed copy.</returns>
    public static VirtualRows Edit(VirtualRows rows, int totalCount, int offset, IReadOnlyList<object?> items) =>
        rows with { TotalCount = totalCount, Offset = offset, Items = items };
}
