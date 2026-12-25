using System.Linq;
using System.Threading.Tasks;
using MorseCode.Controls.ViewModels;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Toolkit.Samples.Workbench.Tests;

/// <summary>
///     Checks the view model. It builds a row view model only for the rows in the range that the
///     view reports. It also releases the row view models when it stops.
/// </summary>
public sealed class WorkbenchViewModelTests
{
    [Test]
    public async Task NoRowIsBuiltBeforeTheViewReportsARange()
    {
        IRowTracker tracker = RowTracker.Create();

        using IWorkbenchViewModel viewModel = Create(tracker: tracker, retainedBeyondTheView: 8);

        await Assert.That(Count(cell: tracker.BuiltCell)).IsEqualTo(expected: 0);
        await Assert.That(viewModel.Source.Rows.Value.Items.Count).IsEqualTo(expected: 0);
    }

    [Test]
    public async Task TheJumpActionRequestsAScrollFarDownAndTheViewClearsIt()
    {
        IRowTracker tracker = RowTracker.Create();

        using IWorkbenchViewModel viewModel = Create(tracker: tracker, retainedBeyondTheView: 8);

        await Assert.That(viewModel.Source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);

        viewModel.Jump.Execute(parameter: null);

        ScrollRequest request = new(Position: 450_000, Number: 0, Attempt: 0);

        await Assert.That(viewModel.Source.ScrollRequest.Value)
            .IsEqualTo(expected: Maybe<ScrollRequest>.Some(value: request));

        // The list reports the request after it shows the row.
        viewModel.Source.ScrollHandled.Execute(parameter: request);

        await Assert.That(viewModel.Source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
    }

    [Test]
    public async Task OnlyTheRowsInTheRangeAreBuiltAndTheyStartAtTheOffset()
    {
        IRowTracker tracker = RowTracker.Create();

        using IWorkbenchViewModel viewModel = Create(tracker: tracker, retainedBeyondTheView: 8);

        Report(viewModel: viewModel, first: 400_000, count: 12);

        IRowViewModel first = viewModel.Source.Rows.Value.Items.OfType<IRowViewModel>().First();

        await Assert.That(Count(cell: tracker.BuiltCell)).IsEqualTo(expected: 12);
        await Assert.That(Count(cell: tracker.AliveCell)).IsEqualTo(expected: 12);
        await Assert.That(viewModel.Source.Rows.Value.Offset).IsEqualTo(expected: 400_000);
        await Assert.That(viewModel.Source.Rows.Value.Items.Count).IsEqualTo(expected: 12);
        await Assert.That(first.Position).IsEqualTo(expected: 400_000);
        await Assert.That(first.Title.Value).IsEqualTo(expected: "Item 400,000");
    }

    [Test]
    public async Task ARowThatLeftTheRangeIsDisposedOnlyAfterTheRetainedRowsFillUp()
    {
        IRowTracker tracker = RowTracker.Create();

        using IWorkbenchViewModel viewModel = Create(tracker: tracker, retainedBeyondTheView: 8);

        Report(viewModel: viewModel, first: 0, count: 10);
        Report(viewModel: viewModel, first: 100_000, count: 10);

        // Ten rows left the range, and the map keeps eight of them. Thus, the map releases two.
        await Assert.That(Count(cell: tracker.BuiltCell)).IsEqualTo(expected: 20);
        await Assert.That(Count(cell: tracker.AliveCell)).IsEqualTo(expected: 18);
    }

    [Test]
    public async Task DisposingTheViewModelDisposesEveryRow()
    {
        IRowTracker tracker = RowTracker.Create();
        IWorkbenchViewModel viewModel = Create(tracker: tracker, retainedBeyondTheView: 8);

        Report(viewModel: viewModel, first: 10, count: 10);
        Report(viewModel: viewModel, first: 5_000, count: 10);

        viewModel.Dispose();

        await Assert.That(Count(cell: tracker.AliveCell)).IsEqualTo(expected: 0);
    }

    internal static IWorkbenchViewModel Create(IRowTracker tracker, int retainedBeyondTheView) =>
        WorkbenchViewModel.Create(
            bindingScheduler: BindingScheduler.Immediate,
            tracker: tracker,
            totalCount: 500_000,
            retainedBeyondTheView: retainedBeyondTheView);

    internal static int Count(Cell<int> cell) => Transaction.Run(f: cell.Sample);

    // The list reports the rows on the screen and the rows that it wants. Here the two are the same.
    private static void Report(IWorkbenchViewModel viewModel, int first, int count)
    {
        ItemRange range = new(First: first, Count: count);

        viewModel.Source.RangeReported.Execute(
            parameter: new ReportedRange(
                Visible: range,
                Constructed: range,
                FirstVisibilityAmount: 1.0,
                LastVisibilityAmount: 1.0));
    }
}
