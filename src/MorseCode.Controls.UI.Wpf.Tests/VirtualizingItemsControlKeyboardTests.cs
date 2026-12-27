using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MorseCode.Controls.UI.Tests;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks that the Tab key stops on a <see cref="VirtualizingItemsControl" />, and that the keys then
///     scroll the list.
/// </summary>
public sealed class VirtualizingItemsControlKeyboardTests
{
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TheTabKeyStopsOneTimeOnAListWhoseRowsCannotHaveTheFocus(bool isBackward)
    {
        IReadOnlyList<string> stops =
            await ShownBetweenButtons.Run(
                model: new VirtualModel(total: 1000),
                prepare: static _ => { },
                test: shown => shown.Walk(isBackward: isBackward));

        await Assert.That(stops)
            .IsEquivalentTo(
                expected:
                [
                    ShownBetweenButtons.List, isBackward ? ShownBetweenButtons.Before : ShownBetweenButtons.After
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The list shows five rows. The stop on the list is before the rows, and each row on the screen is a stop.
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TheTabKeyStopsOnTheListAndThenOnEachRowThatCanHaveTheFocus(bool isBackward)
    {
        IReadOnlyList<string> stops =
            await ShownBetweenButtons.Run(
                model: new VirtualModel(total: 1000),
                prepare: static list => list.ItemTemplate = TextBoxTemplate(),
                test: shown => shown.Walk(isBackward: isBackward));

        IEnumerable<string> forward =
            Enumerable.Range(start: 0, count: 5)
                .Select(selector: ShownBetweenButtons.Row)
                .Prepend(element: ShownBetweenButtons.List);

        await Assert.That(stops)
            .IsEquivalentTo(
                expected: isBackward
                    ? forward.Reverse().Append(element: ShownBetweenButtons.Before)
                    : forward.Append(element: ShownBetweenButtons.After),
                ordering: CollectionOrdering.Matching);
    }

    // The list has twelve rows and shows five. The control asks for the rows next to the screen too, thus each one has
    // its view when the focus comes to it.
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TheTabKeyGoesThroughTheRowsThatAreNotOnTheScreen(bool isBackward)
    {
        const int total = 12;

        (IReadOnlyList<string> stops, double offset) =
            await ShownBetweenButtons.Run(
                model: new VirtualModel(total: total),
                prepare: static list => list.ItemTemplate = TextBoxTemplate(),
                test: shown =>
                {
                    shown.ScrollTo(offset: isBackward ? 140 : 0);

                    return (shown.Walk(isBackward: isBackward), shown.Scroller.VerticalOffset);
                },
                buffer: 5);

        IEnumerable<string> forward =
            Enumerable.Range(start: 0, count: total)
                .Select(selector: ShownBetweenButtons.Row)
                .Prepend(element: ShownBetweenButtons.List);

        await Assert.That(stops)
            .IsEquivalentTo(
                expected: isBackward
                    ? forward.Reverse().Append(element: ShownBetweenButtons.Before)
                    : forward.Append(element: ShownBetweenButtons.After),
                ordering: CollectionOrdering.Matching);

        // The last row on the way was on the screen: the list is 240 long and the screen is 100.
        await Assert.That(offset).IsEqualTo(expected: isBackward ? 0 : 140);
    }

    // The page gives this as the way to go past a long list with one press of the key. Backward, WPF gives the focus to
    // the last row that has a container. The list shows five rows, and the container after them is that of position 5.
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AListWithTheTabNavigationOnceIsOneStop(bool isBackward)
    {
        IReadOnlyList<string> stops =
            await ShownBetweenButtons.Run(
                model: new VirtualModel(total: 12),
                prepare: static list =>
                {
                    list.ItemTemplate = TextBoxTemplate();
                    KeyboardNavigation.SetTabNavigation(element: list, mode: KeyboardNavigationMode.Once);
                },
                test: shown => shown.Walk(isBackward: isBackward),
                buffer: 5);

        await Assert.That(stops)
            .IsEquivalentTo(
                expected:
                [
                    isBackward ? ShownBetweenButtons.Row(position: 5) : ShownBetweenButtons.List,
                    isBackward ? ShownBetweenButtons.Before : ShownBetweenButtons.After
                ],
                ordering: CollectionOrdering.Matching);
    }

    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AListWhoseIsTabStopIsFalseIsNotAStopAndItsRowsAre(bool isBackward)
    {
        IReadOnlyList<string> stops =
            await ShownBetweenButtons.Run(
                model: new VirtualModel(total: 1000),
                prepare: static list =>
                {
                    list.IsTabStop = false;
                    list.ItemTemplate = TextBoxTemplate();
                },
                test: shown => shown.Walk(isBackward: isBackward));

        IEnumerable<string> forward =
            Enumerable.Range(start: 0, count: 5).Select(selector: ShownBetweenButtons.Row);

        await Assert.That(stops)
            .IsEquivalentTo(
                expected: isBackward
                    ? forward.Reverse().Append(element: ShownBetweenButtons.Before)
                    : forward.Append(element: ShownBetweenButtons.After),
                ordering: CollectionOrdering.Matching);
    }

    // The list is 100 high, and a line of the panel is 16. The scroll viewer of WPF scrolls to the start
    // and to the end of the list only with the Ctrl key.
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    [Arguments(Key.PageDown, false, 500)]
    [Arguments(Key.PageUp, false, 300)]
    [Arguments(Key.Down, false, 416)]
    [Arguments(Key.Up, false, 384)]
    [Arguments(Key.End, true, 19900)]
    [Arguments(Key.Home, true, 0)]
    public async Task AKeyScrollsTheListThatGotTheFocusFromTheTabKey(Key key, bool isCtrlDown, double expected)
    {
        double offset =
            await ShownBetweenButtons.Run(
                model: new VirtualModel(total: 1000),
                prepare: static _ => { },
                test: shown =>
                {
                    shown.ScrollTo(offset: 400);
                    shown.TabFromTheButtonBefore();
                    shown.Press(key: key, isCtrlDown: isCtrlDown);

                    return shown.Scroller.VerticalOffset;
                });

        await Assert.That(offset).IsEqualTo(expected: expected);
    }

    private static DataTemplate TextBoxTemplate()
    {
        FrameworkElementFactory box = new(type: typeof(TextBox));
        box.SetValue(dp: FrameworkElement.HeightProperty, value: 20.0);

        return new DataTemplate { VisualTree = box };
    }
}
