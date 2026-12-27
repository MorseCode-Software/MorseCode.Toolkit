using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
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

    // The position has its row, and the positions above it on the screen have placeholders. Their rows are higher and
    // push the position off the screen. The control reports the request when it shows the row, and not again later.
    [Test]
    [MatrixDataSource]
    public Task ARowStaysOnTheScreenWhenHigherRowsComeAboveIt(
        [Matrix(true, false)] bool isRequest,
        [Matrix(true, false)] bool isPanelOfAvalonia,
        [Matrix(200, 400)] int screenHeight) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);

                using ShownVirtual shown =
                    ShowWithPlaceholdersAbove(
                        model: model,
                        isPanelOfAvalonia: isPanelOfAvalonia,
                        screenHeight: screenHeight);

                Ask(model: model, shown: shown, isRequest: isRequest);

                double topBefore = TopOf(shown: shown, position: 103);
                int placeholdersBefore = PlaceholdersOf(shown: shown);
                int reportsBefore = model.ScrollReports.Count;

                model.Release();
                shown.Settle();

                await Assert.That(topBefore).IsBetween(minimum: 0, maximum: screenHeight - RowHeight);
                await Assert.That(placeholdersBefore).IsGreaterThan(minimum: 0);
                await Assert.That(PlaceholdersOf(shown: shown)).IsEqualTo(expected: 0);

                await Assert.That(TopOf(shown: shown, position: 103))
                    .IsBetween(minimum: 0, maximum: screenHeight - RowHeight);

                await Assert.That(reportsBefore).IsEqualTo(expected: isRequest ? 1 : 0);
                await Assert.That(model.ScrollReports.Count).IsEqualTo(expected: reportsBefore);
            });

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task AListThatTheUserScrolledStaysWhenHigherRowsCome(bool isRequest) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = ShowWithPlaceholdersAbove(model: model, isPanelOfAvalonia: false);

                Ask(model: model, shown: shown, isRequest: isRequest);
                shown.Scroller.Offset = new Vector(x: 0, y: 200);
                shown.Settle();
                model.Release();
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 200);
                await Assert.That(TopOf(shown: shown, position: 103)).IsNaN();
            });

    // The control showed position 103 and then went to position 700 for a new request, which the view model withdraws.
    // The rows that come then do not bring back position 103.
    [Test]
    public Task ARequestThatIsWithdrawnLeavesNoEarlierPosition() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                using ShownVirtual shown = new(model: model, buffer: 0);

                Give(first: 100, count: 20);
                model.Request(value: RequestFor(position: 103, number: 0));
                shown.Settle();

                double topOfTheFirst = TopOf(shown: shown, position: 103);

                model.Request(value: RequestFor(position: 700, number: 1));
                shown.Settle();
                model.Request(value: Maybe<ScrollRequest>.None);
                Give(first: 680, count: 40);

                await Assert.That(topOfTheFirst).IsBetween(minimum: 0, maximum: ScreenHeight - RowHeight);

                await Assert.That(TopOf(shown: shown, position: 700))
                    .IsBetween(minimum: 0, maximum: ScreenHeight - RowHeight);

                return;

                void Give(int first, int count)
                {
                    model.Give(
                        value: new VirtualRows(
                            TotalCount: 1000,
                            Offset: first,
                            Items:
                            [
                                .. Enumerable.Range(start: first, count: count)
                                    .Select(selector: static position => new VirtualRow(Position: position))
                            ]));

                    shown.Settle();
                }

                static Maybe<ScrollRequest> RequestFor(int position, long number) =>
                    Maybe<ScrollRequest>.Some(
                        value: new ScrollRequest(Position: position, Number: number, Attempt: 0));
            });

    // On a page, the panel of Avalonia 12 estimates the place of the position again after each scroll. The rows above it
    // are then placeholders again, and their rows push it away again. The model throws after 200 reports.
    [Test]
    public Task TheScrollsBackToAPositionHaveAnEnd() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);

                VirtualizingItemsControl list =
                    new(bufferFor: static _ => 0)
                    {
                        Source = model,
                        ItemTemplate = RowTemplate(heightOf: static position => position < 100 ? 60 : RowHeight),
                        ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingStackPanel())
                    };

                ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Disabled);

                ScrollViewer page = new() { Content = new StackPanel { Children = { list } } };
                using ShownIn shown = new(content: page, height: 400);

                list.ScrollIntoView(index: 300);
                shown.Settle();
                list.ScrollIntoView(index: 100);
                shown.Settle();
                model.Hold();
                page.Offset = default;
                shown.Settle();
                list.ScrollIntoView(index: 101);
                shown.Settle();
                model.Release();
                shown.Settle();

                int reports = model.Writes.Count;

                shown.Settle();

                await Assert.That(model.Writes.Count).IsEqualTo(expected: reports);
            });

    // An edit can move each row to a different position. The control then has no position to go back to.
    [Test]
    public Task AListWithANewCountDoesNotGoBackToThePosition() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = ShowWithPlaceholdersAbove(model: model, isPanelOfAvalonia: false);

                Ask(model: model, shown: shown, isRequest: true);
                model.Resize(total: 900);
                shown.Settle();
                model.Release();
                shown.Settle();

                double top = TopOf(shown: shown, position: 103);

                await Assert.That(top is >= 0 and <= ScreenHeight - RowHeight).IsFalse();
                await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [103]);
            });

    // A newer scroll replaces the position.
    [Test]
    public Task ANewerScrollReplacesThePositionThatRowsCanPushAway() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = ShowWithPlaceholdersAbove(model: model, isPanelOfAvalonia: false);

                Ask(model: model, shown: shown, isRequest: true);
                model.Request(position: 700);
                shown.Settle();
                model.Release();
                shown.Settle();

                await Assert.That(TopOf(shown: shown, position: 700))
                    .IsBetween(minimum: 0, maximum: ScreenHeight - RowHeight);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [103, 700], ordering: CollectionOrdering.Matching);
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

    // The rows from position 100 are there, and the list is at its start. The model gives no row until its release. The
    // rows before position 100 are higher than their placeholders.
    private static ShownVirtual ShowWithPlaceholdersAbove(
        VirtualModel model,
        bool isPanelOfAvalonia,
        int screenHeight = ScreenHeight)
    {
        ShownVirtual shown =
            isPanelOfAvalonia
                ? new ShownVirtual(model: model, buffer: 0, panel: static () => new VirtualizingStackPanel())
                : new ShownVirtual(model: model, buffer: 0);

        shown.List.ItemTemplate = RowTemplate(heightOf: static position => position < 100 ? 60 : RowHeight);
        shown.SetHeight(height: screenHeight);
        shown.List.ScrollIntoView(index: 300);
        shown.Settle();
        shown.List.ScrollIntoView(index: 100);
        shown.Settle();
        model.Hold();
        shown.Scroller.Offset = default;
        shown.Settle();

        return shown;
    }

    private static void Ask(VirtualModel model, ShownVirtual shown, bool isRequest)
    {
        if (isRequest)
        {
            model.Request(position: 103);
        }
        else
        {
            shown.List.ScrollIntoView(index: 103);
        }

        shown.Settle();
    }

    private static int PlaceholdersOf(ShownVirtual shown) =>
        shown.List.GetRealizedContainers().Count(predicate: static row => row.DataContext is RowPlaceholder);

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
