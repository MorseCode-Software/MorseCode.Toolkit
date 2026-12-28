using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks which positions a <see cref="VirtualizingItemsControl" /> shows and reports, and how it follows
///     its source.
/// </summary>
public sealed class VirtualizingItemsControlTests
{
    [Test]
    public async Task AFirstLayoutBuildsOnlyTheRowsThatShow()
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts = await ShownVirtual.Run(model: model, test: static shown => shown.Texts);

        await Assert.That(texts)
            .IsEquivalentTo(expected: RowTexts(first: 0, count: 10), ordering: CollectionOrdering.Matching);

        await Assert.That(model.Built).IsEquivalentTo(expected: Enumerable.Range(start: 0, count: 10));
        await Assert.That(model.Writes.Count).IsEqualTo(expected: 1);
    }

    [Test]
    public async Task TheControlWantsOneScreenOfRowsOnEachSide()
    {
        VirtualModel model = new(total: 1000);

        ReportedRange range =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { Buffer = Maybe<int>.None, RowHeight = 10 },
                test: static shown =>
                {
                    shown.ScrollTo(offset: 1000);

                    return shown.List.ReportedRange;
                });

        await Assert.That(range)
            .IsEqualTo(
                expected: new ReportedRange(
                    Visible: new ItemRange(First: 100, Count: 20),
                    Constructed: new ItemRange(First: 80, Count: 60),
                    FirstVisibilityAmount: 1.0,
                    LastVisibilityAmount: 1.0));
    }

    [Test]
    [Arguments(0)]
    [Arguments(5)]
    public async Task AScrollByThreeRowsBringsTheRowsOnce(int buffer)
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { Buffer = Maybe<int>.Some(value: buffer) },
                test: shown =>
                {
                    shown.ScrollTo(offset: 400);
                    model.Writes.Clear();
                    shown.ScrollTo(offset: 460);

                    return shown.Texts;
                });

        await Assert.That(texts)
            .IsEquivalentTo(expected: RowTexts(first: 23, count: 10), ordering: CollectionOrdering.Matching);

        await Assert.That(model.Writes)
            .IsEquivalentTo(expected: [new ItemRange(First: 23 - buffer, Count: 10 + 2 * buffer)]);
    }

    [Test]
    public async Task AnAnswerThatIsLateShowsPlaceholdersUntilItComes()
    {
        VirtualModel model = new(total: 1000);

        (IReadOnlyList<string> before, IReadOnlyList<string> after, double extentBefore, double extentAfter) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Hold();
                    shown.ScrollTo(offset: 5000);
                    IReadOnlyList<string> placeholders = shown.Texts;
                    double extent = shown.Scroller.ExtentHeight;
                    model.Release();
                    shown.Settle();

                    return (placeholders, shown.Texts, extent, shown.Scroller.ExtentHeight);
                });

        await Assert.That(before.Count).IsEqualTo(expected: 10);
        await Assert.That(before.Distinct()).IsEquivalentTo(expected: [ShownVirtual.Placeholder]);

        await Assert.That(after)
            .IsEquivalentTo(expected: RowTexts(first: 250, count: 10), ordering: CollectionOrdering.Matching);

        await Assert.That(extentBefore).IsEqualTo(expected: 20_000);
        await Assert.That(extentAfter).IsEqualTo(expected: 20_000);
    }

    [Test]
    [Arguments(30, 33)]
    [Arguments(30, 5)]
    [Arguments(5, 30)]
    [Arguments(0, 1)]
    [Arguments(3, 0)]
    [Arguments(30, 5000)]
    [Arguments(5000, 30)]
    public async Task AListThatChangesItsLengthShowsThePositionsThatItHas(int before, int after)
    {
        VirtualModel model = new(total: before);

        (IReadOnlyList<string> texts, double extent) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    shown.ScrollTo(offset: 100_000);
                    model.Resize(total: after);
                    shown.Settle();
                    shown.ScrollTo(offset: 100_000);

                    return (shown.Texts, shown.Scroller.ExtentHeight);
                });

        int count = Math.Min(val1: after, val2: 10);

        await Assert.That(texts)
            .IsEquivalentTo(
                expected: RowTexts(first: after - count, count: count),
                ordering: CollectionOrdering.Matching);

        await Assert.That(extent).IsEqualTo(expected: after * 20);
    }

    // The control reports the new count before the layout that shows the position. Thus, no placeholder shows, also
    // with a view model that builds rows only for the range.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ANewPositionAtAnEndThatShowsComesWithItsRow(bool readsAhead)
    {
        VirtualModel model = new(total: 5) { ReadsAhead = readsAhead };

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { Buffer = Maybe<int>.None },
                test: shown =>
                {
                    List<string> atLayouts = [];
                    shown.List.LayoutUpdated += (_, _) => atLayouts.AddRange(collection: shown.Texts);
                    model.Resize(total: 6);

                    shown.List.Dispatcher.Invoke(
                        callback: static () => { },
                        priority: DispatcherPriority.ApplicationIdle);

                    return atLayouts;
                });

        await Assert.That(texts).Contains(expected: "Row 5");
        await Assert.That(texts).DoesNotContain(expected: ShownVirtual.Placeholder);
    }

    [Test]
    public async Task ARowThatAnEndOfTheScreenCutsReportsThePartOfItThatShows()
    {
        ReportedRange range =
            await ShownVirtual.Run(
                model: new VirtualModel(total: 1000),
                test: static shown =>
                {
                    shown.ScrollTo(offset: 105);

                    return shown.List.ReportedRange;
                });

        await Assert.That(range.Visible).IsEqualTo(expected: new ItemRange(First: 5, Count: 11));
        await Assert.That(range.FirstVisibilityAmount).IsEqualTo(expected: 0.75).Within(tolerance: 0.001);
        await Assert.That(range.LastVisibilityAmount).IsEqualTo(expected: 0.25).Within(tolerance: 0.001);
    }

    // An element above the list clips it. The scroll viewer of the list does not know that.
    [Test]
    public async Task ARowThatAnElementAboveTheListHidesIsNotARowThatShows()
    {
        ReportedRange range =
            await ShownVirtual.Run(
                model: new VirtualModel(total: 1000),
                test: static shown =>
                {
                    shown.List.Height = 200;
                    shown.List.VerticalAlignment = VerticalAlignment.Top;
                    shown.List.Margin = new Thickness(left: 0, top: -50, right: 0, bottom: 0);
                    shown.Parent.Child = null;

                    shown.Parent.Child =
                        new Border
                        {
                            Height = 100,
                            VerticalAlignment = VerticalAlignment.Top,
                            ClipToBounds = true,
                            Child = shown.List
                        };

                    shown.Settle();

                    return shown.List.ReportedRange;
                });

        await Assert.That(range.Visible).IsEqualTo(expected: new ItemRange(First: 2, Count: 6));
        await Assert.That(range.FirstVisibilityAmount).IsEqualTo(expected: 0.5).Within(tolerance: 0.001);
        await Assert.That(range.LastVisibilityAmount).IsEqualTo(expected: 0.5).Within(tolerance: 0.001);
        await Assert.That(range.Constructed).IsEqualTo(expected: new ItemRange(First: 0, Count: 10));
    }

    [Test]
    public async Task ANewSourceReplacesTheOldOneAndNoSourceShowsNothing()
    {
        VirtualModel first = new(total: 1000);
        VirtualModel second = new(total: 3);

        (IReadOnlyList<string> before, IReadOnlyList<string> after, IReadOnlyList<string> none) =
            await ShownVirtual.Run(
                model: first,
                test: shown =>
                {
                    IReadOnlyList<string> texts = shown.Texts;
                    shown.List.Source = second;
                    shown.Settle();
                    IReadOnlyList<string> ofSecond = shown.Texts;
                    first.Resize(total: 5);
                    shown.List.Source = null;
                    shown.Settle();

                    return (texts, ofSecond, shown.Texts);
                });

        await Assert.That(before.Count).IsEqualTo(expected: 10);

        await Assert.That(after)
            .IsEquivalentTo(expected: RowTexts(first: 0, count: 3), ordering: CollectionOrdering.Matching);

        await Assert.That(none).IsEmpty();
    }

    [Test]
    public async Task AControlThatLeftItsWindowDoesNotFollowItsSourceUntilItReturns()
    {
        VirtualModel model = new(total: 1000);

        (int away, IReadOnlyList<string> after) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    shown.Remove();
                    model.Resize(total: 4);
                    int count = shown.List.Items.Count;
                    shown.Return();

                    return (count, shown.Texts);
                });

        await Assert.That(away).IsEqualTo(expected: 1000);

        await Assert.That(after)
            .IsEquivalentTo(expected: RowTexts(first: 0, count: 4), ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AControlThatLeftItsWindowIsNotKeptAliveByItsSource()
    {
        VirtualModel model = new(total: 1000);
        using DispatcherThread thread = new();

        WeakReference control = await thread.Dispatcher.InvokeAsync(callback: () => ShowAndLeave(model: model));

        bool isAlive =
            await thread.Dispatcher.InvokeAsync(
                callback: () =>
                {
                    for (int pass = 0; pass < 200 && control.IsAlive; pass++)
                    {
                        // Work with a low priority can hold an element until it runs. WPF can also hold one for a
                        // moment while other dispatchers run.
                        thread.Dispatcher.Invoke(
                            callback: static () => { },
                            priority: DispatcherPriority.SystemIdle);

                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                    }

                    return control.IsAlive;
                });

        GC.KeepAlive(obj: model);
        await Assert.That(isAlive).IsFalse();

        return;

        [MethodImpl(methodImplOptions: MethodImplOptions.NoInlining)]
        static WeakReference ShowAndLeave(IVirtualItemsSource model)
        {
            Border parent = new() { Width = 300, Height = 200 };

            using HwndSource source = ShownVirtual.Show(root: parent);
            VirtualizingItemsControl list = new() { Source = model };
            parent.Child = list;
            parent.UpdateLayout();
            parent.Child = null;
            parent.UpdateLayout();

            return new WeakReference(target: list);
        }
    }

    [Test]
    public async Task AnItemsSourceThatTheCallerSetsIsRefused()
    {
        using DispatcherThread thread = new();

        string? message =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    VirtualizingItemsControl list = new();

                    try
                    {
                        list.ItemsSource = new List<int>();

                        return null;
                    }
                    catch (InvalidOperationException exception)
                    {
                        return exception.Message;
                    }
                });

        await Assert.That(message)
            .IsEqualTo(expected: "VirtualizingItemsControl sets ItemsSource itself. Set Source instead.");
    }

    // An app can catch the exception. The control then still shows its source, and scrolls.
    [Test]
    public async Task TheControlShowsItsSourceAfterItRefusesAnItemsSource()
    {
        VirtualModel model = new(total: 1000);

        (int refused, IReadOnlyList<string> before, IReadOnlyList<string> after, IReadOnlyList<string> requested) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    IReadOnlyList<string> atStart = shown.Texts;
                    int exceptions = 0;

                    foreach (List<int>? items in new[] { new List<int> { 1, 2, 3 }, null })
                    {
                        try
                        {
                            shown.List.ItemsSource = items;
                        }
                        catch (InvalidOperationException)
                        {
                            exceptions++;
                        }

                        shown.Settle();
                    }

                    IReadOnlyList<string> afterRefusal = shown.Texts;
                    model.Request(position: 500);
                    shown.Settle();

                    return (exceptions, atStart, afterRefusal, shown.Texts);
                });

        await Assert.That(refused).IsEqualTo(expected: 2);
        await Assert.That(after).IsEquivalentTo(expected: before, ordering: CollectionOrdering.Matching);
        await Assert.That(requested).Contains(expected: "Row 500");
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [500]);
    }

    [Test]
    public async Task APlaceholderWithNoTemplateShowsNoTextAndHasAHeight()
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<(int Position, string Text, double Start)> places =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions { PlaceholderHeight = Maybe<double>.None },
                test: shown =>
                {
                    model.Hold();
                    shown.List.Source = null;
                    shown.List.Source = model;
                    shown.ScrollTo(offset: 5000);

                    return shown.Places;
                });

        await Assert.That(places.Select(selector: static place => place.Text).Distinct())
            .IsEquivalentTo(expected: [string.Empty]);

        await Assert.That(places.Count).IsBetween(minimum: 8, maximum: 20);
    }

    [Test]
    public async Task APlaceholderTemplateThatChangesReachesEachPlaceholderOnTheScreen()
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Hold();
                    shown.ScrollTo(offset: 5000);
                    shown.List.PlaceholderTemplate = ShownVirtual.PlaceholderTemplate(height: 40, text: "new");
                    shown.Settle();

                    return shown.Texts;
                });

        // The panel gives a placeholder the average height of the rows. Thus, a higher placeholder takes no more room.
        await Assert.That(texts).IsEquivalentTo(expected: Enumerable.Repeat(element: "new", count: 10));
    }

    // A source can give a row for each position of a long list. An edit must not read them all, because it runs on the
    // UI thread.
    [Test]
    public async Task AnEditOfAWholeListReadsOnlyTheRowsThatHaveAContainer()
    {
        const int count = 10_000;

        ReadCountingList before = new(items: Given(first: 0, count: count));
        ReadCountingList after = new(items: Given(first: count, count: count));
        GivenRowsModel model = new();

        (string text, int reads) =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    model.Give(value: new VirtualRows(TotalCount: count, Offset: 0, Items: before));
                    shown.Settle();
                    int readsBefore = before.ItemReads + after.ItemReads;
                    model.Give(value: new VirtualRows(TotalCount: count, Offset: 0, Items: after));
                    shown.Settle();

                    return (shown.Texts[index: 0], before.ItemReads + after.ItemReads - readsBefore);
                });

        await Assert.That(text).IsEqualTo(expected: $"Row {count}");
        await Assert.That(reads).IsLessThan(maximum: 400);
    }

    [Test]
    public async Task AStyleOfTheAppAppliesAndTheControlKeepsItsTemplate()
    {
        (Thickness padding, bool hasScroller) =
            await ShownVirtual.Run(
                model: new VirtualModel(total: 10),
                options: new VirtualOptions
                {
                    Prepare = static list =>
                    {
                        Style style = new(targetType: typeof(VirtualizingItemsControl));

                        style.Setters.Add(
                            item: new Setter(
                                property: Control.PaddingProperty,
                                value: new Thickness(uniformLength: 7)));

                        list.Resources.Add(key: typeof(VirtualizingItemsControl), value: style);
                    }
                },
                test: static shown => (shown.Scroller.Padding, shown.Scroller.CanContentScroll));

        await Assert.That(padding).IsEqualTo(expected: new Thickness(uniformLength: 7));
        await Assert.That(hasScroller).IsTrue();
    }

    // Without a limit to its width, the text of a row does not wrap.
    [Test]
    public async Task ARowIsNotWiderThanTheListAndTheBarGoesDown()
    {
        (double row, double list, Visibility down, Visibility across) =
            await ShownVirtual.Run(
                model: new VirtualModel(total: 100),
                options: new VirtualOptions
                {
                    Prepare = static list =>
                    {
                        list.ClearValue(dp: ScrollViewer.HorizontalScrollBarVisibilityProperty);
                        list.ClearValue(dp: ScrollViewer.VerticalScrollBarVisibilityProperty);

                        FrameworkElementFactory view = new(type: typeof(Border));
                        view.SetValue(dp: FrameworkElement.HeightProperty, value: 20.0);
                        view.AppendChild(child: new FrameworkElementFactory(type: typeof(WideContent)));
                        list.ItemTemplate = new DataTemplate { VisualTree = view };
                    }
                },
                test: static shown =>
                    (shown.Containers[index: 0].Container.ActualWidth, shown.Scroller.ViewportWidth,
                        shown.Scroller.ComputedVerticalScrollBarVisibility,
                        shown.Scroller.ComputedHorizontalScrollBarVisibility));

        await Assert.That(row).IsEqualTo(expected: list).Within(tolerance: 0.5);
        await Assert.That(down).IsEqualTo(expected: Visibility.Visible);
        await Assert.That(across).IsEqualTo(expected: Visibility.Collapsed);
    }

    [Test]
    public async Task DisplayMemberPathAndASelectorShowTheRows()
    {
        (IReadOnlyList<string> member, IReadOnlyList<string> selected) =
            await ShownVirtual.Run(
                model: new VirtualModel(total: 1000),
                options: new VirtualOptions
                {
                    Prepare = static list =>
                    {
                        list.ItemTemplate = null;
                        list.DisplayMemberPath = nameof(VirtualRow.Position);
                    }
                },
                test: static shown =>
                {
                    shown.ScrollTo(offset: 1000);
                    IReadOnlyList<string> texts = shown.Texts;
                    shown.List.DisplayMemberPath = string.Empty;
                    shown.List.ItemTemplateSelector = new EvenAndOdd();
                    shown.Settle();
                    shown.ScrollTo(offset: 0);

                    return (texts, shown.Texts);
                });

        await Assert.That(member.Count).IsGreaterThan(minimum: 8);
        await Assert.That(member.All(predicate: static text => int.TryParse(s: text, result: out _))).IsTrue();

        await Assert.That(selected.Take(count: 4))
            .IsEquivalentTo(expected: ["even", "odd", "even", "odd"], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AListOfTheLargestCountTakesMemoryOnlyForTheRowsThatShow()
    {
        VirtualModel model = new(total: int.MaxValue);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                test: static shown =>
                {
                    shown.List.ScrollIntoView(index: 2_000_000_000);
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).Contains(expected: "Row 2000000000");
        await Assert.That(model.Built.Count).IsLessThan(maximum: 40);
    }

    private static IEnumerable<string> RowTexts(int first, int count) =>
        Enumerable.Range(start: first, count: count).Select(selector: static position => $"Row {position}");

    private static IReadOnlyList<object?> Given(int first, int count) =>
    [
        .. Enumerable.Range(start: first, count: count)
            .Select(selector: static position => new VirtualRow(Position: position))
    ];

    private sealed class WideContent : FrameworkElement
    {
        protected override Size MeasureOverride(Size availableSize) => new(width: 1000, height: 10);
    }

    private sealed class EvenAndOdd : DataTemplateSelector
    {
        private readonly DataTemplate even = ShownVirtual.PlaceholderTemplate(height: 20, text: "even");
        private readonly DataTemplate odd = ShownVirtual.PlaceholderTemplate(height: 20, text: "odd");

        public override DataTemplate? SelectTemplate(object? item, DependencyObject container) =>
            item is VirtualRow row
                ? row.Position % 2 == 0 ? this.even : this.odd
                : null;
    }
}
