using System;
using System.Collections.Generic;
using System.ComponentModel;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;

namespace MorseCode.Controls.UI;

/// <summary>
///     The part of a virtualizing list control that does not depend on the UI framework. It follows
///     an <see cref="IVirtualItemsSource" />, gives the control its items, decides when to scroll,
///     and reports the positions that show.
/// </summary>
/// <remarks>
///     Use it only on the UI thread of the control.
/// </remarks>
internal sealed class VirtualListController
{
    // The fewest positions on each side of the positions that show, for which the control wants rows.
    private const int SmallestBuffer = 10;

    // The most scrolls for a position that no scroll puts on the screen.
    private const int MostMissedScrolls = 3;

    // The most scrolls back to a position that rows pushed off the screen. Each scroll brings some of the higher rows,
    // and the next one comes nearer. A panel of Avalonia needs about ten for a screen of low placeholders and high rows.
    private const int MostScrollsBack = 12;

    private readonly IVirtualListView view;

    // The list that the control gives to its framework.
    private readonly VirtualItemList items;

    // Gives the number of positions on each side, from the number of positions that show.
    private readonly Func<int, int> bufferFor;

    // True from a request to report until the dispatcher runs the report.
    private bool isReportPending;

    // True from a request to scroll until the dispatcher runs it.
    private bool isScrollPending;

    // True from the moment that the control is done with the request that it holds until the request or
    // the source changes. The control is done when it handled the request, and when a newer scroll ended
    // the wait of the request. In the second case, it stays done when the request gets only a new
    // position. The view model clears the request after it receives the report, and that can take a moment.
    private bool isRequestDone;

    // The number of the last request of the source. It stays when the request goes to none, because a
    // source by key gives the same request again when its key returns.
    private Maybe<long> lastRequestNumber = Maybe<long>.None;

    // The number of the last request at the last scroll of the user, or call of ScrollIntoView. A source
    // by key gives that request a new position with the same number when an edit moves its key, and a new
    // attempt when it refuses the report. Such a value is not a new request, and the control does not scroll
    // for it.
    private Maybe<long> leftRequestNumber = Maybe<long>.None;

    // The position of the last call of ScrollIntoView, if it must wait. It waits when it has a placeholder,
    // when its row is before the start of the panel, and when the list cannot scroll yet. The control
    // scrolls to it again as for a request, but it has nothing to report.
    private Maybe<int> positionToShow = Maybe<int>.None;

    // The position that the last scroll put on the screen, if a placeholder was before it there. The control is done
    // with the scroll then. But the row of that placeholder can be higher, and it then pushes the position off the
    // screen. When that occurs, the control scrolls to the position again. A row that never comes changes nothing.
    // IsInView is true when nothing hid a part of the position.
    private Maybe<(int Position, bool IsInView)> positionToHold = Maybe<(int Position, bool IsInView)>.None;

    // True from rows that came to the screen while there is a position to hold until the control looks at its place.
    private bool isHoldPending;

    // The number of scrolls back to that position. The source drops the rows that a push took off the screen, and a
    // panel that estimates its place can show placeholders for them after the scroll back. Their rows then push the
    // position away again, without end. MostScrollsBack is the limit.
    private int scrollsBack;

    // The position that the last scrolls did not put on the screen, and the number of those scrolls.
    private (int Position, int Count) missedScrolls;

    // True from rows that came to the screen while the list was at its end until the next scroll.
    private bool isEndPinned;

    // True when the last scroll of the user put the list at its end. The framework also moves the offset, for
    // example to the end of a scroll area that becomes shorter. Such a move does not count.
    private bool isLeftAtTheEnd;

    // The positions that showed when rows came to the screen in place of placeholders. A panel that
    // estimates its place from an average length can go to a different part of the list in the layout
    // after those rows. A report of that part makes the source drop the rows, and the two parts then
    // change places without end. Thus, the control scrolls back to these positions and does not report
    // that part. The positions stay until the panel keeps them in a layout, or until a newer scroll. The
    // number counts the scrolls back, and MostMissedScrolls is its limit.
    private Maybe<(ItemRange Positions, int Scrolls)> placeToKeep = Maybe<(ItemRange Positions, int Scrolls)>.None;

    // The source that the control reads and reports to.
    private IVirtualItemsSource? source;

    // The handlers on the values of the source. They are set only while the control follows the source,
    // which is while it is in a visual tree. A handler is a reference from the source to the control, and
    // a view model can outlive its view. Thus, a control that left the tree holds none.
    private PropertyChangedEventHandler? onRowsChanged;
    private PropertyChangedEventHandler? onScrollRequestChanged;

    /// <summary>
    ///     Makes the controller of a control.
    /// </summary>
    /// <param name="view">The control.</param>
    /// <param name="items">The list that the control gives to its framework.</param>
    /// <param name="bufferFor">
    ///     Gives the number of positions on each side of the positions that show, for which the control
    ///     wants rows. The argument is the number of positions that show.
    /// </param>
    public VirtualListController(IVirtualListView view, VirtualItemList items, Func<int, int> bufferFor)
    {
        this.view = view;
        this.items = items;
        this.bufferFor = bufferFor;
    }

    /// <summary>
    ///     Gets the rows of the source that the control shows.
    /// </summary>
    public VirtualRows Rows { get; private set; } = VirtualRows.Empty;

    // The request of the view model to show a position. The control scrolls until the row of the
    // position is on the screen, and then reports the request to the source one time. A scroll of the
    // user ends the wait, and the control does not report the request then. A request
    // has a number, thus a second request for a position is a new value. If the view model has not
    // cleared the request yet, a change of the count does not scroll again. A request beyond the count
    // stays until the count grows. A negative position can never apply, so the control reports it at once
    // and does not scroll.
    /// <summary>
    ///     Gets the scroll request of the source.
    /// </summary>
    public Maybe<ScrollRequest> ScrollRequest { get; private set; } = Maybe<ScrollRequest>.None;

    /// <summary>
    ///     Gets the positions that show, and the positions that the control wants rows for, as it reported
    ///     them to the source.
    /// </summary>
    public ReportedRange ReportedRange { get; private set; } = ReportedRange.Empty;

    /// <summary>
    ///     Gives the usual number of positions on each side of the positions that show.
    /// </summary>
    /// <param name="shown">The number of positions that show.</param>
    /// <returns>The number of positions on each side.</returns>
    // A scroll shows no placeholder when its step is not longer than the positions on one side.
    // Thus, the control wants rows for one screen of positions on each side. A screen with few
    // rows, and an empty list, get the smallest number.
    public static int UsualBuffer(int shown) => Math.Max(val1: SmallestBuffer, val2: shown);

    /// <summary>
    ///     Leaves the source, and follows a different one.
    /// </summary>
    /// <param name="newSource">The new source, or null.</param>
    public void AttachSource(IVirtualItemsSource? newSource)
    {
        this.StopFollowing();

        this.source = newSource;

        // The control handled no request of the new source. The clear of the previous source can come after
        // this change, and the control does not follow that source now. Thus, the mark must not wait for it.
        // The numbers of each source start at 0, thus the control also forgets the number that the user left.
        this.isRequestDone = false;
        this.leftRequestNumber = Maybe<long>.None;
        this.StopOwnScrolls();

        if (newSource is null)
        {
            // A control with no source shows nothing and has no request.
            this.SetScrollRequest(value: Maybe<ScrollRequest>.None);
            this.SetRows(value: VirtualRows.Empty);

            return;
        }

        if (this.view.IsInTree)
        {
            this.Follow(followed: newSource);
        }

        this.ReadSource(read: newSource);

        // The control forgets the last number of the previous source. Without that, a scroll of the user before
        // the first request of the new source marks that number as left. The control then ignores the request of
        // the new source with the same number.
        //
        // The new source can already have a request, and that request can equal the last value. Then, the value
        // does not change, and no change keeps the number or asks for a scroll. Thus, this method does both.
        this.lastRequestNumber = Maybe<long>.None;
        this.KeepRequestNumber();
        this.RequestScroll();

        // The new source has no report yet.
        this.ReportedRange = ReportedRange.Empty;
        this.RequestReport();
    }

    /// <summary>
    ///     Follows the source again. The control calls this when it comes into a visual tree.
    /// </summary>
    public void EnterTree()
    {
        // The source can change while the control is out of the tree. The range that the control
        // reported last stays, thus the view model keeps the rows for it and the return shows no
        // placeholders.
        if (this.source is null)
        {
            return;
        }

        this.StopFollowing();
        this.Follow(followed: this.source);
        this.ReadSource(read: this.source);
        this.RequestReport();
    }

    /// <summary>
    ///     Stops to follow the source. The control calls this when it leaves its visual tree.
    /// </summary>
    public void LeaveTree()
    {
        this.StopFollowing();
        this.StopOwnScrolls();
    }

    /// <summary>
    ///     Reports the range, and scrolls if a scroll waits. The control calls this after each layout.
    /// </summary>
    // The amount of a row that shows changes with each scroll and with each change of a size, and no
    // container changes then. A layout is the one event that each of those has.
    public void FollowLayout()
    {
        this.RequestReport();
        this.RequestWaitingScroll();
    }

    /// <summary>
    ///     Ends each scroll that waits. The control calls this when a user, or a call that is not from
    ///     this controller, scrolled the list.
    /// </summary>
    public void FollowScrollOfTheUser()
    {
        // The scroll of the user is newer than the scrolls that wait. A scroll back undoes it.
        this.EndWaits();
        this.isLeftAtTheEnd = this.view.IsAtTheEnd;
    }

    /// <summary>
    ///     Scrolls so that a position shows, and scrolls again when the row of the position comes.
    /// </summary>
    /// <param name="index">The position.</param>
    public void ScrollIntoView(int index)
    {
        // The call is a newer wish of the app than the scrolls that wait.
        this.EndWaits();
        this.view.ScrollTo(position: index);

        // A list that does not show, or that had no layout yet, does not scroll. The position then waits,
        // also when its row is there.
        bool mustWait =
            index >= 0
            && index < this.items.Count
            && (this.items[index: index] is RowPlaceholder || !this.CanScrollTo(position: index));

        // The control tries again after a new measure, as TryShowRow does for a request.
        bool isBeforeThePanel = this.view.IsBeforeThePanel(position: index);

        if (isBeforeThePanel)
        {
            this.view.InvalidatePanel();
        }

        if (mustWait || isBeforeThePanel)
        {
            this.positionToShow = Maybe<int>.Some(value: index);
        }
        else if (index >= 0 && index < this.items.Count)
        {
            this.HoldPosition(position: index);
        }
    }

    /// <summary>
    ///     Asks for a scroll to the position that waits, if there is one.
    /// </summary>
    public void RequestScroll()
    {
        if (this.isScrollPending)
        {
            return;
        }

        this.isScrollPending = true;
        this.view.Post(action: this.ApplyScroll);
    }

    /// <summary>
    ///     Asks for a report of the range that shows.
    /// </summary>
    public void RequestReport()
    {
        if (this.isReportPending)
        {
            return;
        }

        this.isReportPending = true;
        this.view.Post(action: this.Report);
    }

    private void SetRows(VirtualRows value)
    {
        if (this.Rows == value)
        {
            return;
        }

        bool isSameCount = this.Rows.TotalCount == value.TotalCount;
        bool gotRowOnTheScreen = false;

        this.Rows = value;

        IEnumerable<ItemChange> itemChanges =
            this.items.Update(newRows: value, positions: this.view.PositionsWithAContainer);

        // ReSharper disable once LoopCanBeConvertedToQuery - The loop shows each item, and a query must have no such effect.
        foreach (ItemChange itemChange in itemChanges)
        {
            gotRowOnTheScreen |=
                this.view.Show(itemChange: itemChange)
                && itemChange is { Before: RowPlaceholder, After: not RowPlaceholder };
        }

        if (!isSameCount)
        {
            // An edit can move each row to a different position.
            this.placeToKeep = Maybe<(ItemRange Positions, int Scrolls)>.None;
            this.ReleasePosition();

            // The count is the limit of each range that the control reports. Thus, a new count can
            // change the ranges before a container changes. The row of a new position can then come
            // before the layout that shows the position.
            this.RequestReport();
        }
        else if (gotRowOnTheScreen)
        {
            // The containers have their places from before the rows until the next layout.
            if (!this.placeToKeep.HasValue())
            {
                this.placeToKeep = this.PlaceThatShows().Map(f: static positions => (positions, 0));
            }

            // The changed container brings a layout, and the control looks at the place of the position after it.
            this.isHoldPending = this.positionToHold.HasValue();

            if (this.isLeftAtTheEnd && this.view.IsAtTheEnd)
            {
                // A row is not always as high as its placeholder. The scroll viewer keeps the first
                // container in its place, thus higher rows push the end of the list off the screen.
                // Until the next layout, the scroll viewer has the scroll area from before the rows
                // came. The changed container brings that layout, and the scroll after it shows the
                // end again.
                this.isEndPinned = true;
            }
        }

        // A request can wait for the count or for its row, and each of them can arrive after the request.
        this.RequestWaitingScroll();
    }

    private void SetScrollRequest(Maybe<ScrollRequest> value)
    {
        if (this.ScrollRequest.Equals(other: value))
        {
            return;
        }

        this.ScrollRequest = value;

        // A new request value is a request that the control has not handled, unless its number is that of
        // a request that the user left. A request comes after the last call of ScrollIntoView, thus it
        // replaces the position of that call.
        this.KeepRequestNumber();

        this.isRequestDone = value.HasValue() && this.lastRequestNumber.Equals(other: this.leftRequestNumber);

        if (this.WaitingRequest().HasValue())
        {
            this.positionToShow = Maybe<int>.None;
            this.ReleasePosition();
        }

        this.RequestWaitingScroll();
    }

    // The request is a value of the view model, thus it stays until the control can use it. The control
    // runs ScrollHandled to say that the row of the position is on the screen.
    private void ApplyScroll()
    {
        this.isScrollPending = false;

        // The control scrolls for one thing at a time: a request of the source, then the position of
        // ScrollIntoView, then a position that rows pushed away, then the end of the list. With two that wait, each
        // scroll takes the position of the other off the screen, and the scrolls do not stop.
        this.WaitingRequest()
            .MatchVoid(
                state: this,
                onSome: static (controller, request) => controller.Apply(request: request),
                onNone: static controller =>
                    controller.positionToShow.MatchVoid(
                        state: controller,
                        onSome: static (controller, position) => controller.ApplyOwnScroll(position: position),
                        onNone: static controller =>
                        {
                            controller.ApplyHold();
                            controller.ApplyEndPin();
                        }));
    }

    private void Apply(ScrollRequest request)
    {
        // The request moves the list. A scroll to the end before that is of no use.
        this.isEndPinned = false;
        this.isLeftAtTheEnd = false;

        if (request.Position < 0
            || (this.CanScrollTo(position: request.Position) && this.TryShowRow(position: request.Position)))
        {
            this.Handle(request: request);
        }
    }

    private void ApplyOwnScroll(int position)
    {
        this.isEndPinned = false;
        this.isLeftAtTheEnd = false;

        // A list that got shorter does not have the position.
        if (position >= this.items.Count
            || (this.CanScrollTo(position: position) && this.TryShowRow(position: position)))
        {
            this.positionToShow = Maybe<int>.None;
        }
    }

    // Scrolls to the position again when the rows that came pushed it off the screen. A position that is still there
    // needs no scroll.
    private void ApplyHold()
    {
        if (!this.isHoldPending || this.view.IsContainerLayoutPending)
        {
            return;
        }

        this.isHoldPending = false;

        this.positionToHold.MatchSome(onSome: this.ScrollBackTo);
    }

    // The source can have dropped the row of the position while the position was off the screen. The control does not
    // wait for that row as for a new scroll, because that wait has no limit for the rows that push the position away.
    private void ScrollBackTo((int Position, bool IsInView) held)
    {
        if (this.view.IsOnTheScreen(position: held.Position)
            && (!held.IsInView || this.IsInView(position: held.Position)))
        {
            this.HoldPosition(position: held.Position);

            return;
        }

        if (this.scrollsBack >= MostScrollsBack || !this.CanScrollTo(position: held.Position))
        {
            this.ReleasePosition();

            return;
        }

        this.scrollsBack++;
        this.isEndPinned = false;
        this.isLeftAtTheEnd = false;
        this.ScrollTo(position: held.Position);

        if (this.view.IsOnTheScreen(position: held.Position)
            && !this.view.IsBeforeThePanel(position: held.Position))
        {
            this.HoldPosition(position: held.Position);

            return;
        }

        // The scroll missed the position. The layout after a new measure brings the next one.
        this.isHoldPending = true;
        this.view.InvalidatePanel();
    }

    // The rule for the end acts one time for the rows that came. Thus, the user can scroll away after it.
    private void ApplyEndPin()
    {
        if (!this.isEndPinned
            || !this.CanScrollTo(position: this.items.Count - 1)
            || this.view.IsContainerLayoutPending)
        {
            return;
        }

        this.isEndPinned = false;
        this.ScrollTo(position: this.items.Count - 1);
    }

    // The request that the control is not done with, or none.
    private Maybe<ScrollRequest> WaitingRequest() =>
        this.isRequestDone ? Maybe<ScrollRequest>.None : this.ScrollRequest;

    // Scrolls to the position if a scroll can help now. Returns true when the control can do no more
    // for the position, which is when its row is on the screen.
    //
    // A scroll to a position with no row shows the placeholder of the position. The rows that come can
    // be higher than the placeholders, and the scroll viewer keeps the first container in its place.
    // Thus, the rows push the position off the screen, and only a scroll after the row came shows it.
    private bool TryShowRow(int position)
    {
        if (this.items[index: position] is not RowPlaceholder)
        {
            // A container that waits for its layout does not have its new size and its new place. The
            // layout brings the next try.
            if (this.view.IsContainerLayoutPending)
            {
                return false;
            }

            this.ScrollTo(position: position);

            // A scroll cannot show a row that the panel put before its start. A new measure puts the rows
            // in their places again, and its layout brings the next try.
            if (this.view.IsBeforeThePanel(position: position))
            {
                this.view.InvalidatePanel();

                return false;
            }

            if (!this.view.IsOnTheScreen(position: position))
            {
                return this.StopsAfterAMiss(position: position);
            }

            this.missedScrolls = default;
            this.HoldPosition(position: position);

            return true;
        }

        // The placeholder of the position is on the screen. Thus, the control reported the position,
        // and it waits for the row. It does not scroll while it waits.
        if (this.IsInTheRange(position: position))
        {
            return false;
        }

        this.ScrollTo(position: position);

        return !this.IsInTheRange(position: position) && this.StopsAfterAMiss(position: position);
    }

    // Keeps the position while it has a placeholder, or while one is before it on the screen. A row that comes below
    // the position does not move it.
    private void HoldPosition(int position) =>
        this.positionToHold =
            this.HasPlaceholderUpTo(position: position)
                ? Maybe<(int Position, bool IsInView)>.Some(value: (position, this.IsInView(position: position)))
                : Maybe<(int Position, bool IsInView)>.None;

    private void ReleasePosition()
    {
        this.positionToHold = Maybe<(int Position, bool IsInView)>.None;
        this.isHoldPending = false;
        this.scrollsBack = 0;
    }

    private bool HasPlaceholderUpTo(int position) =>
        this.PlaceThatShows()
            .Match(
                state: (Controller: this, Position: position),
                onSome: static (state, visible) =>
                {
                    int end = Math.Min(val1: visible.First + visible.Count, val2: state.Position + 1);

                    for (int index = visible.First; index < end; index++)
                    {
                        if (state.Controller.items[index: index] is RowPlaceholder)
                        {
                            return true;
                        }
                    }

                    return false;
                },
                onNone: static _ => false);

    // True when nothing hides a part of the position. A scroll viewer around the list can hide it too.
    private bool IsInView(int position) =>
        this.view.HasContainer(position: position)
        && this.view.Viewport.Match(
            state: (Controller: this, Position: position),
            onSome: static (state, viewport) =>
                state.Controller.AmountAt(position: state.Position, viewport: viewport) >= 1.0,
            onNone: static _ => false);

    // Scrolls for a position that waits. That scroll is newer than the place that the control keeps.
    private void ScrollTo(int position)
    {
        this.placeToKeep = Maybe<(ItemRange Positions, int Scrolls)>.None;
        this.view.ScrollTo(position: position);
    }

    // Counts a scroll that did not put the position on the screen. The layout after a new measure of the panel brings
    // the next try. Some panels cannot show the position, for example a panel that makes no container for it. Without a
    // limit, the control scrolls for the position again at each layout.
    private bool StopsAfterAMiss(int position)
    {
        int count = this.missedScrolls.Position == position ? this.missedScrolls.Count + 1 : 1;
        bool stops = count >= MostMissedScrolls;

        this.missedScrolls = stops ? default : (Position: position, Count: count);

        if (!stops)
        {
            this.view.InvalidatePanel();
        }

        return stops;
    }

    // True when a scroll for the position can help now: its row is there, or its placeholder is not on
    // the screen.
    private bool CanShowRow(int position) =>
        this.items[index: position] is not RowPlaceholder || !this.IsInTheRange(position: position);

    // True when the position has a container in the range that the control reports. A panel can also keep the container
    // of the row with the focus, far from that range. The view model gives no row for such a position.
    private bool IsInTheRange(int position)
    {
        (int first, int last) = this.view.RangeOfTheContainers;

        return position >= first && position <= last && this.view.HasContainer(position: position);
    }

    // The panel does not scroll while it is not visible, and a scroll then does nothing and says
    // nothing. Thus, the control keeps the request until the list and each parent are visible.
    private bool CanScrollTo(int position) =>
        this.view.CanScroll && position >= 0 && position < this.items.Count;

    // A UI framework can have no event for a list that a parent shows or hides. Also, a list that the view hides
    // from the start gets its panel only in its first visible layout. A layout follows each of those changes.
    // A layout also follows the rows that a scroll waits for. Thus, a layout asks again for a scroll that
    // waits and can apply now. A scroll that waits for its row asks for nothing, and no layout follows it.
    private void RequestWaitingScroll()
    {
        bool canApply =
            this.WaitingRequest()
                .Match(
                    state: this,
                    onSome: static (controller, request) =>
                        request.Position < 0 || controller.CanApplyScrollTo(position: request.Position),
                    onNone: static controller =>
                        controller.positionToShow.Match(
                            state: controller,
                            onSome: static (controller, position) =>
                                position >= controller.items.Count
                                || controller.CanApplyScrollTo(position: position),
                            onNone: static controller => controller.isEndPinned || controller.isHoldPending));

        if (canApply)
        {
            this.RequestScroll();
        }
    }

    private bool CanApplyScrollTo(int position) =>
        this.CanScrollTo(position: position) && this.CanShowRow(position: position);

    // Stops the wait of the request and the scrolls that the control does for itself. The row of the
    // request did not show, thus the control does not report the request. The source keeps it, and only
    // a request with a different number scrolls again.
    private void EndWaits()
    {
        this.isRequestDone = true;
        this.leftRequestNumber = this.lastRequestNumber;
        this.StopOwnScrolls();
    }

    private void KeepRequestNumber() =>
        this.lastRequestNumber =
            this.ScrollRequest.Map(f: static request => request.Number).OrElse(b: this.lastRequestNumber);

    // The scrolls that the control does for itself, and not for a request of the source.
    private void StopOwnScrolls()
    {
        this.positionToShow = Maybe<int>.None;
        this.ReleasePosition();
        this.placeToKeep = Maybe<(ItemRange Positions, int Scrolls)>.None;
        this.isEndPinned = false;
        this.isLeftAtTheEnd = false;
    }

    private void Handle(ScrollRequest request)
    {
        // The flag comes first. The report can make the view model clear or replace the request at once,
        // and that change of the request resets the flag.
        this.isRequestDone = true;

        this.source?.ScrollHandled.Execute(parameter: request);
    }

    private void Follow(IVirtualItemsSource followed)
    {
        this.onRowsChanged = (_, _) => this.SetRows(value: followed.Rows.Value);
        this.onScrollRequestChanged = (_, _) => this.SetScrollRequest(value: followed.ScrollRequest.Value);

        followed.Rows.PropertyChanged += this.onRowsChanged;
        followed.ScrollRequest.PropertyChanged += this.onScrollRequestChanged;
    }

    private void StopFollowing()
    {
        if (this.source is null)
        {
            return;
        }

        if (this.onRowsChanged is not null)
        {
            this.source.Rows.PropertyChanged -= this.onRowsChanged;
        }

        if (this.onScrollRequestChanged is not null)
        {
            this.source.ScrollRequest.PropertyChanged -= this.onScrollRequestChanged;
        }

        this.onRowsChanged = null;
        this.onScrollRequestChanged = null;
    }

    // The source can hold values already.
    private void ReadSource(IVirtualItemsSource read)
    {
        this.SetRows(value: read.Rows.Value);
        this.SetScrollRequest(value: read.ScrollRequest.Value);
    }

    private void Report()
    {
        this.isReportPending = false;

        // The layout that is pending brings the next report. After a scroll back to the place that the
        // control keeps, the control asks for the next report.
        if (this.view.IsRangePending || this.ReturnsToThePlace())
        {
            return;
        }

        ReportedRange range = this.Measure();

        // An action does not drop a report that equals the last one, thus the control does.
        if (range == this.ReportedRange)
        {
            return;
        }

        this.ReportedRange = range;
        this.source?.RangeReported.Execute(parameter: range);
    }

    // Scrolls back to the place that the control keeps, if a layout took the list to positions that the
    // control did not want rows for. Returns true when it scrolled. A panel that keeps its place has a
    // container for the first position of the place after the layout, and this method then does nothing.
    private bool ReturnsToThePlace() =>
        this.placeToKeep.Match(
            state: this,
            onSome: static (controller, place) =>
                controller.ReturnsTo(positions: place.Positions, scrolls: place.Scrolls),
            onNone: static _ => false);

    private bool ReturnsTo(ItemRange positions, int scrolls)
    {
        (int first, int last) = this.view.RangeOfTheContainers;

        // Before the layout, and in a list with no container, there is no place to compare. A list that
        // cannot scroll now gets a layout when it can.
        if (this.view.IsContainerLayoutPending || last < 0 || !this.CanScrollTo(position: positions.First))
        {
            return false;
        }

        // The scroll viewer also moves the list, for example to the end of a scroll area that became shorter.
        // Such a move stays in the positions that the control wants rows for. The source has those rows,
        // thus no row comes after the move and the panel stays there.
        ItemRange wanted = this.ReportedRange.Constructed;

        if (scrolls >= MostMissedScrolls
            || this.IsInTheRange(position: positions.First)
            || (first >= wanted.First && last < wanted.First + wanted.Count))
        {
            this.placeToKeep = Maybe<(ItemRange Positions, int Scrolls)>.None;

            return false;
        }

        this.placeToKeep = Maybe<(ItemRange Positions, int Scrolls)>.Some(value: (positions, scrolls + 1));

        // The rows of the place are there, because the control did not report the new part of the list. A
        // scroll puts a position at the nearest edge of the screen. After the scroll to the last position,
        // the first position is at the start of the screen or before it. Thus, the second scroll puts the
        // first position at the start of the screen, from each side.
        this.view.ScrollTo(position: Math.Min(val1: positions.First + positions.Count, val2: this.items.Count) - 1);
        this.view.ScrollTo(position: positions.First);

        // A panel that estimates its place can have the rows at an incorrect offset after the scroll. Its
        // next measure then moves the list again. Thus, the control asks for that measure now. The place
        // stays until the panel keeps it in a layout. The control also asks for a report, for a panel that
        // makes no layout here.
        this.view.InvalidatePanel();
        this.RequestReport();

        return true;
    }

    // The positions that show now, or none.
    private Maybe<ItemRange> PlaceThatShows()
    {
        (int first, int last) = this.view.RangeOfTheContainers;

        if (last < 0)
        {
            return Maybe<ItemRange>.None;
        }

        int end = Math.Min(val1: this.items.Count, val2: last + 1);

        ItemRange visible = this.PositionsThatShow(first: Math.Min(val1: first, val2: end), end: end).Visible;

        return visible.Count > 0 ? Maybe<ItemRange>.Some(value: visible) : Maybe<ItemRange>.None;
    }

    // Finds the positions that show now, and the positions that the control wants rows for.
    private ReportedRange Measure()
    {
        (int first, int last) = this.view.RangeOfTheContainers;

        int count = this.items.Count;

        if (last < 0)
        {
            return this.MeasureWithNoContainer(count: count);
        }

        // A container can be older than the count. Each range stays inside the list.
        int containersEnd = Math.Min(val1: count, val2: last + 1);
        int containersStart = Math.Min(val1: first, val2: containersEnd);
        int buffer = Math.Max(val1: 0, val2: this.bufferFor(arg: containersEnd - containersStart));

        // The sum stops at the largest number.
        int wantedEnd = buffer > int.MaxValue - containersEnd ? int.MaxValue : containersEnd + buffer;
        int start = Math.Max(val1: 0, val2: containersStart - buffer);
        int end = Math.Min(val1: count, val2: wantedEnd);

        (ItemRange visible, double firstAmount, double lastAmount) =
            this.PositionsThatShow(first: containersStart, end: containersEnd);

        return new ReportedRange(
            Visible: visible,
            Constructed: new ItemRange(First: start, Count: end - start),
            FirstVisibilityAmount: firstAmount,
            LastVisibilityAmount: lastAmount)
        {
            Ahead = wantedEnd - end
        };
    }

    // With no viewport, no position shows.
    private (ItemRange Visible, double First, double Last) PositionsThatShow(int first, int end) =>
        this.view.Viewport.Match(
            state: (Controller: this, First: first, End: end),
            onSome: static (state, viewport) =>
                state.Controller.PositionsThatShow(first: state.First, end: state.End, viewport: viewport),
            onNone: static _ => (Visible: ItemRange.Empty, First: 0.0, Last: 0.0));

    // Finds the positions with a container that are in the viewport. It also finds how much of the
    // first and of the last of them is in it. The panel can keep a container for a row that a control
    // above the list hides. Thus, a container is not always a row that shows. The rows are in one line
    // in the direction of the scroll, thus each row between the first and the last shows in full.
    private (ItemRange Visible, double First, double Last) PositionsThatShow(int first, int end, Interval viewport)
    {
        double firstAmount = 0.0;

        while (first < end && (firstAmount = this.AmountAt(position: first, viewport: viewport)) <= 0.0)
        {
            first++;
        }

        if (first == end)
        {
            return (Visible: ItemRange.Empty, First: 0.0, Last: 0.0);
        }

        double lastAmount = firstAmount;

        while (end - 1 > first && (lastAmount = this.AmountAt(position: end - 1, viewport: viewport)) <= 0.0)
        {
            end--;
        }

        // One position is the first and the last.
        return (
            Visible: new ItemRange(First: first, Count: end - first),
            First: firstAmount,
            Last: end - 1 == first ? firstAmount : lastAmount);
    }

    // The part of a position that is in the viewport. A position with no container at this instant gets its
    // container at the next layout, and that layout brings the next report.
    private double AmountAt(int position, Interval viewport) =>
        this.view.PlaceOf(position: position)
            .Match(
                state: viewport,
                onSome: static (viewport, place) =>
                    place.Length <= 0
                        ? 0.0
                        : Math.Max(
                            val1: 0.0,
                            val2: Math.Min(val1: place.SharedWith(other: viewport) / place.Length, val2: 1.0)),
                onNone: static _ => 1.0);

    // No container, with positions to show, means that the control is not laid out. This is also the
    // case after a change of the items. The panel clears its containers then, and makes them again at
    // the next layout. Thus, the last report stays. If it did not, the view model would drop its rows,
    // the items would change again, and the cycle would repeat without end.
    private ReportedRange MeasureWithNoContainer(int count)
    {
        int buffer = Math.Max(val1: 0, val2: this.bufferFor(arg: 0));

        // An empty list shows no position. The control wants rows for the positions that come.
        if (count == 0)
        {
            return ReportedRange.Empty with { Ahead = buffer };
        }

        // A list that was empty has no container until its next layout. The control wants rows for
        // its first positions now, so that they come before that layout.
        if (this.view.IsLoaded && this.ReportedRange.Constructed.Count == 0)
        {
            int wanted = Math.Min(val1: count, val2: buffer);

            return ReportedRange.Empty with
            {
                Constructed = new ItemRange(First: 0, Count: wanted),
                Ahead = buffer - wanted
            };
        }

        return this.ReportedRange;
    }
}
