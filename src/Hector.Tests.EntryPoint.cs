// Microsoft.NET.Test.Sdk generates the entry point only for .NET Core, but the net48 test build is an Exe
// (see Hector.Tests.props), so it needs one. The xunit VSTest adapter loads the assembly and never calls Main.
internal static class TestEntryPoint
{
    private static void Main()
    {
    }
}
