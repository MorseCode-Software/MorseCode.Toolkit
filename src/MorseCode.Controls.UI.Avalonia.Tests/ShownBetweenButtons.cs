using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MorseCode.Controls.ViewModels;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     A <see cref="VirtualizingItemsControl" /> between two buttons, in a window. The list is 100 high
///     and 300 wide. Each row and each placeholder is 20 high and 40 wide. A test presses keys in the
///     window, as a user does.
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
    ///     The name of the control in <see cref="Walk" />.
    /// </summary>
    public const string List = "list";

    /// <summary>
    ///     The value of <see cref="Focused" /> when no element has the focus.
    /// </summary>
    public const string Nothing = "nothing";

    // More stops than a walk of a test has. A walk that does not end is a defect.
    private const int MostStops = 50;

    private readonly Window window;
    private readonly VirtualizingItemsControl list;
    private readonly Button before = new() { Content = Before };
    private readonly Button after = new() { Content = After };

    // The Handled value of the last key at the window, which each key gets to.
    private bool wasHandled;

    /// <summary>
    ///     Shows the control between the buttons, and runs the first layout.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="prepare">The change that the test makes to the control before it shows.</param>
    public ShownBetweenButtons(IVirtualItemsSource model, Action<VirtualizingItemsControl> prepare)
        : this(model: model, prepare: prepare, height: 300, wrap: static content => content)
    {
    }

    private ShownBetweenButtons(
        IVirtualItemsSource model,
        Action<VirtualizingItemsControl> prepare,
        double height,
        Func<Control, Control> wrap)
    {
        this.list =
            new VirtualizingItemsControl(bufferFor: static _ => 0)
            {
                Height = 100,
                ItemTemplate =
                    new FuncDataTemplate<object>(
                        build: static (_, _) => new TextBlock { Height = 20, Width = 40 },
                        supportsRecycling: true),
                PlaceholderTemplate =
                    new FuncDataTemplate<object>(
                        build: static (_, _) => new TextBlock { Height = 20, Width = 40 },
                        supportsRecycling: true),
                Source = model
            };

        prepare(obj: this.list);

        this.window =
            new Window
            {
                Width = 300,
                Height = height,
                Content = wrap(arg: new StackPanel { Children = { this.before, this.list, this.after } })
            };

        this.window.AddHandler(
            routedEvent: InputElement.KeyDownEvent,
            handler: (_, args) => this.wasHandled = args.Handled,
            routes: RoutingStrategies.Bubble,
            handledEventsToo: true);

        this.window.Show();
        this.Settle();
    }

    /// <summary>
    ///     Shows the control between the buttons, all in a scroll viewer.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="prepare">The change that the test makes to the control before it shows.</param>
    /// <param name="height">The height of the window.</param>
    /// <returns>The shown control.</returns>
    public static ShownBetweenButtons InAScrollViewer(
        IVirtualItemsSource model,
        Action<VirtualizingItemsControl> prepare,
        double height) =>
        new(
            model: model,
            prepare: prepare,
            height: height,
            wrap: static content => new ScrollViewer { Content = content });

    /// <summary>
    ///     Gets the offset of the scroll viewer around the control.
    /// </summary>
    public double OuterOffset => (this.window.Content as ScrollViewer)?.Offset.Y ?? double.NaN;

    /// <summary>
    ///     Gets the scroll viewer of the control.
    /// </summary>
    public ScrollViewer Scroller => this.list.GetVisualDescendants().OfType<ScrollViewer>().First();

    /// <summary>
    ///     Gets the name of the element that has the focus, as <see cref="Walk" /> gives it.
    /// </summary>
    public string Focused =>
        this.NameOf(
            element: this.window.GetSelfAndVisualDescendants()
                .OfType<InputElement>()
                .FirstOrDefault(predicate: static element => element.IsFocused));

    /// <summary>
    ///     Gets a value that says if the control shows the focus visual of the theme.
    /// </summary>
    public bool HasFocusVisual =>
        AdornerLayer.GetAdornerLayer(visual: this.list) is { } layer
        && layer.Children.Any(
            predicate: adorner =>
                ReferenceEquals(objA: AdornerLayer.GetAdornedElement(adorner: adorner), objB: this.list));

    /// <summary>
    ///     Gets the name of a row in <see cref="Walk" />.
    /// </summary>
    /// <param name="position">The position of the row.</param>
    /// <returns>The name.</returns>
    public static string Row(int position) => $"row {position}";

    /// <summary>
    ///     Gives the focus to one button, and presses the Tab key until the focus is on the other button.
    /// </summary>
    /// <param name="isBackward">
    ///     A value that says if the walk starts on the button after the list and presses Shift+Tab.
    /// </param>
    /// <returns>The name of each element that got the focus, in order, without the first button.</returns>
    public IReadOnlyList<string> Walk(bool isBackward)
    {
        (Button first, string last, RawInputModifiers modifiers) =
            isBackward
                ? (this.after, Before, RawInputModifiers.Shift)
                : (this.before, After, RawInputModifiers.None);

        first.Focus();

        List<string> stops = [];

        while (stops.Count < MostStops && this.Focused != last)
        {
            _ = this.Press(key: PhysicalKey.Tab, modifiers: modifiers);
            stops.Add(item: this.Focused);
        }

        return stops;
    }

    /// <summary>
    ///     Gives the focus to the button before the list, and presses the Tab key one time.
    /// </summary>
    public void TabFromTheButtonBefore()
    {
        this.before.Focus();
        _ = this.Press(key: PhysicalKey.Tab, modifiers: RawInputModifiers.None);
    }

    /// <summary>
    ///     Gives the focus to the first element of a type in the rows of the list.
    /// </summary>
    /// <typeparam name="T">The type.</typeparam>
    public void FocusTheFirstInARow<T>()
        where T : Control
    {
        this.InRows<T>().First().Focus();
        this.Settle();
    }

    /// <summary>
    ///     Gives the focus to the last element of a type in the rows of the list.
    /// </summary>
    /// <typeparam name="T">The type.</typeparam>
    public void FocusTheLastInARow<T>()
        where T : Control
    {
        this.InRows<T>().Last().Focus();
        this.Settle();
    }

    /// <summary>
    ///     Gives the focus to the button before the list.
    /// </summary>
    public void FocusTheButtonBefore() => this.before.Focus();

    /// <summary>
    ///     Presses a key in the window, and releases it.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys that are down.</param>
    /// <returns>A value that says if a control handled the key.</returns>
    public bool Press(PhysicalKey key, RawInputModifiers modifiers)
    {
        this.wasHandled = false;
        this.window.KeyPressQwerty(physicalKey: key, modifiers: modifiers);
        this.window.KeyReleaseQwerty(physicalKey: key, modifiers: modifiers);
        this.Settle();

        return this.wasHandled;
    }

    /// <summary>
    ///     Gives the focus to the button before the list, and clicks in the list.
    /// </summary>
    public void ClickInTheList()
    {
        this.before.Focus();

        Point place =
            this.list.TranslatePoint(point: new Point(x: 150, y: 50), relativeTo: this.window)
            ?? throw new InvalidOperationException(message: "The list is not in the window.");

        this.window.MouseDown(point: place, button: MouseButton.Left, modifiers: RawInputModifiers.None);
        this.window.MouseUp(point: place, button: MouseButton.Left, modifiers: RawInputModifiers.None);
        this.Settle();
    }

    /// <summary>
    ///     Scrolls to an offset, as a user does with the scroll bar.
    /// </summary>
    /// <param name="offset">The offset.</param>
    public void ScrollTo(Vector offset)
    {
        this.Scroller.Offset = offset;
        this.Settle();
    }

    /// <summary>
    ///     Runs the work of the dispatcher and the layout until nothing is left.
    /// </summary>
    public void Settle()
    {
        for (int pass = 0; pass < 8; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            this.window.UpdateLayout();
        }
    }

    /// <inheritdoc />
    public void Dispose() => this.window.Close();

    // The elements of a type in the rows on the screen, in the sequence of the rows.
    private IEnumerable<T> InRows<T>()
        where T : Control =>
        this.list.GetRealizedContainers()
            .Where(predicate: static container => container.IsVisible)
            .OrderBy(keySelector: this.list.IndexFromContainer)
            .SelectMany(selector: static container => container.GetSelfAndVisualDescendants())
            .OfType<T>();

    // An element in a row has the name of the row.
    private string NameOf(Visual? element)
    {
        if (ReferenceEquals(objA: element, objB: this.before))
        {
            return Before;
        }

        if (ReferenceEquals(objA: element, objB: this.after))
        {
            return After;
        }

        if (ReferenceEquals(objA: element, objB: this.list))
        {
            return List;
        }

        return element?.GetSelfAndVisualAncestors()
            .OfType<Control>()
            .Select(selector: this.list.IndexFromContainer)
            .Where(predicate: static position => position >= 0)
            .Select(selector: Row)
            .FirstOrDefault() ?? element?.GetType().Name ?? Nothing;
    }
}
