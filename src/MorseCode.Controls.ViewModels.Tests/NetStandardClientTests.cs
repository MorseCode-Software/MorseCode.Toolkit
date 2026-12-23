using System.Collections.Generic;
using System.Threading.Tasks;
using MorseCode.Controls.ViewModels.NetStandardClient;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.ViewModels.Tests;

/// <summary>
///     Checks a library that the compiler built against the netstandard2.0 build of the package. With the
///     build that these tests run, it can set each property that has an init accessor. The runtime finds
///     an accessor by its full signature, and that signature names the type IsExternalInit.
/// </summary>
public sealed class NetStandardClientTests
{
    [Test]
    public async Task ANetStandardLibrarySetsThePropertiesOfARange() =>
        await Assert
            .That(ValueEdits.Edit(range: ItemRange.Empty, first: 3, count: 4))
            .IsEqualTo(expected: new ItemRange(First: 3, Count: 4));

    [Test]
    public async Task ANetStandardLibrarySetsThePropertiesOfAReport()
    {
        ItemRange visible = new(First: 3, Count: 4);
        ItemRange constructed = new(First: 1, Count: 8);

        ReportedRange report =
            ValueEdits.Edit(
                report: ReportedRange.Empty,
                visible: visible,
                constructed: constructed,
                firstVisibilityAmount: 0.25,
                lastVisibilityAmount: 0.75,
                ahead: 5);

        await Assert.That(report.Visible).IsEqualTo(expected: visible);
        await Assert.That(report.Constructed).IsEqualTo(expected: constructed);
        await Assert.That(report.FirstVisibilityAmount).IsEqualTo(expected: 0.25);
        await Assert.That(report.LastVisibilityAmount).IsEqualTo(expected: 0.75);
        await Assert.That(report.Ahead).IsEqualTo(expected: 5);
    }

    [Test]
    public async Task ANetStandardLibrarySetsThePropertiesOfAScrollRequest() =>
        await Assert
            .That(
                ValueEdits.Edit(
                    request: new ScrollRequest(Position: 1, Number: 1, Attempt: 0),
                    position: 7,
                    number: 2,
                    attempt: 3))
            .IsEqualTo(expected: new ScrollRequest(Position: 7, Number: 2, Attempt: 3));

    [Test]
    public async Task ANetStandardLibrarySetsThePropertiesOfTheRows()
    {
        IReadOnlyList<object?> items = [new VirtualRow(Position: 2)];

        await Assert
            .That(ValueEdits.Edit(rows: VirtualRows.Empty, totalCount: 10, offset: 2, items: items))
            .IsEqualTo(expected: new VirtualRows(TotalCount: 10, Offset: 2, Items: items));
    }
}
