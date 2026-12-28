using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks a <see cref="VirtualizingRowPanel" /> in a list whose items are their own containers. The
///     generator of WPF makes no container for such an item. It must also not get the item to use again
///     for a different one.
/// </summary>
public sealed class VirtualizingRowPanelOwnContainerTests
{
    private const int Count = 100;
    private const double RowHeight = 30;
    private const double Screen = 200;

    // Down, up, and to the two ends.
    private static readonly double[] Offsets = [1500, 90, 2700, 30, 1770, 0];

    private const string OwnContainers = "a list box whose items are list box items";
    private const string SomeOwnContainers = "a list box where one item of three is a list box item";
    private const string Elements = "an items control whose items are elements of two types";

    [Test]
    [MatrixDataSource]
    public async Task EachPositionShowsItsItemAfterScrollsAndReplaces(
        [Matrix(OwnContainers, SomeOwnContainers, Elements)] string kind,
        [Matrix(VirtualizationMode.Recycling, VirtualizationMode.Standard)] VirtualizationMode mode)
    {
        using DispatcherThread thread = new();

        IReadOnlyList<string> wrong =
            await thread.Dispatcher.InvokeAsync(
                callback: () =>
                {
                    ObservableCollection<object> items =
                    [
                        .. Enumerable.Range(start: 0, count: Count)
                            .Select(selector: index => Item(kind: kind, index: index))
                    ];

                    ItemsControl list = kind == Elements ? new ItemsControl() : new ListBox();
                    list.Template = ScrollTemplate();

                    list.ItemsPanel =
                        new ItemsPanelTemplate(root: new FrameworkElementFactory(type: typeof(VirtualizingRowPanel)));

                    list.ItemContainerStyle = kind == Elements ? null : PlainContainer();
                    list.ItemTemplate = kind == Elements ? null : RowText.Template(height: RowHeight);
                    list.ItemsSource = items;
                    VirtualizingPanel.SetVirtualizationMode(element: list, value: mode);

                    using HwndSource source =
                        ShownVirtual.Show(root: new Border { Width = 200, Height = Screen, Child = list });

                    ScrollViewer scroller = ShownVirtual.Descendants<ScrollViewer>(element: list).First();

                    List<string> result = [];

                    Step(name: "start", change: static () => { });

                    Step(
                        name: "a new item of the same kind",
                        change: () => items[index: 3] = Item(kind: kind, index: 207));

                    Step(
                        name: "a new item of a different kind",
                        change: () =>
                            items[index: 2] = kind == OwnContainers ? "text 213" : Item(kind: kind, index: 213));

                    Step(
                        name: "a new item that is not on the screen",
                        change: () => items[index: 60] = Item(kind: kind, index: 260));

                    foreach (double offset in Offsets)
                    {
                        Step(
                            name: $"a scroll to {offset}",
                            change: () => scroller.ScrollToVerticalOffset(offset: offset));
                    }

                    Step(name: "a removed item", change: () => items.RemoveAt(index: 1));
                    Step(name: "a move on the screen", change: () => items.Move(oldIndex: 3, newIndex: 1));
                    Step(name: "a move off the screen", change: () => items.Move(oldIndex: 2, newIndex: 70));
                    Step(name: "a move onto the screen", change: () => items.Move(oldIndex: 70, newIndex: 2));

                    Step(
                        name: "a new item between two others",
                        change: () => items.Insert(index: 2, item: Item(kind: kind, index: 215)));

                    return result;

                    void Step(string name, Action change)
                    {
                        change();
                        list.UpdateLayout();

                        list.Dispatcher.Invoke(
                            callback: static () => { },
                            priority: DispatcherPriority.ApplicationIdle);

                        result.AddRange(
                            collection: WrongRows(list: list).Select(selector: row => $"{name}: {row}"));
                    }
                });

        await Assert.That(wrong).IsEmpty();
    }

    // The panel keeps the container that has the focus also off the screen. The generator reports its new item too.
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    [Arguments(VirtualizationMode.Recycling)]
    [Arguments(VirtualizationMode.Standard)]
    public async Task AFocusedItemThatGetsReplacedOffTheScreenShowsItsNewItem(VirtualizationMode mode)
    {
        ObservableCollection<object> items =
        [
            .. Enumerable.Range(start: 0, count: Count).Select(selector: static index => $"text {index}")
        ];

        (bool hadFocus, IReadOnlyList<string> wrong, object? shown) =
            await ShownList.Run<(bool, IReadOnlyList<string>, object?)>(
                items: items,
                test: list =>
                {
                    VirtualizingPanel.SetVirtualizationMode(element: list.List, value: mode);
                    list.Settle();
                    items[index: 3] = new ListBoxItem { Content = "own 3", Height = RowHeight };
                    list.Settle();
                    ListBoxItem focused = list.Focus(index: 3);
                    list.ScrollTo(offset: 1500);
                    bool isFocused = focused.IsKeyboardFocused;
                    items[index: 3] = new ListBoxItem { Content = "own 203", Height = RowHeight };
                    list.Settle();
                    list.ScrollTo(offset: 0);

                    object? content =
                        list.List.ItemContainerGenerator.ContainerFromIndex(index: 3) is ListBoxItem container
                            ? container.Content
                            : null;

                    return (isFocused, [.. WrongRows(list: list.List)], content);
                });

        await Assert.That(hadFocus).IsTrue();
        await Assert.That(wrong).IsEmpty();
        await Assert.That(shown).IsEqualTo(expected: "own 203");
    }

    private static object Item(string kind, int index) =>
        kind switch
        {
            OwnContainers => new ListBoxItem { Content = $"own {index}", Height = RowHeight },
            SomeOwnContainers when index % 3 == 0 => new ListBoxItem { Content = $"own {index}", Height = RowHeight },
            SomeOwnContainers => $"text {index}",
            _ when index % 2 == 0 => new TextBlock { Text = $"text {index}", Height = RowHeight },
            _ => new Button { Content = $"button {index}", Height = RowHeight }
        };

    // The rows that do not show their item, or are not in their place, and a screen that is not full.
    private static IEnumerable<string> WrongRows(ItemsControl list)
    {
        VirtualizingRowPanel panel = ShownVirtual.Descendants<VirtualizingRowPanel>(element: list).First();

        (int Index, UIElement Container)[] rows =
        [
            .. panel.Children.OfType<UIElement>()
                .Select(
                    selector: container =>
                        (list.ItemContainerGenerator.IndexFromContainer(container: container), container))
        ];

        foreach ((int index, UIElement container) in rows)
        {
            if (index < 0 || index >= list.Items.Count)
            {
                yield return $"a container has the position {index}";

                continue;
            }

            object shown =
                container is ListBoxItem listBoxItem && !list.Items.Contains(containItem: container)
                    ? listBoxItem.Content
                    : container;

            if (!Equals(objA: shown, objB: list.Items[index: index]))
            {
                yield return $"the position {index} shows {shown}";
            }
        }

        if (rows.Zip(second: rows.Skip(count: 1), resultSelector: static (row, next) => next.Index - row.Index)
            .Any(predicate: static step => step != 1))
        {
            string positions = string.Join(separator: ", ", values: rows.Select(selector: static row => row.Index));

            yield return $"the positions are {positions}";
        }

        double shownHeight = rows.Sum(selector: static row => row.Container.RenderSize.Height);

        if (shownHeight < Screen)
        {
            yield return $"the rows are {shownHeight} high";
        }
    }

    private static Style PlainContainer()
    {
        Style style = new(targetType: typeof(ListBoxItem));
        style.Setters.Add(item: new Setter(property: Control.PaddingProperty, value: new Thickness(uniformLength: 0)));

        style.Setters.Add(
            item: new Setter(property: Control.BorderThicknessProperty, value: new Thickness(uniformLength: 0)));

        return style;
    }

    private static ControlTemplate ScrollTemplate()
    {
        FrameworkElementFactory scroller = new(type: typeof(ScrollViewer));
        scroller.SetValue(dp: ScrollViewer.CanContentScrollProperty, value: true);
        scroller.SetValue(dp: ScrollViewer.VerticalScrollBarVisibilityProperty, value: ScrollBarVisibility.Hidden);
        scroller.AppendChild(child: new FrameworkElementFactory(type: typeof(ItemsPresenter)));

        return new ControlTemplate(targetType: typeof(ItemsControl)) { VisualTree = scroller };
    }
}
