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
        /// <summary>Runs a process without a window, captures its output and waits for it to exit.</summary>
        /// <param name="application">The executable to run.</param>
        /// <param name="commandLine">The arguments.</param>
        /// <param name="workingDirectory">The working directory, the current one by default.</param>
        /// <param name="stdInCmdList">The lines to write to standard input, which is closed after the last one.</param>
        /// <param name="timeoutInMs">The time limit in milliseconds, 5 minutes by default.</param>
        /// <remarks>
        /// If the process stops reading its input before the end, for example because it exits, the remaining lines
        /// are dropped without an error.
        /// </remarks>
        /// <exception cref="TimeoutException">The process did not exit in time and was killed with its children.</exception>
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
                process.OutputDataReceived += (_, e) => AppendLine(outputBuilder, e.Data);
            }

            if (startInfo.RedirectStandardError)
            {
                process.ErrorDataReceived += (_, e) => AppendLine(errorBuilder, e.Data);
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

            return new ProcessResult(ToTextWithoutLastNewLine(outputBuilder), ToTextWithoutLastNewLine(errorBuilder), process.ExitCode);
        }

        private static void AppendLine(StringBuilder builder, string? line)
        {
            // A null line only marks the end of the stream
            if (line is not null)
            {
                builder.AppendLine(line);
            }
        }

        // Every line was appended with a newline, so exactly the last one is removed and trailing blank lines stay
        private static string ToTextWithoutLastNewLine(StringBuilder builder) =>
            builder.Length == 0 ? string.Empty : builder.ToString(0, builder.Length - Environment.NewLine.Length);

        private static async Task WriteStdInCommandsAsync(StreamWriter standardInput, string[] commands)
        {
            if (!standardInput.BaseStream.CanWrite)
            {
                throw new NotSupportedException("The standard input stream can't be written");
            }

            try
            {
                foreach (string cmd in commands)
                {
                    await standardInput.WriteLineAsync(cmd).ConfigureAwait(false);
                }

                // The end of the input is what tells both shells and filters that there is nothing left to do
                standardInput.Close();
            }
            catch (IOException)
            {
                // The process closed its input, usually by exiting: its output and exit code are still valid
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
