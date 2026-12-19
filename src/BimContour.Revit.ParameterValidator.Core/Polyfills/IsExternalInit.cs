// The C# 9 record and init accessor support type is absent from the netstandard2.0 reference
// assemblies. The compiler only needs the type to exist in the compilation; consumers never
// reference it by name.
namespace System.Runtime.CompilerServices;

internal static class IsExternalInit
{
}
