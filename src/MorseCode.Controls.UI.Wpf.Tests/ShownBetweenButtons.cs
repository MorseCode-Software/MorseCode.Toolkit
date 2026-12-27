using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MorseCode.Controls.ViewModels;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A <see cref="VirtualizingItemsControl" /> between two buttons, in a window that the screen does not
///     show. The list is 100 high, and each row and each placeholder is 20 high. A test moves the
///     keyboard focus as the Tab key does, and presses keys on the element that has the focus.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IDisposable does not say what this closes.
internal sealed class ShownBetweenButtons : IDisposable
{
    /// <summary>
    ///     The name of the button before the list in <see cref="Walk" />.
    /// </summary>
    public const string Before = "before";

    /// <summary>
    ///     The name of the button after the list in <see cref="Walk" />.
    /// </summary>
    public const string After = "after";

    /// <summary>
    ///     The name of the scroll viewer of the list in <see cref="Walk" />.
    /// </summary>
    public const string List = "list";

    // More stops than a walk of a test has. A walk that does not end is a defect.
    private const int MostStops = 50;

    private readonly HwndSource source;
    private readonly VirtualizingItemsControl list;
    private readonly Button before = new() { Content = Before };
    private readonly Button after = new() { Content = After };

    private ShownBetweenButtons(IVirtualItemsSource model, Action<VirtualizingItemsControl> prepare, int buffer)
    {
        this.list =
            new VirtualizingItemsControl(bufferFor: _ => buffer)
            {
                Height = 100,
                ItemTemplate = RowText.Template(height: 20),
                PlaceholderTemplate = ShownVirtual.PlaceholderTemplate(height: 20, text: ShownVirtual.Placeholder)
            };

        // A bar takes a part of the screen.
        ScrollViewer.SetVerticalScrollBarVisibility(
            element: this.list,
            verticalScrollBarVisibility: ScrollBarVisibility.Hidden);

        prepare(obj: this.list);
        this.list.Source = model;

        StackPanel stack = new();
        stack.Children.Add(element: this.before);
        stack.Children.Add(element: this.list);
        stack.Children.Add(element: this.after);

        this.source = ShownVirtual.Show(root: new Border { Width = 300, Height = 200, Child = stack });
        this.Settle();
    }

    /// <summary>
    ///     Gets the scroll viewer of the control.
    /// </summary>
    public ScrollViewer Scroller => ShownVirtual.Descendants<ScrollViewer>(element: this.list).First();

    /// <summary>
    ///     Gets the name of a row in <see cref="Walk" />.
    /// </summary>
    /// <param name="position">The position of the row.</param>
    /// <returns>The name.</returns>
    public static string Row(int position) => $"row {position}";

    /// <summary>
    ///     Runs a test on a thread of its own, and gives its result to the assertions.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="model">The source of the control.</param>
    /// <param name="prepare">The change that the test makes to the control before it shows.</param>
    /// <param name="test">The test, which gets the shown control.</param>
    /// <param name="buffer">
    ///     The number of rows that the control asks for before the screen and after it. With 0, the rows next
    ///     to the screen are placeholders.
    /// </param>
    /// <returns>The result.</returns>
    public static async Task<T> Run<T>(
        IVirtualItemsSource model,
        Action<VirtualizingItemsControl> prepare,
        Func<ShownBetweenButtons, T> test,
        int buffer = 0)
    {
        using DispatcherThread thread = new();

        T result =
            await thread.Dispatcher.InvokeAsync(
                callback: () =>
                {
                    using ShownBetweenButtons shown = new(model: model, prepare: prepare, buffer: buffer);

                    return test(arg: shown);
                });

        // The control does its work in the dispatcher. An exception there does not get to the test.
        return thread.Unhandled.Count == 0
            ? result
            : throw new InvalidOperationException(
                message: "An exception came out of the dispatcher.",
                innerException: thread.Unhandled.First());
    }

    /// <summary>
    ///     Gives the focus to one button, and moves it as the Tab key does until it is on the other
    ///     button.
    /// </summary>
    /// <param name="isBackward">
    ///     A value that says if the walk starts on the button after the list and moves as Shift+Tab does.
    /// </param>
    /// <returns>The name of each element that got the focus, in order, without the first button.</returns>
    public IReadOnlyList<string> Walk(bool isBackward)
    {
        (Button first, Button last, FocusNavigationDirection direction) =
            isBackward
                ? (this.after, this.before, FocusNavigationDirection.Previous)
                : (this.before, this.after, FocusNavigationDirection.Next);

        first.Focus();

        List<string> stops = [];

        while (stops.Count < MostStops
               && !ReferenceEquals(objA: Keyboard.FocusedElement, objB: last)
               && Move(direction: direction))
        {
            // The list scrolls to a row that got the focus, and a user sees that before the next press of the key.
            this.Settle();
            stops.Add(item: this.NameOf(element: Keyboard.FocusedElement as UIElement));
        }

        return stops;
    }

    /// <summary>
    ///     Gives the focus to the button before the list, and moves it one time as the Tab key does.
    /// </summary>
    public void TabFromTheButtonBefore()
    {
        this.before.Focus();
        _ = Move(direction: FocusNavigationDirection.Next);
    }

    /// <summary>
    ///     Presses a key on the element that has the focus.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="isCtrlDown">A value that says if the Ctrl key is down.</param>
    public void Press(Key key, bool isCtrlDown)
    {
        if (Keyboard.FocusedElement is UIElement focused)
        {
            focused.RaiseEvent(
                e: new KeyEventArgs(
                    keyboard: new KeyboardWithCtrl(isCtrlDown: isCtrlDown),
                    inputSource: this.source,
                    timestamp: 0,
                    key: key)
                {
                    RoutedEvent = Keyboard.KeyDownEvent
                });
        }

        this.Settle();
    }

    /// <summary>
    ///     Scrolls to an offset, as a user does with the scroll bar.
    /// </summary>
    /// <param name="offset">The offset.</param>
    public void ScrollTo(double offset)
    {
        this.Scroller.ScrollToVerticalOffset(offset: offset);
        this.Settle();
    }

    // Runs the work of the dispatcher and the layout until nothing is left.
    private void Settle()
    {
        this.list.UpdateLayout();
        this.list.Dispatcher.Invoke(callback: static () => { }, priority: DispatcherPriority.ApplicationIdle);
    }

    /// <inheritdoc />
    public void Dispose() => this.source.Dispose();

    private static bool Move(FocusNavigationDirection direction) =>
        Keyboard.FocusedElement is UIElement focused
        && focused.MoveFocus(request: new TraversalRequest(focusNavigationDirection: direction));

    // An element in a row has the name of the row.
    private string NameOf(DependencyObject? element)
    {
        if (ReferenceEquals(objA: element, objB: this.before))
        {
            return Before;
        }

        if (ReferenceEquals(objA: element, objB: this.after))
        {
            return After;
        }

        if (ReferenceEquals(objA: element, objB: this.Scroller))
        {
            return List;
        }

        for (DependencyObject? current = element;
             current is not null;
             current = VisualTreeHelper.GetParent(reference: current))
        {
            int position = this.list.ItemContainerGenerator.IndexFromContainer(container: current);

            if (position >= 0)
            {
                return Row(position: position);
            }
        }

        return element?.GetType().Name ?? "nothing";
    }
}
