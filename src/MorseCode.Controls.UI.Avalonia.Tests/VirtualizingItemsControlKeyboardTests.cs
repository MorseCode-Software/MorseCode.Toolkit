using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MorseCode.Controls.UI.Tests;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks that the Tab key stops on a <see cref="VirtualizingItemsControl" />, and that the keys then
///     scroll the list. The list is 100 high and 300 wide, each row is 20 high and 40 wide, and a line
///     of the panel is 50.
/// </summary>
public sealed class VirtualizingItemsControlKeyboardTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task TheTabKeyStopsOneTimeOnAListWhoseRowsCannotHaveTheFocus(bool isBackward) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownBetweenButtons shown = new(model: new VirtualModel(total: 1000), prepare: static _ => { });

                IReadOnlyList<string> stops = shown.Walk(isBackward: isBackward);

                await Assert.That(stops)
                    .IsEquivalentTo(
                        expected:
                        [
                            ShownBetweenButtons.List,
                            isBackward ? ShownBetweenButtons.Before : ShownBetweenButtons.After
                        ],
                        ordering: CollectionOrdering.Matching);
            });

    // The list shows five rows. The stop on the list is before the rows, and each row on the screen is a stop.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task TheTabKeyStopsOnTheListAndThenOnEachRowThatCanHaveTheFocus(bool isBackward) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownBetweenButtons shown =
                    new(model: new VirtualModel(total: 1000), prepare: ShowAButtonInEachRow);

                IReadOnlyList<string> stops = shown.Walk(isBackward: isBackward);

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
            });

    [Test]
    public Task AListThatCannotHaveTheFocusIsNotATabStop() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownBetweenButtons shown =
                    new(model: new VirtualModel(total: 1000), prepare: static list => list.Focusable = false);

                IReadOnlyList<string> stops = shown.Walk(isBackward: false);

                await Assert.That(stops)
                    .IsEquivalentTo(expected: [ShownBetweenButtons.After], ordering: CollectionOrdering.Matching);
            });

    [Test]
    public Task TheFocusVisualShowsForTheTabKeyAndNotForAClick() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownBetweenButtons shown = new(model: new VirtualModel(total: 1000), prepare: static _ => { });

                shown.TabFromTheButtonBefore();
                bool afterTheTabKey = shown.HasFocusVisual;

                shown.ClickInTheList();

                await Assert.That(afterTheTabKey).IsTrue();
                await Assert.That(shown.Focused).IsEqualTo(expected: ShownBetweenButtons.List);
                await Assert.That(shown.HasFocusVisual).IsFalse();
            });

    [Test]
    [Arguments(PhysicalKey.PageDown, 500)]
    [Arguments(PhysicalKey.PageUp, 300)]
    [Arguments(PhysicalKey.ArrowDown, 450)]
    [Arguments(PhysicalKey.ArrowUp, 350)]
    [Arguments(PhysicalKey.End, 19900)]
    [Arguments(PhysicalKey.Home, 0)]
    public Task AKeyScrollsTheListThatGotTheFocusFromTheTabKey(PhysicalKey key, double expected) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownBetweenButtons shown = new(model: new VirtualModel(total: 1000), prepare: static _ => { });

                shown.ScrollTo(offset: new Vector(x: 0, y: 400));
                shown.TabFromTheButtonBefore();
                bool isHandled = shown.Press(key: key, modifiers: RawInputModifiers.None);

                await Assert.That(shown.Focused).IsEqualTo(expected: ShownBetweenButtons.List);
                await Assert.That(shown.Scroller.Offset).IsEqualTo(expected: new Vector(x: 0, y: expected));
                await Assert.That(isHandled).IsTrue();
            });

    // The page keys, Home, and End scroll in the direction of the list. In a list from right to left, the
    // offset becomes larger to the left.
    [Test]
    [Arguments(PhysicalKey.PageDown, false, 700)]
    [Arguments(PhysicalKey.PageUp, false, 100)]
    [Arguments(PhysicalKey.ArrowRight, false, 450)]
    [Arguments(PhysicalKey.ArrowLeft, false, 350)]
    [Arguments(PhysicalKey.End, false, 39700)]
    [Arguments(PhysicalKey.Home, false, 0)]
    [Arguments(PhysicalKey.PageDown, true, 700)]
    [Arguments(PhysicalKey.ArrowRight, true, 350)]
    [Arguments(PhysicalKey.ArrowLeft, true, 450)]
    [Arguments(PhysicalKey.End, true, 39700)]
    public Task AKeyScrollsAHorizontalListInItsDirection(PhysicalKey key, bool isRightToLeft, double expected) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownBetweenButtons shown =
                    new(
                        model: new VirtualModel(total: 1000),
                        prepare: list =>
                        {
                            MakeHorizontal(list: list);

                            list.FlowDirection =
                                isRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                        });

                shown.ScrollTo(offset: new Vector(x: 400, y: 0));
                shown.TabFromTheButtonBefore();
                bool isHandled = shown.Press(key: key, modifiers: RawInputModifiers.None);

                await Assert.That(shown.Focused).IsEqualTo(expected: ShownBetweenButtons.List);
                await Assert.That(shown.Scroller.Offset).IsEqualTo(expected: new Vector(x: expected, y: 0));
                await Assert.That(isHandled).IsTrue();
            });

    // The app can use a key that does not scroll the list. Such a key is a key at an end of the list, an
    // arrow across the list, or a key with a modifier.
    [Test]
    [Arguments(PhysicalKey.PageUp, RawInputModifiers.None, 0)]
    [Arguments(PhysicalKey.ArrowUp, RawInputModifiers.None, 0)]
    [Arguments(PhysicalKey.Home, RawInputModifiers.None, 0)]
    [Arguments(PhysicalKey.PageDown, RawInputModifiers.None, 19900)]
    [Arguments(PhysicalKey.ArrowDown, RawInputModifiers.None, 19900)]
    [Arguments(PhysicalKey.End, RawInputModifiers.None, 19900)]
    [Arguments(PhysicalKey.ArrowLeft, RawInputModifiers.None, 400)]
    [Arguments(PhysicalKey.ArrowRight, RawInputModifiers.None, 400)]
    [Arguments(PhysicalKey.PageDown, RawInputModifiers.Control, 400)]
    [Arguments(PhysicalKey.End, RawInputModifiers.Shift, 400)]
    [Arguments(PhysicalKey.ArrowDown, RawInputModifiers.Alt, 400)]
    public Task TheListDoesNotHandleAKeyThatDoesNotScrollIt(
        PhysicalKey key,
        RawInputModifiers modifiers,
        double offset) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownBetweenButtons shown = new(model: new VirtualModel(total: 1000), prepare: static _ => { });

                shown.ScrollTo(offset: new Vector(x: 0, y: offset));
                shown.TabFromTheButtonBefore();
                bool isHandled = shown.Press(key: key, modifiers: modifiers);

                await Assert.That(shown.Focused).IsEqualTo(expected: ShownBetweenButtons.List);
                await Assert.That(shown.Scroller.Offset).IsEqualTo(expected: new Vector(x: 0, y: offset));
                await Assert.That(isHandled).IsFalse();
            });

    // The scroll viewer of the list gets a key from a row, and scrolls one page for Page Down. The control
    // gets the key after it, and must not scroll a second page.
    [Test]
    public Task APageKeyFromARowScrollsOnePage() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownBetweenButtons shown =
                    new(model: new VirtualModel(total: 1000), prepare: ShowAButtonInEachRow);

                shown.FocusTheFirstInARow<Button>();
                bool isHandled = shown.Press(key: PhysicalKey.PageDown, modifiers: RawInputModifiers.None);

                await Assert.That(shown.Scroller.Offset).IsEqualTo(expected: new Vector(x: 0, y: 100));
                await Assert.That(isHandled).IsTrue();
            });

    private static void ShowAButtonInEachRow(VirtualizingItemsControl list) =>
        list.ItemTemplate =
            new FuncDataTemplate<object>(
                build: static (_, _) =>
                    new Button
                    {
                        Height = 20,
                        MinHeight = 0,
                        Padding = default,
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    },
                supportsRecycling: true);

    private static void MakeHorizontal(ItemsControl list)
    {
        list.ItemsPanel =
            new FuncTemplate<Panel?>(
                func: static () => new VirtualizingRowPanel { Orientation = Orientation.Horizontal });

        ScrollViewer.SetHorizontalScrollBarVisibility(control: list, value: ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Disabled);
    }
}
