using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks what a placeholder of a shown <see cref="VirtualizingItemsControl" /> shows, with no
///     placeholder template and when the template changes.
/// </summary>
public sealed class VirtualizingItemsControlPlaceholderTests
{
    private const int Total = 30;
    private const int RowHeight = 20;
    private const int RowWidth = 60;
    private const int WindowWidth = 300;

    // With no template, a placeholder is an empty line of text. It shows no text, and it has a height, thus
    // the panel does not make a container for each position.
    [Test]
    public Task APlaceholderWithNoTemplateShowsNoTextAndHasAHeight() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                VirtualizingItemsControl list = MakeList(model: model);
                Window window = Show(list: list);

                model.Give(value: new VirtualRows(TotalCount: Total, Offset: 0, Items: []));
                Settle(window: window);

                List<Control?> views = Views(list: list);

                await Assert.That(views).IsNotEmpty();
                await Assert.That(views.Count).IsLessThan(maximum: Total);
                await Assert.That(views.All(predicate: static view => view is TextBlock { Text: null or "" })).IsTrue();
                await Assert.That(views.All(predicate: static view => view is { Bounds.Height: > 0 })).IsTrue();

                window.Close();
            });

    // In a list from left to right, the panel makes containers until their widths fill the window. The
    // placeholder with no template is as wide as the font size. Thus, the width of the window sets the
    // number of containers, and the length of the list does not. The control wants rows for the positions
    // that show and for one screen of positions on each side of them, and never fewer than 10. The default
    // panel gives a placeholder the width of a row after the first rows, and the panel of Avalonia does not.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task AListFromLeftToRightWithNoPlaceholderTemplateMakesOnlyTheContainersThatFit(bool isStackPanel) =>
        TestApplication.Run(
            test: async () =>
            {
                using RecipeModel model = new(total: 2000, retainedBeyondTheView: 512);

                VirtualizingItemsControl list =
                    new()
                    {
                        ItemTemplate = new FuncDataTemplate<object>(
                            build: static (_, _) => new TextBlock { Width = RowWidth, Text = "row" },
                            supportsRecycling: true),
                        ItemsPanel = new FuncTemplate<Panel?>(
                            func: () =>
                                isStackPanel
                                    ? new VirtualizingStackPanel { Orientation = Orientation.Horizontal }
                                    : new VirtualizingRowPanel { Orientation = Orientation.Horizontal }),
                        Source = model
                    };

                ScrollViewer.SetHorizontalScrollBarVisibility(control: list, value: ScrollBarVisibility.Auto);

                // The number of containers at each layout.
                List<int> containers = [];
                list.LayoutUpdated += (_, _) => containers.Add(item: list.GetRealizedContainers().Count());

                Window window = Show(list: list);
                Settle(window: window);

                int layoutsAtTheStart = containers.Count;
                int containersAtTheStart = containers.Max();
                int builtAtTheStart = model.Built.Count;

                // A jump to positions that have no row shows only placeholders again.
                ScrollViewer scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
                scroller.Offset = new Vector(x: scroller.Extent.Width / 2, y: 0);
                Settle(window: window);

                int mostContainers = containers.Skip(count: layoutsAtTheStart).Max();
                int builtByTheJump = model.Built.Count - builtAtTheStart;

                // Only the last of the containers can start after the end of the window.
                double widthOfTheWindowAndOnePlaceholder = WindowWidth + list.FontSize;

                await Assert.That(containersAtTheStart).IsGreaterThan(minimum: 0);

                await Assert.That(containersAtTheStart * list.FontSize)
                    .IsLessThan(maximum: widthOfTheWindowAndOnePlaceholder);

                await Assert.That(builtAtTheStart).IsLessThanOrEqualTo(maximum: 2 * containersAtTheStart);
                await Assert.That(mostContainers).IsGreaterThan(minimum: 0);

                await Assert.That(mostContainers * list.FontSize)
                    .IsLessThan(maximum: widthOfTheWindowAndOnePlaceholder);

                await Assert.That(builtByTheJump)
                    .IsLessThanOrEqualTo(maximum: mostContainers + 2 * Math.Max(val1: 10, val2: mostContainers));

                window.Close();
            });

    // A template that the app sets or changes at run time reaches each placeholder on the screen, and the
    // rows keep the row template. No template brings the default back.
    [Test]
    public Task APlaceholderTemplateThatChangesReachesEachPlaceholderOnTheScreen() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = new();
                VirtualizingItemsControl list = MakeList(model: model);
                Window window = Show(list: list);

                // Three rows, and placeholders after them.
                model.Give(
                    value: new VirtualRows(
                        TotalCount: Total,
                        Offset: 0,
                        Items:
                        [
                            new VirtualRow(Position: 0),
                            new VirtualRow(Position: 1),
                            new VirtualRow(Position: 2)
                        ]));

                Settle(window: window);

                list.PlaceholderTemplate = Template(text: "one");
                Settle(window: window);
                List<string> first = Texts(list: list);

                list.PlaceholderTemplate = Template(text: "two");
                Settle(window: window);
                List<string> second = Texts(list: list);

                list.PlaceholderTemplate = null;
                Settle(window: window);
                List<string> none = Texts(list: list);

                await Assert.That(first.Take(count: 3))
                    .IsEquivalentTo(expected: ["row", "row", "row"], ordering: CollectionOrdering.Matching);

                await Assert.That(first.Skip(count: 3).All(predicate: static text => text == "one")).IsTrue();
                await Assert.That(second.Take(count: 3).All(predicate: static text => text == "row")).IsTrue();
                await Assert.That(second.Skip(count: 3).All(predicate: static text => text == "two")).IsTrue();
                await Assert.That(none.Skip(count: 3).All(predicate: static text => text == string.Empty)).IsTrue();
                await Assert.That(first.Count).IsGreaterThan(minimum: 3);

                window.Close();
            });

    private static VirtualizingItemsControl MakeList(IVirtualItemsSource model) =>
        new()
        {
            ItemTemplate = new FuncDataTemplate<object>(
                build: static (_, _) => new TextBlock { Height = RowHeight, Text = "row" },
                supportsRecycling: true),
            Source = model
        };

    private static Window Show(VirtualizingItemsControl list)
    {
        Window window = new() { Content = list, Width = WindowWidth, Height = 200 };
        window.Show();

        return window;
    }

    private static FuncDataTemplate<object> Template(string text) =>
        new(build: (_, _) => new TextBlock { Height = RowHeight, Text = text }, supportsRecycling: true);

    // The view of each realized container, in the order of the positions.
    private static List<Control?> Views(ItemsControl list) =>
    [
        .. list.GetRealizedContainers()
            .OrderBy(keySelector: list.IndexFromContainer)
            .Select(selector: static container => (container as ContentPresenter)?.Child)
    ];

    // The text of each realized container, in the order of the positions. A missing text is empty.
    private static List<string> Texts(ItemsControl list) =>
    [
        .. Views(list: list).Select(selector: static view => (view as TextBlock)?.Text ?? string.Empty)
    ];

    // Runs the work of the dispatcher and the layout until nothing is left, as ShownVirtual does.
    private static void Settle(Layoutable window)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}
