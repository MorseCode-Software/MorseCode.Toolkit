using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks a <see cref="VirtualizingItemsControl" /> with its default panel, whose rows have different heights.
///     A test that gives no height has rows of 20 on a screen of 200.
/// </summary>
public sealed class VirtualizingItemsControlRowPanelTests
{
    private const int RowHeight = 20;
    private const int ScreenHeight = 200;

    // The rows from position 500 are higher than the rows that showed. A request and a call of ScrollIntoView show the
    // row in full, and the control reports the request one time.
    [Test]
    [Arguments(40, true)]
    [Arguments(40, false)]
    [Arguments(150, true)]
    [Arguments(150, false)]
    public Task AScrollShowsARowInFullInAPartOfTheListWithHigherRows(int height, bool isRequest) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);

                using ShownVirtual shown =
                    Show(model: model, heightOf: position => position < 500 ? RowHeight : height);

                int[] positions = [726, 517, 995, 640];

                foreach (int position in positions)
                {
                    if (isRequest)
                    {
                        model.Request(position: position);
                    }
                    else
                    {
                        shown.List.ScrollIntoView(index: position);
                    }

                    shown.Settle();

                    await Assert.That(TopOf(shown: shown, position: position)).IsGreaterThanOrEqualTo(minimum: 0);

                    await Assert.That(TopOf(shown: shown, position: position) + height)
                        .IsLessThanOrEqualTo(maximum: ScreenHeight);
                }

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: isRequest ? positions : [], ordering: CollectionOrdering.Matching);
            });

    // This panel does not scroll. Position 8 has a container below the screen, and position 500 has no container. The
    // control keeps the request and tries again, but not without end, and then reports the request.
    [Test]
    [Arguments(8)]
    [Arguments(500)]
    public Task ARequestThatThePanelCannotShowIsReportedAfterALimitedNumberOfTries(int position) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                RecyclingPanel panel = new();
                using ShownVirtual shown = new(model: model, buffer: 0, panel: () => panel);
                shown.SetHeight(height: 100);

                model.Request(position: position);
                shown.Settle();

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [position], ordering: CollectionOrdering.Matching);

                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);
                await Assert.That(panel.ScrollsAsked).IsEqualTo(expected: 3);
            });

    // A template with no scroll viewer gives the control no screen to compare a row with.
    [Test]
    public Task ARequestIsReportedWhenTheTemplateHasNoScrollViewer() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 5);
                using ShownVirtual shown = new(model: model, buffer: 0);

                shown.List.Template =
                    new FuncControlTemplate<VirtualizingItemsControl>(
                        build: static (control, scope) =>
                            new ItemsPresenter { Name = "PART_ItemsPresenter", ItemsPanel = control.ItemsPanel }
                                .RegisterInNameScope(scope: scope));

                shown.Settle();
                model.Request(position: 3);
                shown.Settle();

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [3], ordering: CollectionOrdering.Matching);
            });

    // A list whose row views have the heights that the function gives for their positions.
    private static ShownVirtual Show(IVirtualItemsSource model, Func<int, int> heightOf)
    {
        ShownVirtual shown = new(model: model, buffer: 10);
        shown.List.ItemTemplate = RowTemplate(heightOf: heightOf);
        shown.Settle();

        return shown;
    }

    private static FuncDataTemplate<object> RowTemplate(Func<int, int> heightOf) =>
        new(
            build: (_, _) =>
            {
                Border view = new();

                view.DataContextChanged +=
                    (_, _) =>
                        view.Height = view.DataContext is VirtualRow row ? heightOf(arg: row.Position) : RowHeight;

                return view;
            },
            supportsRecycling: true);

    // The top of the container of a position on the screen, or NaN for a position with no container.
    private static double TopOf(ShownVirtual shown, int position) =>
        shown.List.ContainerFromIndex(index: position)
            ?.TranslatePoint(point: default, relativeTo: shown.Scroller)
            ?.Y
        ?? double.NaN;
}
