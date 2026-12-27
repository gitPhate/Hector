using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.IO;

namespace Hector.Tests.IO
{
    public class ProcessHelperTests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "Hector.Tests", Guid.NewGuid().ToString("N"));

        public ProcessHelperTests() => Directory.CreateDirectory(_tempDir);

        public void Dispose() => Directory.Delete(_tempDir, recursive: true);

        [Fact]
        public async Task RunUserInteractiveProcessAsync_StdInCommands_ThrowsArgumentException()
        {
            Func<Task> act = () => ProcessHelper.RunUserInteractiveProcessAsync("cmd.exe", "/c exit", _tempDir, stdInCmdList: new[] { "exit" });

            (await act.Should().ThrowAsync<ArgumentException>()).WithParameterName("stdInCmdList");
        }

        [Fact]
        public async Task RunAsync_EchoCommand_ReturnsOutputAndNoError()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/c echo lol");

            result.Output.Should().Be("lol");
            result.Error.Should().BeEmpty();
        }

        [Fact]
        public async Task RunAsync_WritesToStandardError_ReturnsErrorWithoutTrailingNewLine()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/c echo oops>&2");

            result.Output.Should().BeEmpty();
            result.Error.Should().Be("oops");
        }

        [Fact]
        public async Task RunAsync_BlankLinesOnStandardOutput_KeepsThem()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/c \"echo.& echo a& echo.& echo.   & echo b\"");

            result.Output.Should().Be(Lines("", "a", "", "   ", "b"));
        }

        [Fact]
        public async Task RunAsync_BlankLinesOnStandardError_KeepsThem()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/c \"(echo.& echo a& echo.& echo.   & echo b)>&2\"");

            result.Error.Should().Be(Lines("", "a", "", "   ", "b"));
        }

        [Fact]
        public async Task RunAsync_TrailingBlankLinesOnStandardOutput_KeepsThem()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/c \"echo a& echo.& echo.\"");

            result.Output.Should().Be(Lines("a", "", ""));
        }

        [Fact]
        public async Task RunAsync_TrailingBlankLinesOnStandardError_KeepsThem()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/c \"(echo a& echo.& echo.)>&2\"");

            result.Error.Should().Be(Lines("a", "", ""));
        }

        [Fact]
        public async Task RunAsync_WorkingDirectory_RunsInThatDirectory()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/c cd", workingDirectory: _tempDir);

            result.Output.Trim().Should().Be(_tempDir);
        }

        [Fact]
        public async Task RunAsync_StdInCommands_AreExecutedByTheProcess()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", stdInCmdList: ["echo from-stdin"]);

            result.Output.Should().Contain("from-stdin");
        }

        [Fact]
        public async Task RunAsync_StdInCommandsWithoutExit_StillTerminates()
        {
            Func<Task> act = () => ProcessHelper.RunAsync("cmd.exe", stdInCmdList: ["echo done"], timeoutInMs: 10_000);

            await act.Should().NotThrowAsync();
        }

        [Fact]
        public async Task RunAsync_ProcessExceedsTimeout_ThrowsTimeoutExceptionAndKillsTheProcess()
        {
            string name = CopyPingAs();
            Func<Task> act = () => ProcessHelper.RunAsync(Path.Combine(_tempDir, name + ".exe"), "-n 60 127.0.0.1", timeoutInMs: 300);

            await act.Should().ThrowAsync<TimeoutException>();

            ProcessHelper.DetectRunningProcess(name).Should().BeFalse();
        }

        [Fact]
        public async Task RunAsync_ProcessReadingStdInToTheEnd_ReceivesOnlyTheCommands()
        {
            ProcessResult result = await ProcessHelper.RunAsync("sort.exe", stdInCmdList: ["b", "a"], timeoutInMs: 10_000);

            result.Output.Should().Be(Lines("a", "b"));
        }

        [Fact]
        public async Task RunAsync_LastStdInCommandContainingExit_StillTerminates()
        {
            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/q", stdInCmdList: ["echo exit code ok"], timeoutInMs: 10_000);

            result.Output.Should().Contain("exit code ok");
        }

        [Fact]
        public async Task RunAsync_StdInCommandsWithLargeOutput_DoesNotDeadlock()
        {
            // Both the input and the output are far larger than a pipe buffer
            string[] commands = Enumerable.Range(0, 2000).Select(i => $"echo {i} {new string('x', 200)}").ToArray();

            ProcessResult result = await Task
                .Run(() => ProcessHelper.RunAsync("cmd.exe", "/q", stdInCmdList: commands, timeoutInMs: 10_000))
                .WaitAsync(TimeSpan.FromSeconds(20));

            result.Output.Should().Contain("1999 xxx");
        }

        [Fact]
        public async Task RunAsync_ProcessNotReadingStdIn_ThrowsTimeoutExceptionAndKillsTheProcess()
        {
            string name = CopyPingAs();
            string[] commands = Enumerable.Repeat(new string('x', 1000), 1000).ToArray();

            Func<Task> act = () => Task
                .Run(() => ProcessHelper.RunAsync(Path.Combine(_tempDir, name + ".exe"), "-n 60 127.0.0.1", stdInCmdList: commands, timeoutInMs: 300))
                .WaitAsync(TimeSpan.FromSeconds(20));

            (await act.Should().ThrowAsync<TimeoutException>()).WithMessage("The process timed out and was killed*");
            ProcessHelper.DetectRunningProcess(name).Should().BeFalse();
        }

        [Fact]
        public async Task RunAsync_ProcessExitsBeforeReadingAllStdIn_ReturnsOutputAndExitCode()
        {
            // Far larger than a pipe buffer, so the process is gone before everything is written
            string[] commands = Enumerable.Repeat(new string('x', 1000), 1000).ToArray();

            ProcessResult result = await ProcessHelper.RunAsync("cmd.exe", "/c \"echo hi& exit 3\"", stdInCmdList: commands, timeoutInMs: 10_000);

            result.Output.Should().Be("hi");
            result.ExitCode.Should().Be(3);
        }

        [Fact]
        public async Task RunAsync_ProcessExits_ReturnsExitCode()
        {
            ProcessResult success = await ProcessHelper.RunAsync("cmd.exe", "/c exit 0");
            ProcessResult failure = await ProcessHelper.RunAsync("cmd.exe", "/c exit 3");

            success.ExitCode.Should().Be(0);
            failure.ExitCode.Should().Be(3);
        }

        [Fact]
        public async Task RunAsync_Result_CanBeDeconstructedAsOutputAndError()
        {
            (string output, string error) = await ProcessHelper.RunAsync("cmd.exe", "/c echo lol");

            output.Should().Contain("lol");
            error.Should().BeEmpty();
        }

        [Fact]
        public async Task RunAsync_UnknownApplication_ThrowsWin32Exception()
        {
            Func<Task> act = () => ProcessHelper.RunAsync("hector-does-not-exist.exe");

            await act.Should().ThrowAsync<Win32Exception>();
        }

        [Fact]
        public void DetectRunningProcess_CurrentProcess_ReturnsTrueIgnoringCase()
        {
            string name = Process.GetCurrentProcess().ProcessName;

            ProcessHelper.DetectRunningProcess(name).Should().BeTrue();
            ProcessHelper.DetectRunningProcess(name.ToUpperInvariant()).Should().BeTrue();
        }

        [Fact]
        public void DetectRunningProcess_UnknownProcess_ReturnsFalse()
        {
            ProcessHelper.DetectRunningProcess("hector-" + Guid.NewGuid().ToString("N")).Should().BeFalse();
        }

        [Fact]
        public async Task TryKillAllRunningProcessesByNameAsync_NoMatchingProcess_ReturnsTrue()
        {
            bool result = await ProcessHelper.TryKillAllRunningProcessesByNameAsync("hector-" + Guid.NewGuid().ToString("N"));

            result.Should().BeTrue();
        }

        [Fact]
        public async Task TryKillAllRunningProcessesByNameAsync_RunningProcess_KillsItAndReturnsTrue()
        {
            string name = CopyPingAs();
            using Process process = Process.Start(new ProcessStartInfo(Path.Combine(_tempDir, name + ".exe"), "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;

            bool result = await ProcessHelper.TryKillAllRunningProcessesByNameAsync(name);

            result.Should().BeTrue();
            process.WaitForExit(5_000).Should().BeTrue();
        }

        [Fact]
        public async Task TryKillAllRunningProcessesByNameAsync_ProcessTree_KillsChildrenToo()
        {
            string name = CopyPingAs();
            string exe = Path.Combine(_tempDir, name + ".exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(_tempDir, name + "-parent.exe"));
            using Process parent = Process.Start(new ProcessStartInfo(Path.Combine(_tempDir, name + "-parent.exe"), $"/c \"{exe}\" -n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
            await WaitUntilAsync(() => ProcessHelper.DetectRunningProcess(name));

            bool result = await ProcessHelper.TryKillAllRunningProcessesByNameAsync(name + "-parent");

            result.Should().BeTrue();
            await WaitUntilAsync(() => !ProcessHelper.DetectRunningProcess(name));
            ProcessHelper.DetectRunningProcess(name).Should().BeFalse();
        }

        private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines);

        private string CopyPingAs()
        {
            string name = "hector-" + Guid.NewGuid().ToString("N");
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), Path.Combine(_tempDir, name + ".exe"));
            return name;
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            for (int i = 0; i < 50 && !condition(); i++)
            {
                await Task.Delay(100);
            }
        }
    }
}
