using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MorseCode.Controls.ViewModels;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     A <see cref="VirtualizingItemsControl" /> with the source of a model, in a window that the screen does
///     not show. The list is 200 high. Unless a test gives other heights, each row and each placeholder
///     is 20 high, and the list shows ten of them.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IDisposable does not say what this closes.
internal sealed class ShownVirtual : IDisposable
{
    /// <summary>
    ///     The text of a placeholder in <see cref="Texts" />.
    /// </summary>
    public const string Placeholder = "placeholder";

    private const double Screen = 200;

    private readonly HwndSource source;

    private ShownVirtual(IVirtualItemsSource model, VirtualOptions options)
    {
        this.List =
            options.Buffer.Match(
                onSome: static positions => new VirtualizingItemsControl(bufferFor: _ => positions),
                onNone: static () => new VirtualizingItemsControl());

        this.List.ItemTemplate = RowText.Template(height: options.RowHeight);

        options.PlaceholderHeight.MatchSome(
            onSome: height => this.List.PlaceholderTemplate = PlaceholderTemplate(height: height, text: Placeholder));

        options.Panel.MatchSome(onSome: panel => this.List.ItemsPanel = panel());

        // A bar takes a part of the screen.
        ScrollViewer.SetHorizontalScrollBarVisibility(
            element: this.List,
            horizontalScrollBarVisibility: ScrollBarVisibility.Hidden);

        ScrollViewer.SetVerticalScrollBarVisibility(
            element: this.List,
            verticalScrollBarVisibility: ScrollBarVisibility.Hidden);

        this.List.Visibility = options.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        this.List.Source = model;
        options.Prepare(obj: this.List);

        this.Parent = new Border { Width = 300, Height = Screen, Child = this.List };

        // The size is in pixels, and on a screen with a high density a length has two pixels or more.
        this.source = Show(root: this.Parent);

        this.Settle();
    }

    /// <summary>
    ///     Gets the control.
    /// </summary>
    public VirtualizingItemsControl List { get; }

    /// <summary>
    ///     Gets the element that the control is in. It has the height of the screen of the list.
    /// </summary>
    public Border Parent { get; }

    /// <summary>
    ///     Gets the scroll viewer of the control.
    /// </summary>
    public ScrollViewer Scroller => Descendants<ScrollViewer>(element: this.List).First();

    /// <summary>
    ///     Gets the text of each position on the screen, in the order of the positions.
    /// </summary>
    public IReadOnlyList<string> Texts => [.. this.Places.Select(selector: static place => place.Text)];

    /// <summary>
    ///     Gets each position on the screen, with its text and the place where it starts.
    /// </summary>
    public IReadOnlyList<(int Position, string Text, double Start)> Places =>
    [
        .. this.Containers
            .Select(
                selector: pair =>
                (
                    pair.Position,
                    Text: Descendants<TextBlock>(element: pair.Container)
                        .Where(predicate: static text => text.IsVisible)
                        .Select(selector: static text => text.Text)
                        .DefaultIfEmpty(defaultValue: "none")
                        .First(),
                    Start: pair.Container.TransformToAncestor(ancestor: this.Scroller).Transform(point: default).Y,
                    pair.Container.RenderSize.Height))
            .Where(predicate: static place => place.Start + place.Height > 0.01 && place.Start < Screen - 0.01)
            .Select(selector: static place => (place.Position, place.Text, Start: Math.Round(a: place.Start)))
    ];

    /// <summary>
    ///     Gets each container with its position, in the order of the positions.
    /// </summary>
    public IReadOnlyList<(int Position, FrameworkElement Container)> Containers =>
    [
        .. Descendants<Panel>(element: this.List)
            .First(predicate: static panel => panel.IsItemsHost)
            .Children.OfType<FrameworkElement>()
            .Select(
                selector: container =>
                    (Position: this.List.ItemContainerGenerator.IndexFromContainer(container: container), container))
            .Where(predicate: static pair => pair.Position >= 0)
            .OrderBy(keySelector: static pair => pair.Position)
    ];

    /// <summary>
    ///     Runs a test on a thread of its own, and gives its result to the assertions.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="model">The source of the control.</param>
    /// <param name="options">The options.</param>
    /// <param name="test">The test, which gets the shown control.</param>
    /// <returns>The result.</returns>
    public static async Task<T> Run<T>(IVirtualItemsSource model, VirtualOptions options, Func<ShownVirtual, T> test)
    {
        using DispatcherThread thread = new();

        T result =
            await thread.Dispatcher.InvokeAsync(
                callback: () =>
                {
                    using ShownVirtual shown = new(model: model, options: options);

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
    ///     Runs a test with the usual options.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="model">The source of the control.</param>
    /// <param name="test">The test, which gets the shown control.</param>
    /// <returns>The result.</returns>
    public static Task<T> Run<T>(IVirtualItemsSource model, Func<ShownVirtual, T> test) =>
        Run(model: model, options: new VirtualOptions(), test: test);

    /// <summary>
    ///     Puts an element in a window that the screen does not show.
    /// </summary>
    /// <param name="root">The element.</param>
    /// <returns>The window.</returns>
    // The size is in pixels, and on a screen with a high density a length has two pixels or more.
    public static HwndSource Show(Visual root)
    {
        HwndSource source =
            new(
                parameters: new HwndSourceParameters(name: nameof(ShownVirtual), width: 900, height: 600)
                {
                    WindowStyle = 0
                });

        source.RootVisual = root;

        return source;
    }

    /// <summary>
    ///     Makes a template for a placeholder.
    /// </summary>
    /// <param name="height">The height of the placeholder.</param>
    /// <param name="text">The text of the placeholder.</param>
    /// <returns>The template.</returns>
    public static DataTemplate PlaceholderTemplate(double height, string text)
    {
        FrameworkElementFactory view = new(type: typeof(TextBlock));
        view.SetValue(dp: FrameworkElement.HeightProperty, value: height);
        view.SetValue(dp: TextBlock.TextProperty, value: text);

        return new DataTemplate { VisualTree = view };
    }

    /// <summary>
    ///     Makes a template for a panel.
    /// </summary>
    /// <typeparam name="T">The type of the panel.</typeparam>
    /// <param name="orientation">The direction of the panel.</param>
    /// <returns>The template.</returns>
    public static ItemsPanelTemplate PanelTemplate<T>(Orientation orientation = Orientation.Vertical)
        where T : Panel
    {
        FrameworkElementFactory panel = new(type: typeof(T));

        // The panel of WPF has a property of its own. VirtualizingRowPanel has the one of StackPanel.
        panel.SetValue(
            dp: typeof(T) == typeof(VirtualizingStackPanel)
                ? VirtualizingStackPanel.OrientationProperty
                : StackPanel.OrientationProperty,
            value: orientation);

        return new ItemsPanelTemplate(root: panel);
    }

    /// <summary>
    ///     Finds the elements of a type in an element, from the top down.
    /// </summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="element">The element.</param>
    /// <returns>The elements.</returns>
    public static IEnumerable<T> Descendants<T>(DependencyObject element)
        where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(reference: element); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(reference: element, childIndex: index);

            if (child is T found)
            {
                yield return found;
            }

            foreach (T descendant in Descendants<T>(element: child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>
    ///     Gets or sets a value that says if <see cref="Settle" /> also waits until WPF drew the window. WPF
    ///     draws at the speed of the display, and that takes most of the time of a test with many steps.
    /// </summary>
    public bool WaitsForDrawing { get; set; } = true;

    /// <summary>
    ///     Runs the work of the dispatcher and the layout until nothing is left.
    /// </summary>
    public void Settle()
    {
        if (!this.WaitsForDrawing)
        {
            // The control does its work before the layout. A report, an answer, and the layout after it are one pass.
            for (int pass = 0; pass < 6; pass++)
            {
                this.List.Dispatcher.Invoke(callback: static () => { }, priority: DispatcherPriority.DataBind);
                this.List.UpdateLayout();
            }

            return;
        }

        this.List.UpdateLayout();
        this.List.Dispatcher.Invoke(callback: static () => { }, priority: DispatcherPriority.ApplicationIdle);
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

    /// <summary>
    ///     Puts the control into a page that scrolls, and runs the layout. The control is 100 long, and the page
    ///     has 1,000 before it and 1,000 after it. The start of the page is on the screen.
    /// </summary>
    /// <param name="orientation">The direction in which the page scrolls.</param>
    /// <returns>The scroll viewer of the page.</returns>
    public ScrollViewer PutInAPage(Orientation orientation)
    {
        bool isVertical = orientation == Orientation.Vertical;

        this.Parent.Child = null;
        this.List.Height = 100;
        this.List.Width = isVertical ? double.NaN : 100;

        StackPanel stack = new() { Orientation = orientation };
        stack.Children.Add(element: Space());
        stack.Children.Add(element: this.List);
        stack.Children.Add(element: Space());

        ScrollViewer page = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = stack };
        this.Parent.Child = page;
        this.Settle();

        return page;

        Border Space() => isVertical ? new Border { Height = 1000 } : new Border { Width = 1000 };
    }

    /// <summary>
    ///     Takes the control out of its window.
    /// </summary>
    public void Remove()
    {
        this.Parent.Child = null;
        this.Settle();
    }

    /// <summary>
    ///     Puts the control back into its window.
    /// </summary>
    public void Return()
    {
        this.Parent.Child = this.List;
        this.Settle();
    }

    /// <inheritdoc />
    public void Dispose() => this.source.Dispose();
}
