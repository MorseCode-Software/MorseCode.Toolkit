using System;
using System.Collections.Generic;
using SodaFlow.Functional;

namespace MorseCode.Controls.UI;

/// <summary>
///     What a <see cref="VirtualListController" /> needs from the control of a UI framework.
/// </summary>
internal interface IVirtualListView
{
    /// <summary>
    ///     Gets a value that says if the control is in a visual tree. The controller follows the source
    ///     only then.
    /// </summary>
    bool IsInTree { get; }

    /// <summary>
    ///     Gets a value that says if the framework loaded the control.
    /// </summary>
    bool IsLoaded { get; }

    /// <summary>
    ///     Gets a value that says if the list can scroll now. A list that does not show cannot.
    /// </summary>
    bool CanScroll { get; }

    /// <summary>
    ///     Gets a value that says if a change of a container, or of the panel, waits for its layout.
    /// </summary>
    bool IsContainerLayoutPending { get; }

    /// <summary>
    ///     Gets a value that says if the range of the containers is not correct before the next layout.
    /// </summary>
    bool IsRangePending { get; }

    /// <summary>
    ///     Gets a value that says if the list shows the end of its scroll area.
    /// </summary>
    bool IsAtTheEnd { get; }

    /// <summary>
    ///     Gets the first and the last position that has a container. The last is negative when no
    ///     position has one.
    /// </summary>
    (int First, int Last) RangeOfTheContainers { get; }

    /// <summary>
    ///     Gets the part of the panel that shows, or none when there is no panel.
    /// </summary>
    Maybe<Interval> Viewport { get; }

    /// <summary>
    ///     Finds the place of the container of a position, in the coordinates of <see cref="Viewport" />.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>The place, or none when the position has no container.</returns>
    Maybe<Interval> PlaceOf(int position);

    /// <summary>
    ///     Tells if a position has a container.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>True when it has one.</returns>
    bool HasContainer(int position);

    /// <summary>
    ///     Gets the positions that have a container, in order.
    /// </summary>
    /// <returns>The positions. A change of a container does not change this result.</returns>
    IEnumerable<int> PositionsWithAContainer();

    /// <summary>
    ///     Tells if the scroll viewer of the list shows the container of a position in full, or shows
    ///     nothing else.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>
    ///     True when it does. Also true when the position has a container and the list has no scroll
    ///     viewer.
    /// </returns>
    bool IsOnTheScreen(int position);

    /// <summary>
    ///     Tells if the panel put the container of a position before the start of the panel, where no
    ///     scroll can show it.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>True when it did.</returns>
    bool IsBeforeThePanel(int position);

    /// <summary>
    ///     Shows the new item of a position in the container that the position has.
    /// </summary>
    /// <param name="itemChange">The change.</param>
    /// <returns>True when the position has a container.</returns>
    bool Show(ItemChange itemChange);

    /// <summary>
    ///     Scrolls the list one time, so that a position shows.
    /// </summary>
    /// <param name="position">The position.</param>
    void ScrollTo(int position);

    /// <summary>
    ///     Makes the panel measure its rows again.
    /// </summary>
    void InvalidatePanel();

    /// <summary>
    ///     Runs an action on the UI thread, after the work that runs now and before the next layout.
    /// </summary>
    /// <param name="action">The action.</param>
    void Post(Action action);
}
