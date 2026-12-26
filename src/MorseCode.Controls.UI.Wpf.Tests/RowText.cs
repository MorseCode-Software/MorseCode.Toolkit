using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MorseCode.Controls.UI.Tests;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     The view that a row template builds in the tests of <see cref="VirtualizingItemsControl" />. It shows
///     the text of its row, and counts the views.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of TextBlock does not say what this view counts.
internal sealed class RowText : TextBlock
{
    // Each test runs on a thread of its own, and a template gives a view no arguments.
    [ThreadStatic]
    private static Counts? counts;

    /// <summary>
    ///     Makes a view, and counts it.
    /// </summary>
    // ReSharper disable once InheritdocConsiderUsage - The constructor of TextBlock does not count.
    public RowText()
    {
        Current.Views++;

        this.SetBinding(dp: TextProperty, binding: new Binding(path: nameof(VirtualRow.Text)));

        this.DataContextChanged +=
            static (_, args) =>
            {
                if (args.NewValue is RowPlaceholder)
                {
                    Current.PlaceholderRows++;
                }
            };
    }

    /// <summary>
    ///     Gets the number of views that this thread made.
    /// </summary>
    public static int Built => Current.Views;

    /// <summary>
    ///     Gets the number of times that a view of this thread got a placeholder as its row. Each one is a
    ///     defect of the control.
    /// </summary>
    public static int Placeholders => Current.PlaceholderRows;

    private static Counts Current => counts ??= new Counts();

    /// <summary>
    ///     Makes a row template with this view.
    /// </summary>
    /// <param name="height">The height of the view.</param>
    /// <returns>The template.</returns>
    public static DataTemplate Template(double height)
    {
        FrameworkElementFactory view = new(type: typeof(RowText));
        view.SetValue(dp: HeightProperty, value: height);

        return new DataTemplate { VisualTree = view };
    }

    private sealed class Counts
    {
        public int Views { get; set; }

        public int PlaceholderRows { get; set; }
    }
}
