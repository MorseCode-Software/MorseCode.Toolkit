using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks which containers and row views a <see cref="VirtualizingItemsControl" /> keeps.
/// </summary>
public sealed class VirtualizingItemsControlRowViewTests
{
    [Test]
    public async Task AScrollAndAJumpBuildNoRowView()
    {
        VirtualModel model = new(total: 10_000);

        (int first, int afterScroll, int afterJumps, int placeholders, IReadOnlyList<string> texts) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    shown.WaitsForDrawing = false;

                    // The first step needs one more row than the screen, because it cuts two rows.
                    shown.ScrollTo(offset: 10);
                    int atStart = RowText.Built;

                    for (int step = 1; step < 60; step++)
                    {
                        shown.ScrollTo(offset: 10 + step * 35);
                    }

                    int scrolled = RowText.Built;

                    // Each jump shows placeholders before the rows come.
                    for (int jump = 1; jump < 20; jump++)
                    {
                        model.Hold();
                        shown.ScrollTo(offset: jump * 5000);
                        model.Release();
                        shown.Settle();
                    }

                    return (atStart, scrolled, RowText.Built, RowText.Placeholders, shown.Texts);
                });

        // A step can also bring a row before the last one leaves.
        await Assert.That(afterScroll - first).IsLessThanOrEqualTo(maximum: 2);
        await Assert.That(afterJumps - afterScroll).IsLessThanOrEqualTo(maximum: 1);
        await Assert.That(placeholders).IsEqualTo(expected: 0);
        await Assert.That(texts[index: 0]).IsEqualTo(expected: "Row 4750");
    }

    [Test]
    public async Task AControlThatDoesNotRecycleRowViewsBuildsAViewForEachRow()
    {
        VirtualModel model = new(total: 10_000);

        (int scroll, int jump, VirtualizationMode mode) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { Prepare = static list => list.RecyclesRowViews = false },
                test: shown =>
                {
                    int first = RowText.Built;
                    shown.ScrollTo(offset: 100);
                    int scrolled = RowText.Built;
                    model.Hold();
                    shown.ScrollTo(offset: 5000);
                    model.Release();
                    shown.Settle();

                    return (scrolled - first, RowText.Built - scrolled,
                        VirtualizingPanel.GetVirtualizationMode(element: shown.List));
                });

        await Assert.That(scroll).IsEqualTo(expected: 5);
        await Assert.That(jump).IsEqualTo(expected: 10);
        await Assert.That(mode).IsEqualTo(expected: VirtualizationMode.Standard);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ARowThatChangesKeepsItsContainerAndItsView(bool recycles)
    {
        GivenRowsModel model = new();

        (bool isSame, int built, IReadOnlyList<string> texts) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { Prepare = list => list.RecyclesRowViews = recycles },
                test: shown =>
                {
                    model.Give(value: Rows(total: 1000, first: 0, count: 10));
                    shown.Settle();
                    List<FrameworkElement> containers = [.. Containers(shown: shown)];
                    List<RowText> views = [.. ShownVirtual.Descendants<RowText>(element: shown.List)];
                    int before = RowText.Built;
                    model.Give(value: Rows(total: 1000, first: 50, count: 10));
                    shown.Settle();

                    return (containers.SequenceEqual(second: Containers(shown: shown))
                            && views.SequenceEqual(second: ShownVirtual.Descendants<RowText>(element: shown.List)),
                        RowText.Built - before, shown.Texts);
                });

        await Assert.That(isSame).IsTrue();
        await Assert.That(built).IsEqualTo(expected: 0);
        await Assert.That(texts[index: 0]).IsEqualTo(expected: "Row 50");
    }

    [Test]
    [Arguments(true, 0)]
    [Arguments(false, 10)]
    public async Task ARowAndAPlaceholderTakeTurnsInOneContainer(bool recycles, int views)
    {
        GivenRowsModel model = new();

        (bool isSame, IReadOnlyList<string> before, IReadOnlyList<string> after, int built) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { Prepare = list => list.RecyclesRowViews = recycles },
                test: shown =>
                {
                    model.Give(value: Rows(total: 1000, first: 0, count: 10));
                    shown.Settle();
                    List<FrameworkElement> containers = [.. Containers(shown: shown)];
                    int first = RowText.Built;
                    model.Give(value: VirtualRows.Empty with { TotalCount = 1000 });
                    shown.Settle();
                    IReadOnlyList<string> placeholders = shown.Texts;
                    model.Give(value: Rows(total: 1000, first: 0, count: 10));
                    shown.Settle();

                    return (containers.SequenceEqual(second: Containers(shown: shown)), placeholders, shown.Texts,
                        RowText.Built - first);
                });

        await Assert.That(isSame).IsTrue();

        await Assert.That(before)
            .IsEquivalentTo(expected: Enumerable.Repeat(element: ShownVirtual.Placeholder, count: 10));

        await Assert.That(after)
            .IsEquivalentTo(
                expected: Enumerable.Range(start: 0, count: 10).Select(selector: static position => $"Row {position}"),
                ordering: CollectionOrdering.Matching);

        await Assert.That(built).IsEqualTo(expected: views);
    }

    // The docs do not tell a view model to keep its row objects. Each report then changes each row on the screen.
    [Test]
    public async Task AViewModelThatMakesNewRowObjectsSettlesAfterAJump()
    {
        VirtualModel model = new(total: 10_000) { MakesNewRows = true };

        (IReadOnlyList<string> texts, int built) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { RowHeight = 70 },
                test: static shown =>
                {
                    int before = RowText.Built;
                    shown.ScrollTo(offset: 200_000);

                    return (shown.Texts, RowText.Built - before);
                });

        await Assert.That(texts).DoesNotContain(expected: ShownVirtual.Placeholder);

        // The first screen has three rows. A screen that cuts rows at its two ends has more, and it cannot have ten.
        await Assert.That(built).IsLessThanOrEqualTo(maximum: 4);
        await Assert.That(model.Writes.Count).IsLessThan(maximum: 6);
    }

    // Rows of different heights come to containers that had other rows. The rows then get their places in one layout,
    // and the first one stays.
    [Test]
    public async Task RowsOfADifferentHeightTakeTheirPlacesInAContainerThatStays()
    {
        GivenRowsModel model = new();

        IReadOnlyList<(int Position, string Text, double Start)> places =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions
                {
                    Prepare = static list =>
                    {
                        FrameworkElementFactory view = new(type: typeof(RowText));

                        view.SetBinding(
                            dp: FrameworkElement.HeightProperty,
                            binding: new Binding(path: nameof(VirtualRow.Position)));

                        list.ItemTemplate = new DataTemplate { VisualTree = view };
                    }
                },
                test: shown =>
                {
                    model.Give(value: Rows(total: 1000, first: 20, count: 30));
                    shown.Settle();
                    model.Give(value: Rows(total: 1000, first: 60, count: 30));
                    shown.Settle();

                    return shown.Places;
                });

        await Assert.That(places)
            .IsEquivalentTo(
                expected: [(0, "Row 60", 0.0), (1, "Row 61", 60.0), (2, "Row 62", 121.0), (3, "Row 63", 183.0)],
                ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task RowsThatAreElementsMoveBetweenThePositions()
    {
        GivenRowsModel model = new();

        (IReadOnlyList<string> down, IReadOnlyList<string> up, IReadOnlyList<string> away, IReadOnlyList<string> back) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    List<object?> rows =
                    [
                        .. Enumerable.Range(start: 0, count: 30)
                            .Select(selector: static index => new TextBlock { Text = $"Element {index}", Height = 20 })
                    ];

                    _ = Give(items: rows);
                    IReadOnlyList<string> removed = Give(items: [.. rows.Skip(count: 1)]);
                    IReadOnlyList<string> added = Give(items: rows);
                    shown.ScrollTo(offset: 300);
                    IReadOnlyList<string> scrolled = shown.Texts;
                    shown.ScrollTo(offset: 0);

                    return (removed, added, scrolled, shown.Texts);

                    IReadOnlyList<string> Give(IReadOnlyList<object?> items)
                    {
                        model.Give(value: new VirtualRows(TotalCount: items.Count, Offset: 0, Items: items));
                        shown.Settle();

                        return shown.Texts;
                    }
                });

        await Assert.That(down).IsEquivalentTo(expected: Elements(first: 1), ordering: CollectionOrdering.Matching);
        await Assert.That(up).IsEquivalentTo(expected: Elements(first: 0), ordering: CollectionOrdering.Matching);
        await Assert.That(away).IsEquivalentTo(expected: Elements(first: 15), ordering: CollectionOrdering.Matching);
        await Assert.That(back).IsEquivalentTo(expected: Elements(first: 0), ordering: CollectionOrdering.Matching);

        return;

        static IEnumerable<string> Elements(int first) =>
            Enumerable.Range(start: first, count: 10).Select(selector: static index => $"Element {index}");
    }

    // The row at the first position becomes a placeholder, and its element shows at a later position. An element can
    // have one parent. Thus, the first container must let it go.
    [Test]
    public async Task ARowThatIsAnElementLeavesAContainerThatGetsAPlaceholder()
    {
        GivenRowsModel model = new();

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    List<object?> rows =
                    [
                        .. Enumerable.Range(start: 0, count: 10)
                            .Select(selector: static index => new TextBlock { Text = $"Element {index}", Height = 20 })
                    ];

                    model.Give(value: new VirtualRows(TotalCount: 1000, Offset: 0, Items: rows));
                    shown.Settle();
                    model.Give(value: new VirtualRows(TotalCount: 1000, Offset: 5, Items: rows));
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts)
            .IsEquivalentTo(
                expected: Enumerable.Repeat(element: ShownVirtual.Placeholder, count: 5)
                    .Concat(
                        second: Enumerable.Range(start: 0, count: 5)
                            .Select(selector: static index => $"Element {index}")),
                ordering: CollectionOrdering.Matching);
    }

    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    public async Task ARowWithTheFocusThatChangesOffTheScreenShowsItsNewRow()
    {
        GivenRowsModel model = new();

        (bool hasFocus, string text, ItemRange range) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions
                {
                    Prepare = static list =>
                    {
                        Style style = new(targetType: typeof(ContentPresenter));
                        style.Setters.Add(item: new Setter(property: UIElement.FocusableProperty, value: true));
                        list.ItemContainerStyle = style;
                    }
                },
                test: shown =>
                {
                    model.Give(value: Rows(total: 1000, first: 0, count: 1000));
                    shown.Settle();
                    FrameworkElement focused = Containers(shown: shown).ElementAt(index: 2);
                    focused.Focus();
                    shown.ScrollTo(offset: 5000);
                    model.Give(value: Rows(total: 1000, first: 1, count: 1000));
                    shown.Settle();

                    return (ReferenceEquals(objA: Keyboard.FocusedElement, objB: focused),
                        ShownVirtual.Descendants<RowText>(element: focused).First().Text,
                        shown.List.ReportedRange.Constructed);
                });

        await Assert.That(hasFocus).IsTrue();
        await Assert.That(text).IsEqualTo(expected: "Row 3");
        await Assert.That(range).IsEqualTo(expected: new ItemRange(First: 250, Count: 10));
    }

    [Test]
    public async Task AContainerOfASubclassShowsRowsAndPlaceholders()
    {
        VirtualModel model = new(total: 1000);
        using DispatcherThread thread = new();

        (IReadOnlyList<string> before, IReadOnlyList<string> after) =
            await thread.Dispatcher.InvokeAsync(
                callback: () =>
                {
                    ListWithContentControls list =
                        new()
                        {
                            Source = model,
                            ItemTemplate = RowText.Template(height: 20),
                            Width = 300,
                            Height = 200
                        };

                    using HwndSource source = ShownVirtual.Show(root: list);
                    Settle();
                    IReadOnlyList<string> first = Texts();
                    ShownVirtual.Descendants<ScrollViewer>(element: list).First().ScrollToVerticalOffset(offset: 400);
                    Settle();

                    return (first, Texts());

                    void Settle()
                    {
                        list.UpdateLayout();

                        list.Dispatcher.Invoke(
                            callback: static () => { },
                            priority: DispatcherPriority.ApplicationIdle);
                    }

                    IReadOnlyList<string> Texts() =>
                    [
                        .. ShownVirtual.Descendants<RowText>(element: list)
                            .Where(predicate: static view => view.IsVisible)
                            .Select(selector: static view => view.Text)
                    ];
                });

        await Assert.That(before).Contains(expected: "Row 0");
        await Assert.That(after).Contains(expected: "Row 20");
        await Assert.That(after).DoesNotContain(expected: "Row 0");
        await Assert.That(thread.Unhandled).IsEmpty();
    }

    // A container of this type shows its item as its header, and the control does not change that.
    [Test]
    public async Task AContainerWithAHeaderShowsItsRowThere()
    {
        using DispatcherThread thread = new();

        IReadOnlyList<string> texts =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    ListWithHeaders list =
                        new()
                        {
                            Source = new VirtualModel(total: 3),
                            ItemTemplate = RowText.Template(height: 20),
                            Width = 300,
                            Height = 200
                        };

                    using HwndSource source = ShownVirtual.Show(root: list);
                    list.UpdateLayout();
                    list.Dispatcher.Invoke(callback: static () => { }, priority: DispatcherPriority.ApplicationIdle);

                    IReadOnlyList<string> shown =
                        [.. ShownVirtual.Descendants<RowText>(element: list).Select(selector: static view => view.Text)];

                    // The containers that go clear their rows.
                    list.Source = null;
                    list.UpdateLayout();

                    return shown;
                });

        await Assert.That(texts).Contains(expected: "Row 2");
        await Assert.That(thread.Unhandled).IsEmpty();
    }

    private static VirtualRows Rows(int total, int first, int count) =>
        new(
            TotalCount: total,
            Offset: 0,
            Items:
            [
                .. Enumerable.Range(start: first, count: count)
                    .Select(selector: static position => new VirtualRow(Position: position))
            ]);

    private static IEnumerable<FrameworkElement> Containers(ShownVirtual shown) =>
        shown.Containers.Select(selector: static pair => pair.Container);

    private sealed class ListWithHeaders : VirtualizingItemsControl
    {
        protected override DependencyObject GetContainerForItemOverride() => new GroupBox();
    }

    private sealed class ListWithContentControls : VirtualizingItemsControl
    {
        protected override DependencyObject GetContainerForItemOverride() => new ContentControl();
    }
}
