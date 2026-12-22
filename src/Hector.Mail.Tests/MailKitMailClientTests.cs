using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MailKit.Security;

namespace Hector.Mail.Tests
{
    public class MailKitMailClientTests
    {
        [Fact]
        public void Constructor_NullOptions_ThrowsArgumentNullException()
        {
            Action act = () => new MailKitMailClient(null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("options");
        }

        [Fact]
        public void Constructor_InvalidOptions_ThrowsTheValidationException()
        {
            Action act = () => new MailKitMailClient(new SMTPOptions());

            act.Should().Throw<ArgumentException>()
                .WithParameterName("options")
                .WithMessage("SMTP host is missing or blank.*");
        }

        [Fact]
        public async Task SendMailAsync_RejectedCredentials_ThrowsAndClosesTheConnection()
        {
            using TcpListener listener = new(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            source.CancelAfter(TimeSpan.FromSeconds(5));
            Task server = ServeRejectingCredentialsUntilClosedAsync(listener, source.Token);
            MailKitMailClient client = new(new SMTPOptions(IPAddress.Loopback.ToString(), port, "user", "password", "sender@x.it", SmtpSecurity.None));
            using MailModel model = new(false, "subject", "body", null, ["to@x.it"]);

            Func<Task> send = () => client.SendMailAsync(model, source.Token);
            Func<Task> connectionClosed = () => server;

            await send.Should().ThrowAsync<AuthenticationException>();
            await connectionClosed.Should().NotThrowAsync("the client must close the socket when authentication fails");
        }

        /// <summary>Serves one SMTP session that rejects any credentials, and returns once the client closes the connection.</summary>
        private static async Task ServeRejectingCredentialsUntilClosedAsync(TcpListener listener, CancellationToken cancellationToken)
        {
            using TcpClient connection = await listener.AcceptTcpClientAsync(cancellationToken);
            using NetworkStream stream = connection.GetStream();
            using StreamReader reader = new(stream, Encoding.ASCII);
            using StreamWriter writer = new(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };

            await writer.WriteLineAsync("220 localhost ESMTP");

            while (await reader.ReadLineAsync(cancellationToken) is string command)
            {
                string reply = command.StartsWith("EHLO", StringComparison.Ordinal)
                    ? "250-localhost\r\n250 AUTH PLAIN"
                    : "535 Authentication failed";
                await writer.WriteLineAsync(reply);
            }
        }
    }
}
