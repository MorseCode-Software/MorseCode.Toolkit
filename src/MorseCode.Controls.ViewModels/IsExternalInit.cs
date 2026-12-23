// The compiler needs this type for an init accessor and for a record. .NET 5 and later have it, and
// netstandard2.0 and net472 do not. The compiler finds the type by its name, thus no code names it.
//
// The signature of an init accessor names this type and the assembly that has it. A library built
// against the netstandard2.0 build names this assembly. An app on .NET 6 or later runs that library
// with a build that does not have the type. Without the forward, the accessor is not found, and the
// call throws MissingMethodException. Keep the two parts in this one file. Thus, each project that
// links it has the type or the forward.

#if !NET5_0_OR_GREATER
using JetBrains.Annotations;

// ReSharper disable once CheckNamespace - The compiler looks for this type in this namespace only.
namespace System.Runtime.CompilerServices;

[UsedImplicitly]
internal static class IsExternalInit;
#else
using System.Runtime.CompilerServices;

[assembly: TypeForwardedTo(destination: typeof(IsExternalInit))]
#endif
