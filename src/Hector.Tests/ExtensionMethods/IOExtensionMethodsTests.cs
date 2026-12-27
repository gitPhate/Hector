using System;
using System.IO;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class IOExtensionMethodsTests
    {
        [Fact]
        public void CombinePaths_Segments_JoinsWithSeparator()
        {
            "root".CombinePaths("my", "folder").Should().Be(Path.Combine("root", "my", "folder"));
        }

        [Fact]
        public void CombinePaths_BlankSegments_AreIgnored()
        {
            "root".CombinePaths("", "  ", "folder").Should().Be(Path.Combine("root", "folder"));
        }

        [Fact]
        public void CombinePaths_NoOtherSegments_ReturnsBasePath()
        {
            "root".CombinePaths().Should().Be("root");
            "root".CombinePaths(null!).Should().Be("root");
        }

        [Theory]
        [InlineData(@"\\MYSERVER\my\folder", true)]
        [InlineData(@"C:\my\folder", false)]
        [InlineData("relative", false)]
        [InlineData("", false)]
        public void IsUncPath_Path_ReturnsExpected(string path, bool expected)
        {
            path.IsUncPath().Should().Be(expected);
        }

        [Fact]
        public void IsUncPath_Null_ThrowsArgumentNullException()
        {
            Action act = () => ((string)null!).IsUncPath();

            act.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void HasNetworkDrive_LocalDrive_ReturnsFalse()
        {
            Path.GetPathRoot(Path.GetTempPath())!.HasNetworkDrive().Should().BeFalse();
        }

        [Theory]
        [InlineData(@"\\server\share\x")]
        [InlineData(@"folder\file.txt")]
        [InlineData(@"\folder\file.txt")]
        [InlineData("a")]
        [InlineData("")]
        public void HasNetworkDrive_PathWithoutDrive_ReturnsFalse(string path)
        {
            path.HasNetworkDrive().Should().BeFalse();
        }

        [Fact]
        public void HasNetworkDrive_Null_ThrowsArgumentNullException()
        {
            Action act = () => ((string)null!).HasNetworkDrive();

            act.Should().Throw<ArgumentNullException>();
        }

        [Theory]
        [InlineData(@"\\server\share\x", true)]
        [InlineData(@"folder\file.txt", false)]
        [InlineData("", false)]
        public void IsNetworkPath_Path_ReturnsExpected(string path, bool expected)
        {
            path.IsNetworkPath().Should().Be(expected);
        }

        [Fact]
        public void IsNetworkPath_LocalDrive_ReturnsFalse()
        {
            Path.GetPathRoot(Path.GetTempPath())!.IsNetworkPath().Should().BeFalse();
        }

        [Fact]
        public void IsNetworkPath_Null_ThrowsArgumentNullException()
        {
            Action act = () => ((string)null!).IsNetworkPath();

            act.Should().Throw<ArgumentNullException>();
        }

        [Theory]
        [InlineData(@"C:\my\folder", true)]
        [InlineData(@"C:\", true)]
        [InlineData(@"\\server\share", true)]
        [InlineData(@"\\server\share\folder", true)]
        [InlineData(@"..\my\folder", false)]
        [InlineData(@"my\folder", false)]
        [InlineData("C:", false)]
        [InlineData(@"\", false)]
        [InlineData(@"\\server", false)]
        [InlineData(@"\\server\", false)]
        [InlineData("", false)]
        [InlineData("   ", false)]
        [InlineData(null, false)]
        public void IsAbsolutePath_Path_ReturnsExpected(string? path, bool expected)
        {
            path!.IsAbsolutePath().Should().Be(expected);
        }
    }
}
