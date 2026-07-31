// .NET Framework's BCL doesn't ship System.Runtime.CompilerServices.IsExternalInit
// (it was added alongside .NET 5's corelib), but the C# 9+ compiler still requires
// that exact type to exist somewhere in order to allow `init` accessors — it
// doesn't care which assembly declares it. Declaring this empty marker type
// ourselves is the standard, well-known workaround for using `init` while
// targeting net48. Only needed for compilation; it has no runtime behavior.

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
