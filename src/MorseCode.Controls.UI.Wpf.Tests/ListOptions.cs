using System;
using System.Windows.Controls;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     The options of a <see cref="ShownList" />.
/// </summary>
internal sealed record ListOptions
{
    /// <summary>
    ///     Gets the type of the panel. A test can compare with the panel of WPF.
    /// </summary>
    public Type PanelType { get; init; } = typeof(VirtualizingRowPanel);

    /// <summary>
    ///     Gets the direction of the list.
    /// </summary>
    public Orientation Orientation { get; init; } = Orientation.Vertical;

    /// <summary>
    ///     Gets a value that says if the list uses its containers again.
    /// </summary>
    public VirtualizationMode Mode { get; init; } = VirtualizationMode.Recycling;

    /// <summary>
    ///     Gets the length of each row across the list.
    /// </summary>
    public double Across { get; init; } = 50;
}
