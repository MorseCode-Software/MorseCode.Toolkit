using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Mvvm.Tests;

// Each test makes a bindable through the factory of the output. A test of Dispose examines a behavior
// that the bindable shows only until its Dispose method runs. Thus, it shows that Dispose of the view
// model disposes the object that the factory made. A test of a comparer or an enablement cell examines
// a behavior that only that argument gives. Thus, it shows that the factory gives the argument to
// SodaFlow.
public sealed class ViewModelBaseBindableFactoryTests
{
    [Test]
    public async Task OneWayValueStopsItsNotificationsAtDispose()
    {
        CellSink<int> cellSink = Cell.CreateSink(initialValue: 1);
        List<IOneWayBindableValue<int>> made = [];

        ViewModelBase viewModel =
            Create(register: output => made.Add(item: output.BindableFactory.CreateOneWay(cell: cellSink)));

        int notifications = 0;
        made[0].PropertyChanged += (_, _) => notifications++;

        cellSink.Send(value: 2);
        int notificationsBeforeDispose = notifications;

        viewModel.Dispose();
        cellSink.Send(value: 3);

        await Assert.That(notificationsBeforeDispose).IsEqualTo(expected: 1);
        await Assert.That(notifications).IsEqualTo(expected: 1);
    }

    [Test]
    public async Task TwoWayValueOverAStreamRefusesAWriteAfterDispose()
    {
        CellSink<int> cellSink = Cell.CreateSink(initialValue: 1);
        StreamSink<int> editsStreamSink = Stream.CreateSink<int>();
        List<ITwoWayBindableValue<int>> made = [];

        ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(
                        item: output.BindableFactory.CreateTwoWay(cell: cellSink, editsStreamSink: editsStreamSink)));

        made[0].Value = 2;
        viewModel.Dispose();

        Exception caught = Catch(action: () => made[0].Value = 3);

        await Assert.That(caught).IsTypeOf<ObjectDisposedException>();
    }

    [Test]
    public async Task TwoWayValueOverACellSinkRefusesAWriteAfterDispose()
    {
        CellSink<int> cellSink = Cell.CreateSink(initialValue: 1);
        List<ITwoWayBindableValue<int>> made = [];

        ViewModelBase viewModel =
            Create(register: output => made.Add(item: output.BindableFactory.CreateTwoWay(sink: cellSink)));

        made[0].Value = 2;
        viewModel.Dispose();

        Exception caught = Catch(action: () => made[0].Value = 3);

        await Assert.That(caught).IsTypeOf<ObjectDisposedException>();
    }

    [Test]
    public async Task ActionWithAParameterIsNotAvailableAfterDispose()
    {
        StreamSink<string> firingsStreamSink = Stream.CreateSink<string>();
        List<IBindableAction<string>> made = [];

        ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(item: output.BindableFactory.CreateBindableAction(firingsStreamSink: firingsStreamSink)));

        bool availableBeforeDispose = made[0].CanExecute(parameter: "parameter");
        viewModel.Dispose();

        await Assert.That(availableBeforeDispose).IsTrue();
        await Assert.That(made[0].CanExecute(parameter: "parameter")).IsFalse();
    }

    [Test]
    public async Task ActionWithNoParameterIsNotAvailableAfterDispose()
    {
        StreamSink<Unit> firingsStreamSink = Stream.CreateSink<Unit>();
        List<IBindableAction> made = [];

        ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(item: output.BindableFactory.CreateBindableAction(firingsStreamSink: firingsStreamSink)));

        bool availableBeforeDispose = made[0].CanExecute(parameter: null);
        viewModel.Dispose();

        await Assert.That(availableBeforeDispose).IsTrue();
        await Assert.That(made[0].CanExecute(parameter: null)).IsFalse();
    }

    [Test]
    public async Task ActionWithAnOptionalParameterIsNotAvailableAfterDispose()
    {
        StreamSink<Maybe<string>> firingsStreamSink = Stream.CreateSink<Maybe<string>>();
        List<IBindableAction<Maybe<string>>> made = [];

        ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(item: output.BindableFactory.CreateBindableAction(firingsStreamSink: firingsStreamSink)));

        bool availableBeforeDispose = made[0].CanExecute(parameter: null);
        viewModel.Dispose();

        await Assert.That(availableBeforeDispose).IsTrue();
        await Assert.That(made[0].CanExecute(parameter: null)).IsFalse();
    }

    [Test]
    public async Task OneWayValueWithAComparerRaisesNoChangeForAnEqualValue()
    {
        CellSink<string> cellSink = Cell.CreateSink(initialValue: "a");
        List<IOneWayBindableValue<string>> made = [];

        using ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(
                        item: output.BindableFactory.CreateOneWay(
                            cell: cellSink,
                            comparer: StringComparer.OrdinalIgnoreCase)));

        int notifications = 0;
        made[0].PropertyChanged += (_, _) => notifications++;

        cellSink.Send(value: "A");
        int notificationsAfterAnEqualValue = notifications;

        cellSink.Send(value: "b");

        await Assert.That(notificationsAfterAnEqualValue).IsEqualTo(expected: 0);
        await Assert.That(notifications).IsEqualTo(expected: 1);
    }

    [Test]
    public async Task TwoWayValueOverAStreamWithAComparerRaisesNoChangeForAnEqualValue()
    {
        CellSink<string> cellSink = Cell.CreateSink(initialValue: "a");
        StreamSink<string> editsStreamSink = Stream.CreateSink<string>();
        List<ITwoWayBindableValue<string>> made = [];

        using ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(
                        item: output.BindableFactory.CreateTwoWay(
                            cell: cellSink,
                            editsStreamSink: editsStreamSink,
                            comparer: StringComparer.OrdinalIgnoreCase)));

        int notifications = 0;
        made[0].PropertyChanged += (_, _) => notifications++;

        cellSink.Send(value: "A");
        int notificationsAfterAnEqualValue = notifications;

        cellSink.Send(value: "b");

        await Assert.That(notificationsAfterAnEqualValue).IsEqualTo(expected: 0);
        await Assert.That(notifications).IsEqualTo(expected: 1);
    }

    [Test]
    public async Task TwoWayValueOverACellSinkWithAComparerRaisesNoChangeForAnEqualValue()
    {
        CellSink<string> cellSink = Cell.CreateSink(initialValue: "a");
        List<ITwoWayBindableValue<string>> made = [];

        using ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(
                        item: output.BindableFactory.CreateTwoWay(
                            sink: cellSink,
                            comparer: StringComparer.OrdinalIgnoreCase)));

        int notifications = 0;
        made[0].PropertyChanged += (_, _) => notifications++;

        cellSink.Send(value: "A");
        int notificationsAfterAnEqualValue = notifications;

        cellSink.Send(value: "b");

        await Assert.That(notificationsAfterAnEqualValue).IsEqualTo(expected: 0);
        await Assert.That(notifications).IsEqualTo(expected: 1);
    }

    [Test]
    public async Task ActionWithAParameterSendsOnlyWhileItsEnablementCellIsTrue()
    {
        StreamSink<string> firingsStreamSink = Stream.CreateSink<string>();
        CellSink<bool> isEnabledCellSink = Cell.CreateSink(initialValue: false);
        List<string> sent = [];
        List<IBindableAction<string>> made = [];

        using IListener listener = firingsStreamSink.Listen(handler: sent.Add);

        using ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(
                        item: output.BindableFactory.CreateBindableAction(
                            firingsStreamSink: firingsStreamSink,
                            isEnabledCell: isEnabledCellSink)));

        bool availableWhileFalse = made[0].CanExecute(parameter: "first");
        made[0].Execute(parameter: "first");
        int sentWhileFalse = sent.Count;

        isEnabledCellSink.Send(value: true);
        bool availableWhileTrue = made[0].CanExecute(parameter: "second");
        made[0].Execute(parameter: "second");

        await Assert.That(availableWhileFalse).IsFalse();
        await Assert.That(sentWhileFalse).IsEqualTo(expected: 0);
        await Assert.That(availableWhileTrue).IsTrue();
        await Assert.That(sent).IsEquivalentTo(expected: ["second"], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task ActionWithNoParameterSendsOnlyWhileItsEnablementCellIsTrue()
    {
        StreamSink<Unit> firingsStreamSink = Stream.CreateSink<Unit>();
        CellSink<bool> isEnabledCellSink = Cell.CreateSink(initialValue: false);
        List<Unit> sent = [];
        List<IBindableAction> made = [];

        using IListener listener = firingsStreamSink.Listen(handler: sent.Add);

        using ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(
                        item: output.BindableFactory.CreateBindableAction(
                            firingsStreamSink: firingsStreamSink,
                            isEnabledCell: isEnabledCellSink)));

        bool availableWhileFalse = made[0].CanExecute(parameter: null);
        made[0].Execute(parameter: null);
        int sentWhileFalse = sent.Count;

        isEnabledCellSink.Send(value: true);
        bool availableWhileTrue = made[0].CanExecute(parameter: null);
        made[0].Execute(parameter: null);

        await Assert.That(availableWhileFalse).IsFalse();
        await Assert.That(sentWhileFalse).IsEqualTo(expected: 0);
        await Assert.That(availableWhileTrue).IsTrue();
        await Assert.That(sent.Count).IsEqualTo(expected: 1);
    }

    [Test]
    public async Task ActionWithAnOptionalParameterSendsOnlyWhileItsEnablementCellIsTrue()
    {
        StreamSink<Maybe<string>> firingsStreamSink = Stream.CreateSink<Maybe<string>>();
        CellSink<bool> isEnabledCellSink = Cell.CreateSink(initialValue: false);
        List<Maybe<string>> sent = [];
        List<IBindableAction<Maybe<string>>> made = [];

        using IListener listener = firingsStreamSink.Listen(handler: sent.Add);

        using ViewModelBase viewModel =
            Create(
                register: output =>
                    made.Add(
                        item: output.BindableFactory.CreateBindableAction(
                            firingsStreamSink: firingsStreamSink,
                            isEnabledCell: isEnabledCellSink)));

        bool availableWhileFalse = made[0].CanExecute(parameter: null);
        made[0].Execute(parameter: null);
        int sentWhileFalse = sent.Count;

        isEnabledCellSink.Send(value: true);
        bool availableWhileTrue = made[0].CanExecute(parameter: null);
        made[0].Execute(parameter: null);
        made[0].Execute(parameter: "second");

        await Assert.That(availableWhileFalse).IsFalse();
        await Assert.That(sentWhileFalse).IsEqualTo(expected: 0);
        await Assert.That(availableWhileTrue).IsTrue();

        await Assert.That(sent)
            .IsEquivalentTo(
                expected: [Maybe.None, Maybe.Some(value: "second")],
                ordering: CollectionOrdering.Matching);
    }

    private static ViewModelBase Create(Action<ViewModelBase.IOutput> register) =>
        ViewModelBase.CreateBase(
            bindingScheduler: BindingScheduler.Immediate,
            continuation: (output, construct) =>
            {
                register(obj: output);

                return construct.Construct(constructor: static viewModelBase => viewModelBase);
            });

    private static Exception Catch(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            return exception;
        }

        throw new InvalidOperationException(message: "The action did not throw an exception.");
    }
}
