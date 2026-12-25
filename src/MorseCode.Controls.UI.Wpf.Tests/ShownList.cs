using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A list box with a panel, in a window that the screen does not show. The screen of the
///     list is 200 long in each direction. A row has the length of its <see cref="PanelRow" />, and
///     each other item is a placeholder with a length of 20.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IDisposable does not say what this closes.
internal sealed class ShownList : IDisposable
{
    /// <summary>
    ///     The length of the screen of the list.
    /// </summary>
    public const double Screen = 200;

    private const double PlaceholderLength = 20;

    // The theme puts a space of 1 at each side of the list, inside its border.
    private const double Outside = Screen + 2;

    /// <summary>
    ///     The key that keeps two tests that use the keyboard focus from running together.
    ///     Windows gives the focus to one window of a process.
    /// </summary>
    public const string FocusKey = "keyboard focus";

    /// <summary>
    ///     The number of times that a test that uses the keyboard focus runs again when it fails.
    ///     Windows can move the focus at any time, for example when a window closes.
    /// </summary>
    public const int FocusRetries = 3;

    private readonly HwndSource source;
    private readonly Type panelType;

    private ShownList(IEnumerable items, ListOptions options)
    {
        bool isVertical = options.Orientation == Orientation.Vertical;
        this.panelType = options.PanelType;

        this.List =
            new ListBox
            {
                ItemTemplateSelector = new RowTemplates(isVertical: isVertical, across: options.Across),
                ItemContainerStyle = PlainContainer(),
                ItemsPanel = this.MakePanel(orientation: options.Orientation),
                BorderThickness = new Thickness(uniformLength: 0),
                Padding = new Thickness(uniformLength: 0),
                Width = Outside,
                Height = Outside,
                ItemsSource = items
            };

        VirtualizingPanel.SetVirtualizationMode(element: this.List, value: options.Mode);

        // The bars take a part of the screen of the list.
        ScrollViewer.SetHorizontalScrollBarVisibility(
            element: this.List,
            horizontalScrollBarVisibility: ScrollBarVisibility.Hidden);

        ScrollViewer.SetVerticalScrollBarVisibility(
            element: this.List,
            verticalScrollBarVisibility: ScrollBarVisibility.Hidden);

        this.source =
            new HwndSource(
                parameters: new HwndSourceParameters(name: nameof(ShownList), width: 300, height: 300)
                {
                    WindowStyle = 0
                }) { RootVisual = this.List };

        this.Settle();
    }

    /// <summary>
    ///     Gets the list box.
    /// </summary>
    public ListBox List { get; }

    /// <summary>
    ///     Gets the panel that the list box has now.
    /// </summary>
    public Panel Panel => this.Find(type: this.panelType) as Panel ?? throw new InvalidOperationException();

    /// <summary>
    ///     Gets the scroll viewer of the list box.
    /// </summary>
    public ScrollViewer Scroller =>
        this.Find(type: typeof(ScrollViewer)) as ScrollViewer ?? throw new InvalidOperationException();

    /// <summary>
    ///     Gets the rows on the screen, in the order of their positions.
    /// </summary>
    public IReadOnlyList<ShownRow> Rows =>
    [
        .. this.Panel.Children.OfType<ListBoxItem>()
            .Select(
                selector: container =>
                {
                    Rect bounds =
                        container.TransformToAncestor(ancestor: this.Scroller)
                            .TransformBounds(rect: new Rect(size: container.RenderSize));

                    bool isVertical =
                        this.Panel is not VirtualizingRowPanel { Orientation: Orientation.Horizontal };

                    return new ShownRow(
                        Index: this.List.ItemContainerGenerator.IndexFromContainer(container: container),
                        Id: container.Content is PanelRow row ? row.Id : -1,
                        Start: isVertical ? bounds.Top : bounds.Left,
                        Length: isVertical ? bounds.Height : bounds.Width,
                        Container: container);
                })
            .Where(predicate: static row => row is { End: > 0.01, Start: < Screen - 0.01 })
    ];

    /// <summary>
    ///     Runs a test on a thread of its own, and gives its result to the assertions.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="items">The items of the list box.</param>
    /// <param name="options">The other options of the list box.</param>
    /// <param name="test">The test, which gets the shown list box.</param>
    /// <returns>The result.</returns>
    public static async Task<T> Run<T>(IEnumerable items, ListOptions options, Func<ShownList, T> test)
    {
        using DispatcherThread thread = new();

        return await thread.Dispatcher.InvokeAsync(
            callback: () =>
            {
                using ShownList shown = new(items: items, options: options);

                return test(arg: shown);
            });
    }

    /// <summary>
    ///     Runs a test with the usual options.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="items">The items of the list box.</param>
    /// <param name="test">The test, which gets the shown list box.</param>
    /// <returns>The result.</returns>
    public static Task<T> Run<T>(IEnumerable items, Func<ShownList, T> test) =>
        Run(items: items, options: new ListOptions(), test: test);

    /// <summary>
    ///     Waits until the layout and the bindings are done.
    /// </summary>
    public void Settle()
    {
        this.List.UpdateLayout();
        this.List.Dispatcher.Invoke(callback: static () => { }, priority: DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    ///     Scrolls to an offset in the direction of the list.
    /// </summary>
    /// <param name="offset">The offset.</param>
    public void ScrollTo(double offset)
    {
        this.Scroller.ScrollToVerticalOffset(offset: offset);
        this.Settle();
    }

    /// <summary>
    ///     Shows an item, as an application does.
    /// </summary>
    /// <param name="index">The position of the item.</param>
    public void ScrollIntoView(int index)
    {
        if (this.List.Items[index: index] is { } item)
        {
            this.List.ScrollIntoView(item: item);
        }

        this.Settle();
    }

    /// <summary>
    ///     Gives the keyboard focus to the container of a row on the screen.
    /// </summary>
    /// <param name="index">The position of the row.</param>
    /// <returns>The container.</returns>
    public ListBoxItem Focus(int index)
    {
        ListBoxItem container = this.Rows.First(predicate: row => row.Index == index).Container;
        container.Focus();
        this.Settle();

        return container;
    }

    /// <summary>
    ///     Presses a key on the element that has the focus.
    /// </summary>
    /// <param name="key">The key.</param>
    public void Press(Key key)
    {
        if (Keyboard.FocusedElement is UIElement focused)
        {
            focused.RaiseEvent(
                e: new KeyEventArgs(keyboard: Keyboard.PrimaryDevice, inputSource: this.source, timestamp: 0, key: key)
                {
                    RoutedEvent = Keyboard.KeyDownEvent
                });
        }

        this.Settle();
    }

    /// <summary>
    ///     Gives the list box a new panel, as a new template does.
    /// </summary>
    public void ReplacePanel()
    {
        this.List.ItemsPanel = this.MakePanel(orientation: Orientation.Vertical);
        this.Settle();
    }

    /// <inheritdoc />
    public void Dispose() => this.source.Dispose();

    private static Style PlainContainer()
    {
        Style style = new(targetType: typeof(ListBoxItem));
        style.Setters.Add(item: new Setter(property: Control.PaddingProperty, value: new Thickness(uniformLength: 0)));

        style.Setters.Add(
            item: new Setter(property: Control.BorderThicknessProperty, value: new Thickness(uniformLength: 0)));

        return style;
    }

    private ItemsPanelTemplate MakePanel(Orientation orientation)
    {
        FrameworkElementFactory panel = new(type: this.panelType);
        panel.SetValue(dp: StackPanel.OrientationProperty, value: orientation);

        return new ItemsPanelTemplate(root: panel);
    }

    private DependencyObject? Find(Type type)
    {
        Queue<DependencyObject> queue = new(collection: [this.List]);

        while (queue.Count > 0)
        {
            DependencyObject element = queue.Dequeue();

            if (type.IsInstanceOfType(o: element))
            {
                return element;
            }

            for (int child = 0; child < VisualTreeHelper.GetChildrenCount(reference: element); child++)
            {
                queue.Enqueue(item: VisualTreeHelper.GetChild(reference: element, childIndex: child));
            }
        }

        return null;
    }

    private sealed class RowTemplates(in bool isVertical, in double across) : DataTemplateSelector
    {
        private readonly DataTemplate row = RowTemplate(isVertical: isVertical, across: across);
        private readonly DataTemplate placeholder = PlaceholderTemplate(isVertical: isVertical);

        public override DataTemplate SelectTemplate(object? item, DependencyObject container) =>
            item is PanelRow ? this.row : this.placeholder;

        private static DataTemplate RowTemplate(bool isVertical, double across)
        {
            FrameworkElementFactory view = new(type: typeof(Border));

            view.SetBinding(
                dp: isVertical ? FrameworkElement.HeightProperty : FrameworkElement.WidthProperty,
                binding: new Binding(path: nameof(PanelRow.Length)));

            view.SetValue(
                dp: isVertical ? FrameworkElement.WidthProperty : FrameworkElement.HeightProperty,
                value: across);

            return new DataTemplate { VisualTree = view };
        }

        private static DataTemplate PlaceholderTemplate(bool isVertical)
        {
            FrameworkElementFactory view = new(type: typeof(Border));

            view.SetValue(
                dp: isVertical ? FrameworkElement.HeightProperty : FrameworkElement.WidthProperty,
                value: PlaceholderLength);

            return new DataTemplate { VisualTree = view };
        }
    }
}
