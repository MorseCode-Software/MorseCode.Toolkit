using MorseCode.Controls.UI.Wpf.Tests;
using TUnit.Core;
using TUnit.Core.Interfaces;

[assembly: ParallelLimiter<WpfTestLimit>]

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     The number of tests that run at the same time. Each test has a dispatcher of its own, and the
///     dispatchers of one process share locks. With no limit, the tests take two times as long.
/// </summary>
// ReSharper disable once InheritdocConsiderUsage - The summary of IParallelLimit does not say why there is a limit.
internal sealed record WpfTestLimit : IParallelLimit
{
    /// <inheritdoc />
    public int Limit => 4;
}
