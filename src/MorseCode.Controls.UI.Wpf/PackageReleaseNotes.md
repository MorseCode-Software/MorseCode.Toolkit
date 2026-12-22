0.3.0

The first release. This package holds the helpers of the MorseCode toolkit for WPF. Its first
version is 0.3.0 so that it has the same version as MorseCode.Controls.UI.Avalonia, the package for
Avalonia.

New: RunOnDispatcher, an extension method of the Stream and the Cell of SodaFlow. It listens to the
stream or the cell, and runs the handler on the Dispatcher that the caller gives. The handler runs
after the transaction, in the sequence of the transactions, so it can use a control and it can send
to a sink. An exception in the handler raises Dispatcher.UnhandledException.

The package targets net472, net8.0-windows, and net10.0-windows, and depends on SodaFlow
[6.1.0, 7.0.0-0.0).
