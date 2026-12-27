0.1.1

Fixed: a list with a panel that estimates its place, such as the VirtualizingStackPanel of Avalonia,
keeps its place when rows of different heights come in place of placeholders. The layouts did not
end after some scrolls and some requests. MorseCode.Controls.UI.Avalonia has the fix from 0.3.3. The
package still has no public API.

0.1.0

The first release. This package holds the code that the UI packages of the MorseCode toolkit share.
It has no public API. MorseCode.Controls.UI.Avalonia depends on it from 0.3.2, and
MorseCode.Controls.UI.Wpf from 0.5.0. Don't reference it directly.

The package targets net472, net6.0, net8.0, and netstandard2.0, and depends on
MorseCode.Controls.ViewModels [0.3.0, 0.4.0-0.0).
