using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class IOExtensionMethodsTests
    {
        [Theory]
        [InlineData("my", "folder")]

        public void CombinePaths_Segments_JoinsWithSeparator(string path1, string path2)
        {
            @"C:\".CombinePaths(path1, path2).Should().Be(@"C:\my\folder");
        }

        [Fact]
        public void IsUncPath_UncAndLocalPaths_ReturnsExpected()
        {
            @"\\MYSERVER\my\folder".IsUncPath().Should().BeTrue();
            @"C:\my\folder".IsUncPath().Should().BeFalse();
        }

        [Fact]
        public void IsAbsolutePath_RootedAndRelativePaths_ReturnsExpected()
        {
            @"C:\my\folder".IsAbsolutePath().Should().BeTrue();
            @"..\my\folder".IsAbsolutePath().Should().BeFalse();
        }
    }
}
