using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks how a <see cref="VirtualizingItemsControl" /> scrolls for a request of its source and for a call
///     of <see cref="VirtualizingItemsControl.ScrollIntoView" />, and when a scroll of the user ends the wait.
/// </summary>
public sealed class VirtualizingItemsControlScrollTests
{
    // The position that rows above it can push off the screen.
    private const int HeldPosition = 103;

    [Test]
    public async Task ARequestMadeBeforeTheControlIsBoundScrollsAndIsCleared()
    {
        VirtualModel model = new(total: 1000);
        model.Request(position: 500);

        IReadOnlyList<string> texts = await ShownVirtual.Run(model: model, test: static shown => shown.Texts);

        await Assert.That(texts).Contains(expected: "Row 500");
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [500]);
        await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);
    }

    // The rows are higher than the placeholders. Thus, the rows that come move the position off the screen, and only a
    // scroll after them shows it.
    [Test]
    [Arguments(20)]
    [Arguments(90)]
    [Arguments(5)]
    public async Task ARequestShowsItsRowWithRowsOfADifferentHeightFromThePlaceholders(int rowHeight)
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<(int Position, string Text, double Start)> places =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { RowHeight = rowHeight },
                test: shown =>
                {
                    model.Request(position: 500);
                    shown.Settle();

                    return shown.Places;
                });

        double start = places.Single(predicate: static place => place.Position == 500).Start;

        await Assert.That(places.Select(selector: static place => place.Text)).Contains(expected: "Row 500");

        await Assert.That(places.Select(selector: static place => place.Text))
            .DoesNotContain(expected: ShownVirtual.Placeholder);

        await Assert.That(start).IsBetween(minimum: 0, maximum: 200 - rowHeight);
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [500]);
    }

    [Test]
    public async Task ARequestBeyondTheCountWaitsForTheCount()
    {
        VirtualModel model = new(total: 10);

        (int before, IReadOnlyList<string> texts) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Request(position: 50);
                    shown.Settle();
                    int reports = model.ScrollReports.Count;
                    model.Resize(total: 100);
                    shown.Settle();

                    return (reports, shown.Texts);
                });

        await Assert.That(before).IsEqualTo(expected: 0);
        await Assert.That(texts).Contains(expected: "Row 50");
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [50]);
    }

    [Test]
    public async Task ANegativeRequestIsClearedWithoutAScroll()
    {
        VirtualModel model = new(total: 1000);

        double offset =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    shown.ScrollTo(offset: 400);
                    model.Request(position: -1);
                    shown.Settle();

                    return shown.Scroller.VerticalOffset;
                });

        await Assert.That(offset).IsEqualTo(expected: 400);
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [-1]);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ARequestToAListThatIsHiddenScrollsWhenTheListShows(bool isHiddenFromTheStart)
    {
        VirtualModel model = new(total: 1000);

        (int before, IReadOnlyList<string> texts) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { IsVisible = !isHiddenFromTheStart },
                test: shown =>
                {
                    if (!isHiddenFromTheStart)
                    {
                        shown.Parent.Visibility = Visibility.Collapsed;
                        shown.Settle();
                    }

                    model.Request(position: 500);
                    shown.Settle();
                    int reports = model.ScrollReports.Count;
                    shown.Parent.Visibility = Visibility.Visible;
                    shown.List.Visibility = Visibility.Visible;
                    shown.Settle();

                    return (reports, shown.Texts);
                });

        await Assert.That(before).IsEqualTo(expected: 0);
        await Assert.That(texts).Contains(expected: "Row 500");
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [500]);
    }

    [Test]
    public async Task AScrollOfTheUserEndsTheWaitOfARequest()
    {
        VirtualModel model = new(total: 1000);

        (double offset, double next) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Hold();
                    model.Request(position: 500);
                    shown.Settle();
                    shown.ScrollTo(offset: 2000);
                    model.Release();
                    shown.Settle();
                    double left = shown.Scroller.VerticalOffset;

                    // A new request scrolls again.
                    model.Request(position: 700);
                    shown.Settle();

                    return (left, shown.Scroller.VerticalOffset);
                });

        await Assert.That(offset).IsEqualTo(expected: 2000);
        await Assert.That(next).IsEqualTo(expected: 701 * 20 - 200);
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [700]);
    }

    [Test]
    [Arguments(20)]
    [Arguments(90)]
    public async Task ScrollIntoViewShowsARowThatNothingBuiltYet(int rowHeight)
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<(int Position, string Text, double Start)> places =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { RowHeight = rowHeight },
                test: static shown =>
                {
                    shown.List.ScrollIntoView(index: 600);
                    shown.Settle();

                    return shown.Places;
                });

        (int _, string text, double start) = places.Single(predicate: static place => place.Position == 600);

        await Assert.That(text).IsEqualTo(expected: "Row 600");
        await Assert.That(start).IsBetween(minimum: 0, maximum: 200 - rowHeight);
        await Assert.That(model.ScrollReports).IsEmpty();
    }

    [Test]
    public async Task ScrollIntoViewEndsTheWaitOfARequest()
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Hold();
                    model.Request(position: 500);
                    shown.Settle();
                    shown.List.ScrollIntoView(index: 50);
                    model.Release();
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).Contains(expected: "Row 50");
        await Assert.That(model.ScrollReports).IsEmpty();
    }

    [Test]
    [Arguments(-1)]
    [Arguments(1000)]
    public async Task ScrollIntoViewOfAPositionOutsideTheListDoesNotScroll(int index)
    {
        double offset =
            await ShownVirtual.Run(
                model: new VirtualModel(total: 1000),
                test: shown =>
                {
                    shown.ScrollTo(offset: 400);
                    shown.List.ScrollIntoView(index: index);
                    shown.Settle();

                    return shown.Scroller.VerticalOffset;
                });

        await Assert.That(offset).IsEqualTo(expected: 400);
    }

    [Test]
    public async Task ScrollIntoViewOnAnotherThreadThrowsAndKeepsTheRequestThatWaits()
    {
        VirtualModel model = new(total: 1000);

        (bool isRefused, IReadOnlyList<string> texts) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Hold();
                    model.Request(position: 500);
                    shown.Settle();
                    VirtualizingItemsControl list = shown.List;

                    bool threw =
                        Task.Run(
                                function: () =>
                                {
                                    try
                                    {
                                        list.ScrollIntoView(index: 3);

                                        return false;
                                    }
                                    catch (InvalidOperationException)
                                    {
                                        return true;
                                    }
                                })
                            .GetAwaiter()
                            .GetResult();

                    model.Release();
                    shown.Settle();

                    return (threw, shown.Texts);
                });

        await Assert.That(isRefused).IsTrue();
        await Assert.That(texts).Contains(expected: "Row 500");
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [500]);
    }

    [Test]
    [Arguments(90)]
    [Arguments(12)]
    public async Task AScrollToTheEndShowsTheLastRowAndAScrollBackStays(int rowHeight)
    {
        VirtualModel model = new(total: 1000);

        (IReadOnlyList<string> atTheEnd, double before, double after) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { RowHeight = rowHeight },
                test: shown =>
                {
                    model.Hold();
                    shown.Scroller.ScrollToEnd();
                    shown.Settle();
                    model.Release();
                    shown.Settle();
                    IReadOnlyList<string> last = shown.Texts;
                    double back = shown.Scroller.VerticalOffset - 500;
                    shown.ScrollTo(offset: back);

                    return (last, back, shown.Scroller.VerticalOffset);
                });

        await Assert.That(atTheEnd).Contains(expected: "Row 999");
        await Assert.That(after).IsEqualTo(expected: before).Within(tolerance: 1);
    }

    // A jump into a part with no rows shows placeholders. The rows that take their places are much higher, and the
    // first position stays at the top.
    [Test]
    public async Task RowsThatReplacePlaceholdersDoNotMoveTheRowAtTheTopOfTheScreen()
    {
        VirtualModel model = new(total: 100_000);

        (int before, int after, double start) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { RowHeight = 110 },
                test: shown =>
                {
                    model.Hold();
                    shown.ScrollTo(offset: shown.Scroller.ExtentHeight / 2);
                    int first = shown.Places[index: 0].Position;
                    model.Release();
                    shown.Settle();

                    return (first, shown.Places[index: 0].Position, shown.Places[index: 0].Start);
                });

        await Assert.That(after).IsEqualTo(expected: before);
        await Assert.That(start).IsBetween(minimum: -110, maximum: 0);
    }

    // The panel keeps the container of the row with the focus, also far from the screen. The control does not want a
    // row for that position. Thus, it must scroll there, and not wait for the row.
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    public async Task ARequestForTheRowWithTheFocusOffTheScreenShowsIt()
    {
        VirtualModel model = new(total: 1000);

        (bool isKept, IReadOnlyList<string> texts) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    FrameworkElement focused = shown.Containers[index: 2].Container;
                    focused.Focusable = true;
                    focused.Focus();
                    shown.ScrollTo(offset: 10_000);
                    bool hasContainer = shown.Containers.Any(predicate: static pair => pair.Position == 2);
                    model.Request(position: 2);
                    shown.Settle();

                    return (hasContainer, shown.Texts);
                });

        await Assert.That(isKept).IsTrue();
        await Assert.That(texts).Contains(expected: "Row 2");
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [2]);
    }

    // Each change can come while rows are late. In the end, each position on the screen has its row, and the rows leave
    // no space between them.
    [Test]
    [Arguments(1, true)]
    [Arguments(2, false)]
    [Arguments(3, true)]
    public async Task RandomChangesEndWithEachRowInItsPlace(int seed, bool recycles)
    {
        VirtualModel model = new(total: 2000);

        string problem =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions
                {
                    Buffer = Maybe<int>.None,
                    RowHeight = 47,
                    Prepare = list => list.RecyclesRowViews = recycles
                },
                test: shown =>
                {
                    shown.WaitsForDrawing = false;
                    Random random = new(Seed: seed);
                    int total = 2000;

                    for (int step = 0; step < 150; step++)
                    {
                        bool isLate = random.Next(maxValue: 2) == 0;

                        if (isLate)
                        {
                            model.Hold();
                        }

                        int request = -1;

                        switch (random.Next(maxValue: 6))
                        {
                            case 0:
                                shown.ScrollTo(offset: random.NextDouble() * shown.Scroller.ExtentHeight);

                                break;
                            case 1:
                                shown.ScrollTo(
                                    offset: shown.Scroller.VerticalOffset
                                            + random.Next(minValue: -300, maxValue: 300));

                                break;
                            case 2:
                                total = random.Next(maxValue: 3000);
                                model.Resize(total: total);

                                break;
                            case 3:
                                total = Math.Max(val1: 0, val2: total + random.Next(minValue: -5, maxValue: 6));
                                model.Resize(total: total);

                                break;
                            case 4 when total > 0:
                                request = random.Next(maxValue: total);
                                model.Request(position: request);

                                break;
                            case 5 when total > 0:
                                request = random.Next(maxValue: total);
                                shown.List.ScrollIntoView(index: request);

                                break;
                        }

                        if (isLate)
                        {
                            shown.Settle();
                            model.Release();
                        }

                        shown.Settle();
                        model.Writes.Clear();

                        IReadOnlyList<(int Position, string Text, double Start)> places = shown.Places;

                        bool isRight =
                            places.All(predicate: static place => place.Text == $"Row {place.Position}")
                            && places.Zip(
                                    second: places.Skip(count: 1),
                                    resultSelector: static (place, next) =>
                                        next.Position == place.Position + 1
                                        && Math.Abs(value: next.Start - place.Start - 47) <= 1)
                                .All(predicate: static isNext => isNext)
                            && places.Count >= Math.Min(val1: total, val2: 5)
                            && (request < 0 || places.Any(predicate: place => place.Position == request));

                        if (!isRight)
                        {
                            return $"step {step}, total {total}, request {request}: "
                                   + string.Join(separator: ", ", values: places);
                        }
                    }

                    return string.Empty;
                });

        await Assert.That(problem).IsEqualTo(expected: string.Empty);
    }

    // The clear of a request can take a moment. Until then, a change of the count must not scroll again.
    [Test]
    public async Task ARequestThatTheViewModelDidNotClearYetDoesNotScrollAgain()
    {
        VirtualModel model = new(total: 1000) { KeepsHandledRequest = true };

        double offset =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Request(position: 500);
                    shown.Settle();
                    shown.ScrollTo(offset: 400);
                    model.Resize(total: 1001);
                    shown.Settle();

                    return shown.Scroller.VerticalOffset;
                });

        await Assert.That(offset).IsEqualTo(expected: 400);
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [500]);
    }

    [Test]
    public async Task ARequestThatTheViewModelMakesAgainScrollsAgain()
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Request(position: 500);
                    shown.Settle();
                    shown.ScrollTo(offset: 0);
                    model.Request(position: 500);
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).Contains(expected: "Row 500");

        await Assert.That(model.ScrollReports)
            .IsEquivalentTo(expected: [500, 500], ordering: CollectionOrdering.Matching);
    }

    // The position has its row, and the positions above it on the screen have placeholders. Their rows are higher and push
    // the position off the screen. The control reports the request when it shows the row, and not again later.
    [Test]
    [MatrixDataSource]
    public async Task ARowStaysOnTheScreenWhenHigherRowsComeAboveIt(
        [Matrix(true, false)] bool isRequest,
        [Matrix(true, false)] bool isPanelOfWpf,
        [Matrix(200, 400)] int screenHeight)
    {
        VirtualModel model = new(total: 1000);

        (double before, int placeholdersBefore, int reportsBefore, double after, int placeholdersAfter) =
            await ShownVirtual.Run(
                model: model,
                options: OptionsWithHigherRowsAbove(isPanelOfWpf: isPanelOfWpf),
                test: shown =>
                {
                    ShowWithPlaceholdersAbove(model: model, shown: shown, screenHeight: screenHeight);
                    AskForTheHeldPosition(model: model, shown: shown, isRequest: isRequest);

                    double top = TopOf(shown: shown, position: HeldPosition);
                    int placeholders = PlaceholdersOf(shown: shown);
                    int reports = model.ScrollReports.Count;

                    model.Release();
                    shown.Settle();

                    return (top, placeholders, reports, TopOf(shown: shown, position: HeldPosition),
                        PlaceholdersOf(shown: shown));
                });

        await Assert.That(before).IsBetween(minimum: 0, maximum: screenHeight - 20);
        await Assert.That(placeholdersBefore).IsGreaterThan(minimum: 0);
        await Assert.That(placeholdersAfter).IsEqualTo(expected: 0);
        await Assert.That(after).IsBetween(minimum: 0, maximum: screenHeight - 20);
        await Assert.That(reportsBefore).IsEqualTo(expected: isRequest ? 1 : 0);
        await Assert.That(model.ScrollReports.Count).IsEqualTo(expected: reportsBefore);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AListThatTheUserScrolledStaysWhenHigherRowsCome(bool isRequest)
    {
        VirtualModel model = new(total: 1000);

        double offset =
            await ShownVirtual.Run(
                model: model,
                options: OptionsWithHigherRowsAbove(isPanelOfWpf: false),
                test: shown =>
                {
                    ShowWithPlaceholdersAbove(model: model, shown: shown, screenHeight: 200);
                    AskForTheHeldPosition(model: model, shown: shown, isRequest: isRequest);
                    shown.ScrollTo(offset: 200);
                    model.Release();
                    shown.Settle();

                    return shown.Scroller.VerticalOffset;
                });

        await Assert.That(offset).IsEqualTo(expected: 200);
    }

    // The control showed the held position and then went to position 700 for a new request, which the view model
    // withdraws. The rows that come then do not bring back the held position.
    [Test]
    public async Task ARequestThatIsWithdrawnLeavesNoEarlierPosition()
    {
        GivenRowsModel model = new();

        (double topOfTheFirst, double topOfTheSecond) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    Give(first: 100, count: 20);
                    model.Request(value: RequestFor(position: HeldPosition, number: 0));
                    shown.Settle();

                    double first = TopOf(shown: shown, position: HeldPosition);

                    model.Request(value: RequestFor(position: 700, number: 1));
                    shown.Settle();
                    model.Request(value: Maybe<ScrollRequest>.None);
                    Give(first: 680, count: 40);

                    return (first, TopOf(shown: shown, position: 700));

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
                });

        await Assert.That(topOfTheFirst).IsBetween(minimum: 0, maximum: 180);
        await Assert.That(topOfTheSecond).IsBetween(minimum: 0, maximum: 180);

        return;

        static Maybe<ScrollRequest> RequestFor(int position, long number) =>
            Maybe<ScrollRequest>.Some(value: new ScrollRequest(Position: position, Number: number, Attempt: 0));
    }

    // The rows before position 100 are 60 high, and the others are 20.
    private static VirtualOptions OptionsWithHigherRowsAbove(bool isPanelOfWpf) =>
        new()
        {
            Panel =
                isPanelOfWpf
                    ? Maybe<Func<ItemsPanelTemplate>>.Some(
                        value: static () => ShownVirtual.PanelTemplate<VirtualizingStackPanel>())
                    : Maybe<Func<ItemsPanelTemplate>>.None,
            Prepare =
                static list =>
                {
                    FrameworkElementFactory view = new(type: typeof(RowText));

                    view.SetBinding(
                        dp: FrameworkElement.HeightProperty,
                        binding: new Binding(path: nameof(VirtualRow.Position)) { Converter = new HeightOfPosition() });

                    list.ItemTemplate = new DataTemplate { VisualTree = view };
                }
        };

    // The rows from position 100 are there, and the list is at its start. The model gives no row until its release.
    private static void ShowWithPlaceholdersAbove(VirtualModel model, ShownVirtual shown, int screenHeight)
    {
        shown.Parent.Height = screenHeight;
        shown.Settle();
        shown.List.ScrollIntoView(index: 300);
        shown.Settle();
        shown.List.ScrollIntoView(index: 100);
        shown.Settle();
        model.Hold();
        shown.ScrollTo(offset: 0);
    }

    private static void AskForTheHeldPosition(VirtualModel model, ShownVirtual shown, bool isRequest)
    {
        if (isRequest)
        {
            model.Request(position: HeldPosition);
        }
        else
        {
            shown.List.ScrollIntoView(index: HeldPosition);
        }

        shown.Settle();
    }

    // The start of the position from the start of the screen of the list, or NaN for a position with no container.
    private static double TopOf(ShownVirtual shown, int position) =>
        shown.List.ItemContainerGenerator.ContainerFromIndex(index: position) is FrameworkElement row
            ? row.TranslatePoint(point: default, relativeTo: shown.List).Y
            : double.NaN;

    private static int PlaceholdersOf(ShownVirtual shown) =>
        shown.Texts.Count(predicate: static text => text == ShownVirtual.Placeholder);

    // ReSharper disable once InheritdocConsiderUsage - The summary of IValueConverter does not say what this one gives.
    private sealed class HeightOfPosition : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is < 100 ? 60.0 : 20.0;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
