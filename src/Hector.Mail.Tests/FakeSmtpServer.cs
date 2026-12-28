using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MimeKit;

namespace Hector.Mail.Tests
{
    public record FakeSmtpMail(string[] Recipients, MimeMessage Message);

    /// <summary>
    /// An in-process SMTP server without AUTH or TLS that keeps the mails it accepts. It serves one connection at a
    /// time and rejects the content of the first <c>rejectedSends</c> mails.
    /// </summary>
    public sealed class FakeSmtpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly List<FakeSmtpMail> _mails = [];
        private readonly Task _serving;
        private int _rejectedSends;

        public FakeSmtpServer(int rejectedSends = 0)
        {
            _rejectedSends = rejectedSends;
            _listener.Start();
            _serving = ServeAsync(_stop.Token);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public FakeSmtpMail[] Mails => _mails.ToArray();

        private async Task ServeAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using TcpClient connection = await _listener.AcceptTcpClientAsync(cancellationToken);

                try
                {
                    await ServeSessionAsync(connection, cancellationToken);
                }
                catch (IOException)
                {
                    // A client that fails a send drops the connection without QUIT.
                }
            }
        }

        private async Task ServeSessionAsync(TcpClient connection, CancellationToken cancellationToken)
        {
            using NetworkStream stream = connection.GetStream();
            using StreamReader reader = new(stream, Encoding.Latin1);
            using StreamWriter writer = new(stream, Encoding.Latin1) { NewLine = "\r\n", AutoFlush = true };
            List<string> recipients = [];

            await writer.WriteLineAsync("220 localhost ESMTP");

            while (await reader.ReadLineAsync(cancellationToken) is string command)
            {
                if (command.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase))
                {
                    recipients.Add(command[(command.IndexOf('<') + 1)..command.IndexOf('>')]);
                }

                if (command.Equals("DATA", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("354 Go ahead");
                    MimeMessage message = await ReadMessageAsync(reader, cancellationToken);

                    if (_rejectedSends > 0)
                    {
                        _rejectedSends--;
                        await writer.WriteLineAsync("554 Rejected");
                        continue;
                    }

                    _mails.Add(new(recipients.ToArray(), message));
                }

                await writer.WriteLineAsync("250 OK");
            }
        }

        private static async Task<MimeMessage> ReadMessageAsync(StreamReader reader, CancellationToken cancellationToken)
        {
            StringBuilder data = new();

            while (await reader.ReadLineAsync(cancellationToken) is string line && line != ".")
            {
                data.Append(line.StartsWith('.') ? line[1..] : line).Append("\r\n");
            }

            return await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data.ToString())), cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();

            try
            {
                await _serving;
            }
            catch (OperationCanceledException)
            {
            }

            _listener.Dispose();
            _stop.Dispose();
        }
    }
}
