using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Threading;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks the rows of a <see cref="VirtualizingRowPanel" /> that has no limit of its length, and that no scroll
///     viewer scrolls. A row with no container cannot come there.
/// </summary>
public sealed class VirtualizingRowPanelNoScrollTests
{
    private const int Count = 300;
    private const int ScreenHeight = 400;

    private const string ScrollBarIsOff = "the scroll bar of the list is off";
    private const string NoScrollViewer = "the list has no scroll viewer";

    [Test]
    [Arguments(ScrollBarIsOff)]
    [Arguments(NoScrollViewer)]
    public Task AListWithNoLimitThatNoScrollViewerScrollsShowsEachRow(string cause) =>
        TestApplication.Run(
            test: async () =>
            {
                ItemsControl list = cause == NoScrollViewer ? new ItemsControl() : new ListBox();

                list.ItemsSource = Enumerable.Range(start: 0, count: Count).ToList();
                list.ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel());

                if (cause == ScrollBarIsOff)
                {
                    ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Disabled);
                }

                // The scroll viewer around the list scrolls the list as one element.
                ScrollViewer around = new() { Content = list };
                Window window = Show(content: around);

                around.Offset = new Vector(x: 0, y: around.Extent.Height - around.Viewport.Height);
                Settle(window: window);

                int containers = list.GetRealizedContainers().Count();

                bool isLastRowOnTheScreen =
                    list.ContainerFromIndex(index: Count - 1) is { } last
                    && last.TranslatePoint(point: new Point(x: 0, y: last.Bounds.Height), relativeTo: around)
                        is { Y: > 0 and var bottom }
                    && bottom <= around.Bounds.Height + 0.5;

                window.Close();

                await Assert.That(containers).IsEqualTo(expected: Count);
                await Assert.That(isLastRowOnTheScreen).IsTrue();
            });

    [Test]
    public Task AListFromLeftToRightWithNoLimitThatNoScrollViewerScrollsShowsEachRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                ItemsControl list =
                    new()
                    {
                        ItemsSource = Enumerable.Range(start: 0, count: Count).ToList(),
                        ItemsPanel =
                            new FuncTemplate<Panel?>(
                                func: static () => new VirtualizingRowPanel { Orientation = Orientation.Horizontal })
                    };

                Window window =
                    Show(
                        content: new ScrollViewer
                        {
                            Content = list,
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
                        });

                int containers = list.GetRealizedContainers().Count();
                window.Close();

                await Assert.That(containers).IsEqualTo(expected: Count);
            });

    // The first measure must not make a container for each row before the panel knows that its scroll viewer scrolls
    // it.
    [Test]
    public Task AListWithNoLimitThatItsScrollViewerScrollsNeverMakesAContainerForEachRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                ListBox list =
                    new()
                    {
                        ItemsSource = Enumerable.Range(start: 0, count: 5000).ToList(),
                        ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel())
                    };

                int prepared = 0;
                list.ContainerPrepared += (_, _) => prepared++;

                StackPanel parent = new();
                parent.Children.Add(item: list);
                Window window = Show(content: parent);
                window.Close();

                await Assert.That(prepared).IsGreaterThan(minimum: 0);
                await Assert.That(prepared).IsLessThan(maximum: 60);
            });

    [Test]
    public Task AChangeOfWhatScrollsTheListChangesTheRowsThatHaveAContainer() =>
        TestApplication.Run(
            test: static async () =>
            {
                ListBox list =
                    new()
                    {
                        ItemsSource = Enumerable.Range(start: 0, count: Count).ToList(),
                        ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel())
                    };

                StackPanel parent = new();
                parent.Children.Add(item: list);
                Window window = Show(content: new ScrollViewer { Content = parent });
                int scrolled = list.GetRealizedContainers().Count();

                ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Disabled);
                Settle(window: window);
                int notScrolled = list.GetRealizedContainers().Count();

                ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Auto);
                Settle(window: window);
                int scrolledAgain = list.GetRealizedContainers().Count();

                window.Close();

                await Assert.That(scrolled).IsLessThan(maximum: 60);
                await Assert.That(notScrolled).IsEqualTo(expected: Count);
                await Assert.That(scrolledAgain).IsLessThan(maximum: 60);
            });

    private static Window Show(Control content)
    {
        Window window = new() { Content = content, Width = 300, Height = ScreenHeight };

        window.Show();
        Settle(window: window);

        return window;
    }

    private static void Settle(Layoutable window)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}
