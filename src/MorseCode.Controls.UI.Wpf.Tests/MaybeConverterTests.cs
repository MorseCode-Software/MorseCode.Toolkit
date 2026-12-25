using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks that <see cref="MaybeConverter" /> converts a
///     <see cref="Maybe{T}" /> to a value or null, and refuses to convert back. It
///     checks the converter alone and in a binding in XAML.
/// </summary>
public sealed class MaybeConverterTests
{
    [Test]
    public async Task AValueGoesToTheControlAsTheValue() =>
        await Assert.That(Convert(value: Maybe.Some(value: "B"))).IsEqualTo(expected: "B");

    [Test]
    public async Task NoValueGoesToTheControlAsNull() => await Assert.That(Convert(value: Maybe<string>.None)).IsNull();

    [Test]
    [NotInParallel(constraintKey: BindingTrace.Key)]
    public async Task AValueThatIsNotAMaybeFailsWithItsTypeInTheTrace()
    {
        using BindingTrace trace = new();

        await Assert.That(Convert(value: 3)).IsEqualTo(expected: DependencyProperty.UnsetValue);

        await Assert.That(trace.Messages)
            .Contains(expected: "MaybeConverter converts a Maybe<T>, and got a System.Int32.");
    }

    // WPF does not call a converter while the data context is null or the path does not resolve. Thus, a null
    // comes only from a property whose value is null, and such a property is not a Maybe.
    [Test]
    [NotInParallel(constraintKey: BindingTrace.Key)]
    public async Task ANullFails()
    {
        using BindingTrace trace = new();

        await Assert.That(Convert(value: null)).IsEqualTo(expected: DependencyProperty.UnsetValue);
        await Assert.That(trace.Messages).Contains(expected: "MaybeConverter converts a Maybe<T>, and got null.");
    }

    [Test]
    [NotInParallel(constraintKey: BindingTrace.Key)]
    public async Task AConversionBackFailsAndNamesTheConverterForATwoWayBinding()
    {
        using BindingTrace trace = new();

        object result =
            MaybeConverter.Instance.ConvertBack(
                value: "B",
                targetType: typeof(Maybe<string>),
                parameter: null,
                culture: CultureInfo.InvariantCulture);

        await Assert.That(result).IsEqualTo(expected: DependencyProperty.UnsetValue);

        await Assert.That(trace.Messages)
            .Contains(
                expected:
                $"MaybeConverter is for one-way bindings. For a two-way binding to a {typeof(Maybe<string>)}, "
                + "close MaybeConverter<T, TSelf> for the type of the value.");
    }

    [Test]
    public async Task ABindingShowsTheValueAndThenNoValue()
    {
        using ShownMaybe shown = new(items: ["A", "B"], selected: Maybe.Some(value: "B"));

        string first = await shown.Read(read: static view => view.Shown.Text);
        await shown.Change(change: static (_, model) => model.SetSelected(value: Maybe.None));
        string second = await shown.Read(read: static view => view.Shown.Text);

        await Assert.That(first).IsEqualTo(expected: "B");
        await Assert.That(second).IsEqualTo(expected: "nothing");
    }

    [Test]
    public async Task ABindingToAPropertyThatIsNotAMaybeShowsItsFallbackValue()
    {
        using ShownMaybe shown = new(items: [], selected: Maybe.None);

        await Assert.That(await shown.Read(read: static view => view.Refused.Text)).IsEqualTo(expected: "fallback");
    }

    [Test]
    public async Task ATwoWayBindingShowsAnErrorAndWritesNothingBack()
    {
        using ShownMaybe shown = new(items: ["A", "B"], selected: Maybe.Some(value: "B"));

        string first = await shown.Read(read: static view => view.OneWayConverter.Text);
        await shown.Change(change: static (view, _) => view.OneWayConverter.Text = "A");

        await Assert.That(first).IsEqualTo(expected: "B");
        await Assert.That(await shown.HasError(element: static view => view.OneWayConverter)).IsTrue();
        await Assert.That(shown.Model.Writes).IsEmpty();
    }

    private static object? Convert(object? value) =>
        MaybeConverter.Instance.Convert(
            value: value,
            targetType: typeof(object),
            parameter: null,
            culture: CultureInfo.InvariantCulture);
}
