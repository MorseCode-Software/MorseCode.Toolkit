using System.Windows.Controls;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A row on the screen of a <see cref="ShownList" />.
/// </summary>
/// <param name="Index">The position of the row in the list.</param>
/// <param name="Id">The number of the <see cref="PanelRow" />, or -1 for a placeholder.</param>
/// <param name="Start">The distance from the start of the screen to the start of the row.</param>
/// <param name="Length">The length of the row.</param>
/// <param name="Container">The container that shows the row.</param>
internal sealed record ShownRow(int Index, int Id, double Start, double Length, ListBoxItem Container)
{
    /// <summary>
    ///     Gets the distance from the start of the screen to the end of the row.
    /// </summary>
    public double End => this.Start + this.Length;
}
