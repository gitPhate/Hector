using System.Threading.Tasks;
using FluentAssertions;
using Hector.IO;

namespace Hector.Tests.IO
{
    public class ProcessHelperTests
    {
        [Fact]
        public async Task RunAsync_EchoCommand_ReturnsOutput()
        {
            (string output, string error) = await ProcessHelper.RunAsync("cmd.exe", "/c echo lol & exit");

            output.Contains("lol").Should().BeTrue();
            error.Should().BeNullOrWhiteSpace();
        }

        [Fact]
        public void DetectRunningProcess_SystemProcess_ReturnsTrue()
        {
            ProcessHelper.DetectRunningProcess("system").Should().BeTrue();
        }
    }
}
