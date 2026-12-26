using System;
using System.Windows.Controls;
using SodaFlow.Functional;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     The options of a <see cref="ShownVirtual" />.
/// </summary>
internal sealed record VirtualOptions
{
    /// <summary>
    ///     Gets the number of positions that the control adds on each side of the positions that show, or
    ///     none for the number of the control.
    /// </summary>
    public Maybe<int> Buffer { get; init; } = Maybe<int>.Some(value: 0);

    /// <summary>
    ///     Gets the height of each row.
    /// </summary>
    public double RowHeight { get; init; } = 20;

    /// <summary>
    ///     Gets the height of each placeholder, or none for a control with no placeholder template.
    /// </summary>
    public Maybe<double> PlaceholderHeight { get; init; } = Maybe<double>.Some(value: 20);

    /// <summary>
    ///     Gets the function that makes the panel, or none for the default panel of the control. It runs on
    ///     the thread of the control.
    /// </summary>
    public Maybe<Func<ItemsPanelTemplate>> Panel { get; init; } = Maybe<Func<ItemsPanelTemplate>>.None;

    /// <summary>
    ///     Gets a value that says if the control is visible at the start.
    /// </summary>
    public bool IsVisible { get; init; } = true;

    /// <summary>
    ///     Gets the change that a test makes to the control before it shows.
    /// </summary>
    public Action<VirtualizingItemsControl> Prepare { get; init; } = static _ => { };
}
