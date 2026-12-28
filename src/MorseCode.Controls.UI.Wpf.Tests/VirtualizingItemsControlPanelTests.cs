using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks a <see cref="VirtualizingItemsControl" /> with panels other than its default panel.
/// </summary>
public sealed class VirtualizingItemsControlPanelTests
{
    [Test]
    [Arguments(ScrollUnit.Pixel)]
    [Arguments(ScrollUnit.Item)]
    public async Task ThePanelOfWpfShowsTheRowsAndTheRequests(ScrollUnit unit)
    {
        VirtualModel model = new(total: 1000);

        (IReadOnlyList<string> first, IReadOnlyList<string> texts, ItemRange visible) =
            await ShownVirtual.Run(
                model: model,
                options: PanelOfWpf(unit: unit),
                test: shown =>
                {
                    IReadOnlyList<string> atStart = shown.Texts;
                    model.Request(position: 500);
                    shown.Settle();

                    return (atStart, shown.Texts, shown.List.ReportedRange.Visible);
                });

        await Assert.That(first).Contains(expected: "Row 9");
        await Assert.That(texts).Contains(expected: "Row 500");
        await Assert.That(texts).DoesNotContain(expected: ShownVirtual.Placeholder);
        await Assert.That(visible.First).IsBetween(minimum: 490, maximum: 500);
        await Assert.That(visible.Count).IsBetween(minimum: 10, maximum: 11);
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [500]);
    }

    [Test]
    [Arguments(ScrollUnit.Pixel)]
    [Arguments(ScrollUnit.Item)]
    public async Task AScrollOfTheUserEndsTheWaitOfARequestWithThePanelOfWpf(ScrollUnit unit)
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                options: PanelOfWpf(unit: unit),
                test: shown =>
                {
                    model.Hold();
                    model.Request(position: 500);
                    shown.Settle();
                    shown.ScrollTo(offset: unit == ScrollUnit.Pixel ? 2000 : 100);
                    model.Release();
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).Contains(expected: "Row 100");
        await Assert.That(model.ScrollReports).IsEmpty();
    }

    // The rows have different heights. When the list shows again, the panel of WPF measures its rows again, and changes
    // its offset and its scroll area together. That is not a scroll of the user, and the request still waits.
    [Test]
    [Arguments(1500)]
    [Arguments(20000)]
    public async Task ARequestToAHiddenListScrollsWhenThePanelOfWpfCorrectsItsOffset(double offset)
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                options: VariedRows(),
                test: shown =>
                {
                    shown.ScrollTo(offset: offset);
                    shown.Parent.Visibility = Visibility.Collapsed;
                    shown.Settle();
                    model.Request(position: 300);
                    shown.Settle();
                    shown.Parent.Visibility = Visibility.Visible;
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).Contains(expected: "Row 300");
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [300]);
    }

    [Test]
    [Arguments(2000)]
    [Arguments(9000)]
    public async Task AScrollOfTheUserOverRowsOfDifferentHeightsEndsTheWaitOfARequest(double offset)
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                options: VariedRows(),
                test: shown =>
                {
                    model.Hold();
                    model.Request(position: 700);
                    shown.Settle();
                    shown.ScrollTo(offset: offset);
                    model.Release();
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).DoesNotContain(expected: "Row 700");
        await Assert.That(model.ScrollReports).IsEmpty();
    }

    // The step brings rows that the panel did not measure before. The panel then changes its offset and the estimate of
    // its scroll area in one layout.
    [Test]
    [Arguments(40)]
    [Arguments(100)]
    [Arguments(250)]
    public async Task AScrollOfTheUserThatChangesTheScrollAreaEndsTheWaitOfARequest(double offset)
    {
        VirtualModel model = new(total: 1000);

        (IReadOnlyList<string> texts, double extentChange) =
            await ShownVirtual.Run(
                model: model,
                options: VariedRows(),
                test: shown =>
                {
                    double change = 0;

                    shown.Scroller.ScrollChanged +=
                        (_, e) => change += Math.Abs(value: e.ExtentHeightChange);

                    model.Hold();
                    model.Request(position: 700);
                    shown.Settle();
                    shown.ScrollTo(offset: offset);
                    model.Release();
                    shown.Settle();

                    return (shown.Texts, change);
                });

        await Assert.That(extentChange).IsGreaterThan(minimum: 0);
        await Assert.That(texts).DoesNotContain(expected: "Row 700");
        await Assert.That(model.ScrollReports).IsEmpty();
    }

    [Test]
    public async Task AScrollToTheEndOverRowsOfDifferentHeightsShowsTheLastRowWithThePanelOfWpf()
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                options: VariedRows(),
                test: shown =>
                {
                    model.Hold();
                    shown.Scroller.ScrollToEnd();
                    shown.Settle();
                    model.Release();
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).Contains(expected: "Row 999");
    }

    // The panel of WPF does not stay at the end when higher rows take the place of placeholders. The control scrolls
    // there again.
    [Test]
    public async Task AScrollToTheEndShowsTheLastRowWithThePanelOfWpf()
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                options: PanelOfWpf(unit: ScrollUnit.Pixel) with { RowHeight = 90 },
                test: shown =>
                {
                    model.Hold();
                    shown.Scroller.ScrollToEnd();
                    shown.Settle();
                    model.Release();
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).Contains(expected: "Row 999");
    }

    [Test]
    public async Task APanelThatDoesNotVirtualizeShowsEachRowAndScrollsToARequest()
    {
        VirtualModel model = new(total: 60);

        (int containers, IReadOnlyList<string> texts) =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions
                {
                    Panel =
                        Maybe<Func<ItemsPanelTemplate>>.Some(
                            value: static () => ShownVirtual.PanelTemplate<StackPanel>())
                },
                test: shown =>
                {
                    model.Request(position: 40);
                    shown.Settle();

                    return (shown.Containers.Count, shown.Texts);
                });

        await Assert.That(containers).IsEqualTo(expected: 60);
        await Assert.That(texts).Contains(expected: "Row 40");
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [40]);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AListFromLeftToRightReportsPartsOfAWidth(bool isPanelOfWpf)
    {
        VirtualModel model = new(total: 1000);

        ReportedRange range =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions
                {
                    Panel =
                        Maybe<Func<ItemsPanelTemplate>>.Some(
                            value: () => isPanelOfWpf
                                ? ShownVirtual.PanelTemplate<VirtualizingStackPanel>(
                                    orientation: Orientation.Horizontal)
                                : ShownVirtual.PanelTemplate<VirtualizingRowPanel>(
                                    orientation: Orientation.Horizontal)),
                    Prepare = static list =>
                    {
                        VirtualizingPanel.SetScrollUnit(element: list, value: ScrollUnit.Pixel);

                        list.ItemTemplate =
                            new DataTemplate { VisualTree = new FrameworkElementFactory(type: typeof(WideRow)) };

                        list.PlaceholderTemplate =
                            new DataTemplate { VisualTree = new FrameworkElementFactory(type: typeof(WideRow)) };
                    }
                },
                test: static shown =>
                {
                    shown.Scroller.ScrollToHorizontalOffset(offset: 130);
                    shown.Settle();

                    return shown.List.ReportedRange;
                });

        // The list is 300 wide.
        await Assert.That(range.Visible).IsEqualTo(expected: new ItemRange(First: 2, Count: 7));
        await Assert.That(range.FirstVisibilityAmount).IsEqualTo(expected: 0.4).Within(tolerance: 0.001);
        await Assert.That(range.LastVisibilityAmount).IsEqualTo(expected: 0.6).Within(tolerance: 0.001);
    }

    [Test]
    public async Task AListWithNoScrollViewerReportsARequest()
    {
        VirtualModel model = new(total: 8);

        int count =
            await ShownVirtual.Run(
                model: model,
                options: new VirtualOptions
                {
                    Prepare = static list =>
                        list.Template =
                            new ControlTemplate(targetType: typeof(VirtualizingItemsControl))
                            {
                                VisualTree = new FrameworkElementFactory(type: typeof(ItemsPresenter))
                            }
                },
                test: shown =>
                {
                    model.Request(position: 5);
                    shown.Settle();

                    return shown.Containers.Count;
                });

        await Assert.That(count).IsEqualTo(expected: 8);
        await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [5]);
    }

    [Test]
    public async Task ANewPanelShowsTheRowsAndTheRequests()
    {
        VirtualModel model = new(total: 1000);

        IReadOnlyList<string> texts =
            await ShownVirtual.Run(
                model: model,
                test: shown =>
                {
                    shown.List.ItemsPanel = ShownVirtual.PanelTemplate<VirtualizingRowPanel>();
                    shown.Settle();
                    model.Request(position: 500);
                    shown.Settle();

                    return shown.Texts;
                });

        await Assert.That(texts).Contains(expected: "Row 500");
    }

    // An app can catch the exception. Neither change of the list may move the rows.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TheListKeepsItsPlaceWhenItRefusesAnItemsSource(bool isPanelOfWpf)
    {
        VirtualModel model = new(total: 1000);

        (IReadOnlyList<(int, string, double)> before, IReadOnlyList<(int, string, double)> after) =
            await ShownVirtual.Run(
                model: model,
                options: isPanelOfWpf ? PanelOfWpf(unit: ScrollUnit.Pixel) : new VirtualOptions(),
                test: static shown =>
                {
                    shown.ScrollTo(offset: 10_005);
                    IReadOnlyList<(int, string, double)> atFirst = shown.Places;

                    foreach (List<int>? items in new[] { new List<int> { 1, 2, 3 }, null })
                    {
                        try
                        {
                            shown.List.ItemsSource = items;
                        }
                        catch (InvalidOperationException)
                        {
                            shown.Settle();
                        }
                    }

                    return (atFirst, shown.Places);
                });

        await Assert.That(before.Count).IsEqualTo(expected: 11);
        await Assert.That(after).IsEquivalentTo(expected: before, ordering: CollectionOrdering.Matching);
    }

    private static VirtualOptions VariedRows() =>
        PanelOfWpf(unit: ScrollUnit.Pixel) with
        {
            Buffer = Maybe<int>.Some(value: 10),
            Prepare =
                static list =>
                {
                    VirtualizingPanel.SetScrollUnit(element: list, value: ScrollUnit.Pixel);

                    list.ItemTemplate =
                        new DataTemplate { VisualTree = new FrameworkElementFactory(type: typeof(VariedRow)) };
                }
        };

    private static VirtualOptions PanelOfWpf(ScrollUnit unit) =>
        new()
        {
            Panel =
                Maybe<Func<ItemsPanelTemplate>>.Some(
                    value: static () => ShownVirtual.PanelTemplate<VirtualizingStackPanel>()),
            Prepare = list => VirtualizingPanel.SetScrollUnit(element: list, value: unit)
        };

    private sealed class WideRow : Border
    {
        public WideRow() => this.Width = 50;
    }

    // A row whose height comes from its position.
    private sealed class VariedRow : TextBlock
    {
        public VariedRow() =>
            this.DataContextChanged +=
                (_, e) =>
                {
                    if (e.NewValue is VirtualRow row)
                    {
                        this.Text = row.Text;
                        this.Height = 20 + row.Position * 7919 % 5 * 10;
                    }
                };
    }
}
