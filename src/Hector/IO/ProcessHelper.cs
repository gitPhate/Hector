using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.IO
{
    public sealed record ProcessResult(string Output, string Error, int ExitCode)
    {
        /// <summary>Keeps the <c>(output, error)</c> deconstruction working alongside the full one.</summary>
        public void Deconstruct(out string output, out string error)
        {
            output = Output;
            error = Error;
        }
    }

    public class ProcessHelper
    {
        private static readonly string[] _newLines = ["\n", "\r\n"];

        public static async Task<ProcessResult> RunAsync(string application, string? commandLine = null, string? workingDirectory = null, string[]? stdInCmdList = null, int? timeoutInMs = null)
        {
            ProcessStartInfo startInfo = new()
            {
                FileName = application,               // The executable to run
                Arguments = commandLine,               // Arguments to pass (in this case, run 'dir' command)
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,            // Required for output redirection
                CreateNoWindow = true,               // Don't create a visible window
                WorkingDirectory = workingDirectory ?? string.Empty,
            };

            return await RunGenericProcessAsync(startInfo, stdInCmdList, timeoutInMs).ConfigureAwait(false);
        }

        public static async Task<ProcessResult> RunUserInteractiveProcessAsync(string application, string commandLine, string? workingDirectory, string[]? stdInCmdList = null, int? timeoutInMs = null)
        {
            // A shell-executed process cannot have its input redirected, so commands for stdin can never be delivered
            if (stdInCmdList is { Length: > 0 })
            {
                throw new ArgumentException("Commands on standard input are not supported for a user interactive process.", nameof(stdInCmdList));
            }

            ProcessStartInfo startInfo = new()
            {
                FileName = application,
                Arguments = commandLine,
                WorkingDirectory = workingDirectory ?? string.Empty,
                UseShellExecute = true
            };

            // A user-driven terminal has no sensible time limit, so unless one is requested it is never timed out or killed
            return await RunGenericProcessAsync(startInfo, stdInCmdList, timeoutInMs ?? Timeout.Infinite).ConfigureAwait(false);
        }

        private static async Task<ProcessResult> RunGenericProcessAsync(ProcessStartInfo startInfo, string[]? stdInCmdList = null, int? timeoutInMs = null)
        {
            bool hasStdInCommands = stdInCmdList is not null && stdInCmdList.Length > 0;
            startInfo.RedirectStandardInput = hasStdInCommands;

            StringBuilder outputBuilder = new();
            StringBuilder errorBuilder = new();

            // Create and start the process
            using Process process = new();
            process.StartInfo = startInfo;

            if (startInfo.RedirectStandardOutput)
            {
                process.OutputDataReceived += process_OutputDataReceived;
            }

            if (startInfo.RedirectStandardError)
            {
                process.ErrorDataReceived += process_ErrorDataReceived;
            }

            void process_OutputDataReceived(object sender, DataReceivedEventArgs e)
            {
                if (string.IsNullOrWhiteSpace(e.Data))
                {
                    return;
                }

                outputBuilder.AppendLine(e.Data);
            }

            void process_ErrorDataReceived(object sender, DataReceivedEventArgs e)
            {
                if (string.IsNullOrWhiteSpace(e.Data))
                {
                    return;
                }

                errorBuilder.AppendLine(e.Data);
            }

            process.Start();

            // Read before writing to stdin: a child blocked on a full output pipe stops accepting input
            if (startInfo.RedirectStandardOutput)
            {
                process.BeginOutputReadLine();
            }

            if (startInfo.RedirectStandardError)
            {
                process.BeginErrorReadLine();
            }

            using CancellationTokenSource cts = new(timeoutInMs ?? 300000);
            try
            {
                if (hasStdInCommands)
                {
                    Task writeTask = WriteStdInCommandsAsync(process.StandardInput, stdInCmdList!);

                    // A blocked pipe write cannot be cancelled, so on timeout it is abandoned and fails once the process is killed.
                    // Its exception is observed here to keep it away from TaskScheduler.UnobservedTaskException
                    _ = writeTask.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);

                    await writeTask.WaitAsync(cts.Token).ConfigureAwait(false);
                }

                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // The process exited on its own right after the timeout
                }

                throw new TimeoutException($"The process timed out and was killed: {startInfo.FileName} {startInfo.Arguments}");
            }

            string errorMsg = errorBuilder.ToString();
            if (!string.IsNullOrEmpty(errorMsg)
                && _newLines.Contains(errorMsg.Substring(errorMsg.Length - 2, 2)))
            {
                errorMsg = errorMsg.Remove(errorMsg.Length - 2, 2);
            }

            return new ProcessResult(outputBuilder.ToString(), errorMsg, process.ExitCode);
        }

        private static async Task WriteStdInCommandsAsync(StreamWriter standardInput, string[] commands)
        {
            if (!standardInput.BaseStream.CanWrite)
            {
                throw new NotSupportedException("The standard input stream can't be written");
            }

            bool hasExitCmd = false;

            foreach (string cmd in commands)
            {
                await standardInput.WriteLineAsync(cmd).ConfigureAwait(false);
                hasExitCmd = cmd.ContainsIgnoreCase("exit");
            }

            if (!hasExitCmd)
            {
                await standardInput.WriteLineAsync("exit").ConfigureAwait(false);
            }
        }

        public static bool DetectRunningProcess(string processName) => Process.GetProcessesByName(processName).Any(p => p.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase));

        public static async ValueTask<bool> TryKillAllRunningProcessesByNameAsync(string processName, int? timeoutInMs = null)
        {
            bool success = true;
            Process[] processes = Process.GetProcessesByName(processName);

            foreach (Process proc in processes)
            {
                try
                {
                    if (proc.HasExited)
                    {
                        continue;
                    }

                    using CancellationTokenSource cts = new(timeoutInMs ?? 5000);
                    proc.Kill(entireProcessTree: true);
                    await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                }
                catch (InvalidOperationException)
                {
                    // The process has already exited, which is the outcome we want
                }
                catch
                {
                    success = false;
                }
            }

            return success;
        }
    }
}
