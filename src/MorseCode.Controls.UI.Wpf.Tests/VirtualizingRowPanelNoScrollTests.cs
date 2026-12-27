using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MorseCode.Controls.UI.Tests;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks the rows of a <see cref="VirtualizingRowPanel" /> that has no limit of its length, and that
///     no scroll viewer scrolls. A row with no container cannot come there.
/// </summary>
public sealed class VirtualizingRowPanelNoScrollTests
{
    private const int Count = 300;

    private const string ContentDoesNotScroll = "the scroll viewer of the list does not let its content scroll";
    private const string ScrollBarIsOff = "the scroll bar of the list is off, in a scroll viewer around the list";
    private const string NoScrollViewer = "the list has no scroll viewer, in a scroll viewer around the list";

    [Test]
    [Arguments(ContentDoesNotScroll)]
    [Arguments(ScrollBarIsOff)]
    [Arguments(NoScrollViewer)]
    public async Task AListWithNoLimitThatNoScrollViewerScrollsShowsEachRow(string cause)
    {
        using DispatcherThread thread = new();

        (int containers, bool isLastRowOnTheScreen) =
            await thread.Dispatcher.InvokeAsync(
                callback: () =>
                {
                    ItemsControl list = cause == NoScrollViewer ? new ItemsControl() : new ListBox();

                    list.ItemsSource = Enumerable.Range(start: 0, count: Count);

                    list.ItemsPanel =
                        new ItemsPanelTemplate(root: new FrameworkElementFactory(type: typeof(VirtualizingRowPanel)));

                    switch (cause)
                    {
                        case ContentDoesNotScroll:
                            ScrollViewer.SetCanContentScroll(element: list, canContentScroll: false);

                            break;
                        case ScrollBarIsOff:
                            ScrollViewer.SetVerticalScrollBarVisibility(
                                element: list,
                                verticalScrollBarVisibility: ScrollBarVisibility.Disabled);

                            break;
                    }

                    Window window =
                        Show(content: cause == ContentDoesNotScroll ? list : new ScrollViewer { Content = list });

                    // The scroll viewer that scrolls the rows: the one of the list, or the one around the list.
                    ScrollViewer scroller =
                        ShownVirtual.Descendants<ScrollViewer>(element: window)
                            .First(predicate: static viewer => viewer.ScrollableHeight > 0);

                    scroller.ScrollToEnd();
                    Settle();

                    int count = ContainersOf(list: list);

                    bool isOnTheScreen =
                        list.ItemContainerGenerator.ContainerFromIndex(index: Count - 1) is FrameworkElement last
                        && last.TransformToAncestor(ancestor: scroller)
                            .Transform(point: new Point(x: 0, y: last.ActualHeight))
                            .Y is > 0 and var bottom
                        && bottom <= scroller.ActualHeight + 0.5;

                    window.Close();

                    return (count, isOnTheScreen);
                });

        await Assert.That(containers).IsEqualTo(expected: Count);
        await Assert.That(isLastRowOnTheScreen).IsTrue();
    }

    [Test]
    public async Task AListFromLeftToRightWithNoLimitThatNoScrollViewerScrollsShowsEachRow()
    {
        using DispatcherThread thread = new();

        int containers =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    FrameworkElementFactory panel = new(type: typeof(VirtualizingRowPanel));
                    panel.SetValue(dp: VirtualizingRowPanel.OrientationProperty, value: Orientation.Horizontal);

                    ItemsControl list =
                        new()
                        {
                            ItemsSource = Enumerable.Range(start: 0, count: Count),
                            ItemsPanel = new ItemsPanelTemplate(root: panel)
                        };

                    Window window =
                        Show(
                            content: new ScrollViewer
                            {
                                Content = list,
                                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
                            });

                    int count = ContainersOf(list: list);
                    window.Close();

                    return count;
                });

        await Assert.That(containers).IsEqualTo(expected: Count);
    }

    // The first measure must not make a container for each row before the scroll viewer says that it scrolls the
    // panel.
    [Test]
    public async Task AListWithNoLimitThatItsScrollViewerScrollsNeverMakesAContainerForEachRow()
    {
        using DispatcherThread thread = new();

        int made =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    CountingListBox list =
                        new()
                        {
                            ItemsSource = Enumerable.Range(start: 0, count: 5000),
                            ItemsPanel = new ItemsPanelTemplate(
                                root: new FrameworkElementFactory(type: typeof(VirtualizingRowPanel)))
                        };

                    StackPanel parent = new();
                    parent.Children.Add(element: list);
                    Window window = Show(content: parent);
                    int count = list.Made;
                    window.Close();

                    return count;
                });

        await Assert.That(made).IsGreaterThan(minimum: 0);
        await Assert.That(made).IsLessThan(maximum: 60);
    }

    [Test]
    public async Task AChangeOfWhatScrollsTheListChangesTheRowsThatHaveAContainer()
    {
        using DispatcherThread thread = new();

        (int scrolled, int notScrolled, int scrolledAgain) =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    ListBox list =
                        new()
                        {
                            ItemsSource = Enumerable.Range(start: 0, count: Count),
                            ItemsPanel = new ItemsPanelTemplate(
                                root: new FrameworkElementFactory(type: typeof(VirtualizingRowPanel)))
                        };

                    StackPanel parent = new();
                    parent.Children.Add(element: list);
                    Window window = Show(content: new ScrollViewer { Content = parent });
                    int first = ContainersOf(list: list);

                    ScrollViewer.SetCanContentScroll(element: list, canContentScroll: false);
                    Settle();
                    int second = ContainersOf(list: list);

                    ScrollViewer.SetCanContentScroll(element: list, canContentScroll: true);
                    Settle();
                    int third = ContainersOf(list: list);

                    window.Close();

                    return (first, second, third);
                });

        await Assert.That(scrolled).IsLessThan(maximum: 60);
        await Assert.That(notScrolled).IsEqualTo(expected: Count);
        await Assert.That(scrolledAgain).IsLessThan(maximum: 60);
    }

    [Test]
    public async Task TheListControlWithNoLimitWhoseScrollBarIsOffShowsEachRow()
    {
        int containers =
            await ShownVirtual.Run(
                model: new VirtualModel(total: 60),
                options: new VirtualOptions
                {
                    Prepare = static list =>
                        ScrollViewer.SetVerticalScrollBarVisibility(
                            element: list,
                            verticalScrollBarVisibility: ScrollBarVisibility.Disabled)
                },
                test: static shown =>
                {
                    // The border gives the list a limit. A scroll viewer around the list gives none.
                    shown.Parent.Child = null;
                    shown.Parent.Child = new ScrollViewer { Content = shown.List };
                    shown.Settle();

                    return ContainersOf(list: shown.List);
                });

        await Assert.That(containers).IsEqualTo(expected: 60);
    }

    // The scroll viewer around the list shows the row, because the list does not scroll.
    [Test]
    public async Task AScrollToARowOfTheListControlThatShowsEachRowScrollsTheScrollViewerAroundIt()
    {
        (double offset, double extent) =
            await ShownVirtual.Run(
                model: new VirtualModel(total: 60),
                options: new VirtualOptions
                {
                    Prepare = static list =>
                        ScrollViewer.SetVerticalScrollBarVisibility(
                            element: list,
                            verticalScrollBarVisibility: ScrollBarVisibility.Disabled)
                },
                test: static shown =>
                {
                    ScrollViewer around = new();
                    shown.Parent.Child = null;
                    around.Content = shown.List;
                    shown.Parent.Child = around;
                    shown.Settle();

                    shown.List.ScrollIntoView(index: 40);
                    shown.Settle();

                    return (around.VerticalOffset, around.ExtentHeight);
                });

        // Each row is 20 high, and the screen is 200. The end of row 40 is at 820.
        await Assert.That(extent).IsEqualTo(expected: 1200);
        await Assert.That(offset).IsEqualTo(expected: 620);
    }

    private static int ContainersOf(ItemsControl list) =>
        Enumerable.Range(start: 0, count: list.Items.Count)
            .Count(predicate: index => list.ItemContainerGenerator.ContainerFromIndex(index: index) is not null);

    private static Window Show(UIElement content)
    {
        Window window =
            new()
            {
                Content = content,
                Left = -5000,
                Width = 300,
                Height = 400,
                ShowActivated = false,
                ShowInTaskbar = false
            };

        window.Show();
        Settle();

        return window;
    }

    private static void Settle() =>
        Dispatcher.CurrentDispatcher.Invoke(callback: static () => { }, priority: DispatcherPriority.ApplicationIdle);

    private sealed class CountingListBox : ListBox
    {
        public int Made { get; private set; }

        protected override DependencyObject GetContainerForItemOverride()
        {
            this.Made++;

            return base.GetContainerForItemOverride();
        }
    }
}
