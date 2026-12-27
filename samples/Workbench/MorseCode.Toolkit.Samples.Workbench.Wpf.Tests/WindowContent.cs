using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MorseCode.Controls.ViewModels;
using SodaFlow;
using SodaFlow.Functional;

namespace MorseCode.Toolkit.Samples.Workbench.Wpf.Tests;

/// <summary>
///     What the window shows at one moment, and the state of the view model at that moment. The assertions read it
///     after the application stops, because the elements of the window belong to its thread.
/// </summary>
/// <param name="Header">Each piece of text above the list.</param>
/// <param name="Rows">Each text in the list that is on the screen.</param>
/// <param name="Built">The number of row view models built, from the start.</param>
/// <param name="Alive">The number of row view models that are not yet disposed.</param>
/// <param name="Offset">The position of the first row that the view model gives.</param>
/// <param name="ScrollRequest">The scroll request that the list did not yet report.</param>
internal sealed record WindowContent(
    IReadOnlyList<string> Header,
    IReadOnlyList<string> Rows,
    int Built,
    int Alive,
    int Offset,
    Maybe<ScrollRequest> ScrollRequest)
{
    /// <summary>
    ///     Reads the window.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="viewModel">The view model of the window.</param>
    /// <param name="tracker">The tracker that counts the row view models.</param>
    /// <returns>What the window shows.</returns>
    public static WindowContent Read(MainWindow window, IWorkbenchViewModel viewModel, IRowTracker tracker) =>
        new(
            Header:
            [
                .. window.Header.Children.OfType<TextBlock>()
                    .SelectMany(selector: static text => text.Inlines)
                    .OfType<Run>()
                    .Select(selector: static run => run.Text)
            ],
            Rows:
            [
                .. TextIn(element: window.RowList)
                    .Where(predicate: static text => text.IsVisible)
                    .Select(selector: static text => text.Text)
            ],
            Built: Transaction.Run(f: tracker.BuiltCell.Sample),
            Alive: Transaction.Run(f: tracker.AliveCell.Sample),
            Offset: viewModel.Source.Rows.Value.Offset,
            ScrollRequest: viewModel.Source.ScrollRequest.Value);

    private static IEnumerable<TextBlock> TextIn(DependencyObject element) =>
        Enumerable.Range(start: 0, count: VisualTreeHelper.GetChildrenCount(reference: element))
            .Select(selector: index => VisualTreeHelper.GetChild(reference: element, childIndex: index))
            .SelectMany(selector: static child => child is TextBlock text ? [text] : TextIn(element: child));
}
