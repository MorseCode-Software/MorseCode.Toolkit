using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks a <see cref="VirtualizingItemsControl" /> with its default panel. The rows have different heights, or
///     the parent gives the list no limit. A test that gives no height has rows of 20 on a screen of 200.
/// </summary>
public sealed class VirtualizingItemsControlRowPanelTests
{
    private const int RowHeight = 20;
    private const int ScreenHeight = 200;

    // The rows from position 500 are higher than the rows that showed. A request and a call of ScrollIntoView show the
    // row in full, and the control reports the request one time.
    [Test]
    [Arguments(40, true)]
    [Arguments(40, false)]
    [Arguments(150, true)]
    [Arguments(150, false)]
    public Task AScrollShowsARowInFullInAPartOfTheListWithHigherRows(int height, bool isRequest) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);

                using ShownVirtual shown =
                    Show(model: model, heightOf: position => position < 500 ? RowHeight : height);

                int[] positions = [726, 517, 995, 640];

                foreach (int position in positions)
                {
                    if (isRequest)
                    {
                        model.Request(position: position);
                    }
                    else
                    {
                        shown.List.ScrollIntoView(index: position);
                    }

                    shown.Settle();

                    await Assert.That(TopOf(shown: shown, position: position)).IsGreaterThanOrEqualTo(minimum: 0);

                    await Assert.That(TopOf(shown: shown, position: position) + height)
                        .IsLessThanOrEqualTo(maximum: ScreenHeight);
                }

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: isRequest ? positions : [], ordering: CollectionOrdering.Matching);
            });

    // The page is longer than the window in its direction, and the list is not on the screen at the start. The ListBox
    // of Avalonia also scrolls the page.
    [Test]
    [Arguments(Orientation.Vertical, true)]
    [Arguments(Orientation.Vertical, false)]
    [Arguments(Orientation.Horizontal, true)]
    public Task AScrollToAPositionAlsoScrollsThePageAroundTheList(Orientation orientation, bool isRequest) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);
                ScrollViewer page = shown.PutInAPage(orientation: orientation);

                if (isRequest)
                {
                    model.Request(position: 500);
                }
                else
                {
                    shown.List.ScrollIntoView(index: 500);
                }

                shown.Settle();
                Control? row = shown.List.ContainerFromIndex(index: 500);
                Point start = row?.TranslatePoint(point: default, relativeTo: page) ?? new Point(x: -1, y: -1);

                await Assert.That(start.X).IsBetween(minimum: 0, maximum: page.Viewport.Width - 1);
                await Assert.That(start.Y).IsBetween(minimum: 0, maximum: page.Viewport.Height - 20);
            });

    [Test]
    public Task TheWholeRowShowsOnThePageWhenItIsHigherThanItsPlaceholder() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);

                using ShownVirtual shown =
                    Show(model: model, heightOf: static position => position == 500 ? 90 : RowHeight);

                ScrollViewer page = shown.PutInAPage(orientation: Orientation.Vertical);

                // From the end of the list, the position goes to the top of the list. The page then shows the list only
                // as far as the placeholder, and the row is higher.
                model.Request(position: 999);
                shown.Settle();
                page.Offset = default;
                model.Hold();
                model.Request(position: 500);
                shown.Settle();

                double offsetForThePlaceholder = page.Offset.Y;

                model.Release();
                shown.Settle();

                Control? row = shown.List.ContainerFromIndex(index: 500);
                double top = row?.TranslatePoint(point: default, relativeTo: page)?.Y ?? -1;
                double bottom = top + (row?.Bounds.Height ?? 0);

                await Assert.That(page.Offset.Y).IsGreaterThan(minimum: offsetForThePlaceholder);
                await Assert.That(row?.Bounds.Height).IsEqualTo(expected: 90);
                await Assert.That(top).IsGreaterThanOrEqualTo(minimum: -0.5);
                await Assert.That(bottom).IsLessThanOrEqualTo(maximum: page.Viewport.Height + 0.5);
            });

    [Test]
    public Task AScrollToAPositionOfAListOnTheScreenDoesNotMoveThePage() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);
                ScrollViewer page = shown.PutInAPage(orientation: Orientation.Vertical);
                page.Offset = new Vector(x: 0, y: 950);
                shown.Settle();
                model.Request(position: 500);
                shown.Settle();

                await Assert.That(page.Offset.Y).IsEqualTo(expected: 950);
                await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [500]);
            });

    // The row comes after its placeholder, and the control scrolls again for it. A page that the user scrolled in
    // between stays. A new wish of the app for the same position moves it again.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task APageThatTheUserScrolledStaysWhenTheRowComes(bool isRequest) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 40, placeholderHeight: 20);

                ScrollViewer page = shown.PutInAPage(orientation: Orientation.Vertical);
                model.Hold();
                Ask();
                double offsetForThePlaceholder = page.Offset.Y;
                page.Offset = new Vector(x: 0, y: 300);
                shown.Settle();
                model.Release();
                shown.Settle();
                double offsetForTheRow = page.Offset.Y;
                Ask();

                await Assert.That(offsetForThePlaceholder).IsGreaterThan(minimum: 800);
                await Assert.That(offsetForTheRow).IsEqualTo(expected: 300);
                await Assert.That(page.Offset.Y).IsGreaterThan(minimum: 800);

                return;

                void Ask()
                {
                    if (isRequest)
                    {
                        model.Request(position: 500);
                    }
                    else
                    {
                        shown.List.ScrollIntoView(index: 500);
                    }

                    shown.Settle();
                }
            });

    // This panel does not scroll. The container of position 8 is below the list, and the page cannot show it.
    [Test]
    public Task APositionThatTheListCannotShowDoesNotMoveThePage() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, panel: static () => new RecyclingPanel());
                ScrollViewer page = shown.PutInAPage(orientation: Orientation.Vertical);

                shown.List.ScrollIntoView(index: 8);
                shown.Settle();

                bool hasContainer = shown.List.ContainerFromIndex(index: 8) is not null;

                await Assert.That(hasContainer).IsTrue();
                await Assert.That(page.Offset.Y).IsEqualTo(expected: 0);
            });

    // This panel does not scroll. Position 8 has a container below the screen, and position 500 has no container. With
    // the large buffer, position 500 has its row already. The control keeps the request and tries again, but not without
    // end, and then reports the request.
    [Test]
    [Arguments(8, 0)]
    [Arguments(500, 0)]
    [Arguments(500, 600)]
    public Task ARequestThatThePanelCannotShowIsReportedAfterALimitedNumberOfTries(int position, int buffer) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                RecyclingPanel panel = new();
                using ShownVirtual shown = new(model: model, buffer: buffer, panel: () => panel);
                shown.SetHeight(height: 100);

                model.Request(position: position);
                shown.Settle();

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [position], ordering: CollectionOrdering.Matching);

                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);
                await Assert.That(panel.ScrollsAsked).IsEqualTo(expected: 3);
            });

    // A template with no scroll viewer gives the control no screen to compare a row with.
    [Test]
    public Task ARequestIsReportedWhenTheTemplateHasNoScrollViewer() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 5);
                using ShownVirtual shown = new(model: model, buffer: 0);

                shown.List.Template =
                    new FuncControlTemplate<VirtualizingItemsControl>(
                        build: static (control, scope) =>
                            new ItemsPresenter { Name = "PART_ItemsPresenter", ItemsPanel = control.ItemsPanel }
                                .RegisterInNameScope(scope: scope));

                shown.Settle();
                model.Request(position: 3);
                shown.Settle();

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [3], ordering: CollectionOrdering.Matching);
            });

    // Each parent measures the list with no limit of its height. The list is as high as its five rows.
    [Test]
    [Arguments(nameof(StackPanel))]
    [Arguments(nameof(Grid))]
    [Arguments(nameof(ScrollViewer))]
    [Arguments(nameof(Popup))]
    public Task AListInAParentThatGivesNoLimitShowsEachRow(string parent) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualizingItemsControl list = MakeList(model: new VirtualModel(total: 5));
                using ShownIn shown = new(content: ParentOf(list: list, parent: parent), height: ScreenHeight);

                await Assert.That(list.GetRealizedContainers().Count()).IsEqualTo(expected: 5);
                await Assert.That(ViewportOf(list: list)).IsEqualTo(expected: 5.0 * RowHeight);
            });

    // A long list is as high as the window, and it scrolls. It makes containers only for the rows that the window has
    // place for, also after the window gets a different height.
    [Test]
    [Arguments(nameof(StackPanel))]
    [Arguments(nameof(ScrollViewer))]
    [Arguments(nameof(Popup))]
    public Task ALongListInAParentThatGivesNoLimitIsAsHighAsTheWindow(string parent) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualizingItemsControl list = MakeList(model: new VirtualModel(total: 1_000_000));
                using ShownIn shown = new(content: ParentOf(list: list, parent: parent), height: ScreenHeight);

                int[] heights = [ScreenHeight, 2 * ScreenHeight, ScreenHeight / 2];

                foreach (int height in heights)
                {
                    shown.SetHeight(height: height);

                    await Assert.That(ViewportOf(list: list)).IsEqualTo(expected: height);
                    await Assert.That(list.GetRealizedContainers().Count()).IsEqualTo(expected: height / RowHeight);
                }

                list.ScrollIntoView(index: 999_999);
                shown.Settle();

                await Assert.That(list.ContainerFromIndex(index: 999_999)).IsNotNull();
            });

    // No scroll viewer scrolls the list here. A row with no container cannot come. Thus, each row has one.
    [Test]
    public Task AListWithNoLimitWhoseScrollBarIsOffShowsEachRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualizingItemsControl list = MakeList(model: new VirtualModel(total: 60));

                ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Disabled);

                using ShownIn shown =
                    new(content: ParentOf(list: list, parent: nameof(ScrollViewer)), height: ScreenHeight);

                await Assert.That(list.GetRealizedContainers().Count()).IsEqualTo(expected: 60);
            });

    // The list has a limit here. The height of the window does not change the screen of the list.
    [Test]
    public Task AListWithALimitOfItsOwnKeepsItWhenTheWindowChanges() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualizingItemsControl list = MakeList(model: new VirtualModel(total: 1000));
                list.MaxHeight = 60;

                using ShownIn shown =
                    new(content: new StackPanel { Children = { list } }, height: ScreenHeight);

                shown.SetHeight(height: 2 * ScreenHeight);

                await Assert.That(ViewportOf(list: list)).IsEqualTo(expected: 60);
            });

    // A window that is as large as its content grows with the rows that come, and gets smaller with the rows that go.
    [Test]
    public Task AWindowAsLargeAsItsContentFollowsTheNumberOfRows() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 3);
                VirtualizingItemsControl list = MakeList(model: model);
                using ShownIn shown = new(content: new StackPanel { Children = { list } });

                int[] totals = [3, 12, 2];

                foreach (int total in totals)
                {
                    model.Resize(total: total);
                    shown.Settle();

                    await Assert.That(shown.WindowHeight).IsEqualTo(expected: total * RowHeight);
                    await Assert.That(ViewportOf(list: list)).IsEqualTo(expected: total * RowHeight);
                }
            });

    // A list whose row views have the heights that the function gives for their positions.
    // The content of each row loads one time, after the layout that shows the row. The row has no height until then.
    // The first rows show, a second scroll to the same place stays there, and the control does not report ranges
    // without end. The model of the test throws after 200 reports.
    [Test]
    public Task RowsThatGetTheirHeightsAfterTheFirstLayoutShowFromTheFirstRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 200);
                HashSet<int> loaded = [];

                using ShownVirtual shown = new(model: model, buffer: 10);

                shown.List.ItemTemplate =
                    new FuncDataTemplate<object>(
                        build: (_, _) =>
                        {
                            Border view = new() { Height = 0 };

                            view.DataContextChanged +=
                                (_, _) =>
                                {
                                    if (view.DataContext is VirtualRow row && loaded.Add(item: row.Position))
                                    {
                                        view.Height = 0;
                                        Dispatcher.UIThread.Post(action: () => view.Height = RowHeight);
                                    }
                                    else
                                    {
                                        view.Height = RowHeight;
                                    }
                                };

                            return view;
                        },
                        supportsRecycling: true);

                SettleLateRows(shown: shown);

                await Assert.That(TopOf(shown: shown, position: 0)).IsEqualTo(expected: 0);
                await Assert.That(TopOf(shown: shown, position: 9)).IsEqualTo(expected: 9 * RowHeight);
                await Assert.That(shown.Scroller.Extent.Height).IsEqualTo(expected: 200 * RowHeight);

                for (int scroll = 0; scroll < 2; scroll++)
                {
                    shown.Scroller.Offset = new Vector(x: 0, y: 100 * RowHeight);
                    SettleLateRows(shown: shown);
                }

                await Assert.That(TopOf(shown: shown, position: 100)).IsEqualTo(expected: 0);
                await Assert.That(TopOf(shown: shown, position: 109)).IsEqualTo(expected: 9 * RowHeight);
                await Assert.That(shown.Scroller.Extent.Height).IsEqualTo(expected: 200 * RowHeight);
            });

    private static void SettleLateRows(ShownVirtual shown)
    {
        for (int pass = 0; pass < 4; pass++)
        {
            shown.Settle();
        }
    }

    private static ShownVirtual Show(IVirtualItemsSource model, Func<int, int> heightOf)
    {
        ShownVirtual shown = new(model: model, buffer: 10);
        shown.List.ItemTemplate = RowTemplate(heightOf: heightOf);
        shown.Settle();

        return shown;
    }

    private static FuncDataTemplate<object> RowTemplate(Func<int, int> heightOf) =>
        new(
            build: (_, _) =>
            {
                Border view = new();

                view.DataContextChanged +=
                    (_, _) =>
                        view.Height = view.DataContext is VirtualRow row ? heightOf(arg: row.Position) : RowHeight;

                return view;
            },
            supportsRecycling: true);

    // The top of the container of a position on the screen, or NaN for a position with no container.
    private static double TopOf(ShownVirtual shown, int position) =>
        shown.List.ContainerFromIndex(index: position)
            ?.TranslatePoint(point: default, relativeTo: shown.Scroller)
            ?.Y
        ?? double.NaN;

    private static VirtualizingItemsControl MakeList(IVirtualItemsSource model) =>
        new() { Source = model, ItemTemplate = RowTemplate(heightOf: static _ => RowHeight) };

    private static Control ParentOf(Control list, string parent) =>
        parent switch
        {
            nameof(StackPanel) => new StackPanel { Children = { list } },
            nameof(Grid) => new Grid { RowDefinitions = new RowDefinitions(s: "Auto,*"), Children = { list } },
            nameof(ScrollViewer) => new ScrollViewer { Content = list },
            nameof(Popup) => new Popup { Child = new StackPanel { Children = { list } }, IsOpen = true },
            _ => throw new ArgumentOutOfRangeException(paramName: nameof(parent))
        };

    // The height of the screen of the list itself, and not of a scroll viewer around it.
    private static double ViewportOf(Visual list) =>
        list.GetVisualDescendants().OfType<ScrollViewer>().First().Viewport.Height;

    // A window with a content of the test. With no height, the window is as high as its content.
    private sealed class ShownIn : IDisposable
    {
        private readonly Window window;

        public ShownIn(Control content)
            : this(window: new Window { Content = content, Width = 300, SizeToContent = SizeToContent.Height })
        {
        }

        public ShownIn(Control content, double height)
            : this(window: new Window { Content = content, Width = 300, Height = height })
        {
        }

        private ShownIn(Window window)
        {
            this.window = window;
            this.window.Show();
            this.Settle();
        }

        public double WindowHeight => this.window.ClientSize.Height;

        public void SetHeight(double height)
        {
            this.window.Height = height;
            this.Settle();
        }

        public void Settle()
        {
            for (int pass = 0; pass < 8; pass++)
            {
                Dispatcher.UIThread.RunJobs();
                this.window.UpdateLayout();
            }
        }

        public void Dispose() => this.window.Close();
    }
}
