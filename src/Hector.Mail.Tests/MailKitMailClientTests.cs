using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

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
                .WithMessage("SMTP Host is missing or blank.*");
        }

        private static readonly string[] _to = ["to@x.it"];

        private static MailKitMailClient NewClient(int port) =>
            new(new SMTPOptions(IPAddress.Loopback.ToString(), port, "", "", "options@x.it", SmtpSecurity.None, Authenticate: false));

        private static byte[] Decode(MimeEntity attachment)
        {
            using MemoryStream content = new();
            ((MimePart)attachment).Content!.DecodeTo(content);
            return content.ToArray();
        }

        [Fact]
        public async Task SendMailAsync_AfterARejectedSend_SendsTheSameModelWithItsAttachments()
        {
            await using FakeSmtpServer server = new(rejectedSends: 1);
            MailKitMailClient client = NewClient(server.Port);
            MailModel model = new(false, "subject", "body", null, _to);
            using (MemoryStream stream = new([4, 5, 6]))
            {
                model.AddAttachment("bytes.bin", [1, 2, 3]);
                await model.AddAttachmentAsync("stream.bin", stream);
            }

            Func<Task> rejected = () => client.SendMailAsync(model, TestContext.Current.CancellationToken);
            await rejected.Should().ThrowAsync<SmtpCommandException>();
            await client.SendMailAsync(model, TestContext.Current.CancellationToken);

            MimeEntity[] attachments = server.Mails.Should().ContainSingle().Which.Message.Attachments.ToArray();
            attachments.Should().HaveCount(2);
            Decode(attachments[0]).Should().Equal(1, 2, 3);
            Decode(attachments[1]).Should().Equal(4, 5, 6);
        }

        [Fact]
        public async Task SendMailAsync_SameModelTwice_SendsItBothTimesWithDifferentMessageIds()
        {
            await using FakeSmtpServer server = new();
            MailKitMailClient client = NewClient(server.Port);
            MailModel model = new(false, "subject", "body", null, _to);
            model.AddAttachment("a.bin", [1, 2, 3]);

            await client.SendMailAsync(model, TestContext.Current.CancellationToken);
            await client.SendMailAsync(model, TestContext.Current.CancellationToken);

            MimeMessage[] messages = server.Mails.Select(x => x.Message).ToArray();
            messages.Should().HaveCount(2);
            messages.Should().AllSatisfy(x =>
            {
                x.Headers[HeaderId.MessageId].Should().NotBeNullOrEmpty();
                Decode(x.Attachments.Single()).Should().Equal(1, 2, 3);
            });
            messages[0].MessageId.Should().NotBe(messages[1].MessageId);
        }

        [Theory]
        [InlineData("report.pdf", "application/pdf")]
        [InlineData("città è.pdf", "application/pdf")]
        [InlineData("data.csv", "text/csv")]
        public async Task SendMailAsync_Attachment_HasTheMimeTypeOfTheExtensionAndTheFileName(string name, string mimeType)
        {
            await using FakeSmtpServer server = new();
            MailModel model = new(false, "subject", "body", null, _to);
            model.AddAttachment(name, [1, 2, 3]);

            await NewClient(server.Port).SendMailAsync(model, TestContext.Current.CancellationToken);

            MimeEntity attachment = server.Mails.Should().ContainSingle().Which.Message.Attachments.Single();
            attachment.ContentType.MimeType.Should().Be(mimeType);
            attachment.ContentDisposition!.FileName.Should().Be(name);
        }

        [Fact]
        public async Task SendMailAsync_TextAttachment_DeliversTheContentWithCrLfLineEndings()
        {
            await using FakeSmtpServer server = new();
            MailModel model = new(false, "subject", "body", null, _to);
            model.AddAttachment("a.txt", "line1\nline2"u8.ToArray());

            await NewClient(server.Port).SendMailAsync(model, TestContext.Current.CancellationToken);

            MimeEntity attachment = server.Mails.Should().ContainSingle().Which.Message.Attachments.Single();
            Decode(attachment).Should().Equal("line1\r\nline2"u8.ToArray());
        }

        [Fact]
        public async Task SendMailAsync_Addresses_SetsTheHeadersAndTheEnvelope()
        {
            await using FakeSmtpServer server = new();
            MailModel model = new(false, "subject", "body", null, ["\"Rossi, Mario\" <m@x.it>"], ["c1@x.it", "c2@x.it"], ["b@x.it"]);

            await NewClient(server.Port).SendMailAsync(model, TestContext.Current.CancellationToken);

            FakeSmtpMail mail = server.Mails.Should().ContainSingle().Subject;
            MailboxAddress to = mail.Message.To.Mailboxes.Should().ContainSingle().Subject;
            to.Name.Should().Be("Rossi, Mario");
            to.Address.Should().Be("m@x.it");
            mail.Message.From.Mailboxes.Select(x => x.Address).Should().Equal("options@x.it");
            mail.Message.Cc.Mailboxes.Select(x => x.Address).Should().Equal("c1@x.it", "c2@x.it");
            mail.Message.Bcc.Count.Should().Be(0);
            mail.Recipients.Should().BeEquivalentTo("m@x.it", "c1@x.it", "c2@x.it", "b@x.it");
        }

        [Theory]
        [InlineData(null, "options@x.it")]
        [InlineData("", "options@x.it")]
        [InlineData("   ", "options@x.it")]
        [InlineData("model@x.it", "model@x.it")]
        public async Task SendMailAsync_Sender_IsTheModelOneUnlessBlank(string? sender, string expected)
        {
            await using FakeSmtpServer server = new();
            MailModel model = new(false, sender, "subject", "body", null, toAddressList: _to);

            await NewClient(server.Port).SendMailAsync(model, TestContext.Current.CancellationToken);

            server.Mails.Should().ContainSingle().Which.Message.From.Mailboxes.Select(x => x.Address).Should().Equal(expected);
        }

        [Theory]
        [InlineData(false, "plain", "body")]
        [InlineData(true, "html", "<p>body</p>")]
        public async Task SendMailAsync_Body_IsSentAsPlainTextOrHtml(bool containsHtml, string subtype, string body)
        {
            await using FakeSmtpServer server = new();
            MailModel model = new(containsHtml, "subject", body, null, _to);

            await NewClient(server.Port).SendMailAsync(model, TestContext.Current.CancellationToken);

            TextPart part = server.Mails.Should().ContainSingle().Which.Message.Body.Should().BeOfType<TextPart>().Subject;
            part.ContentType.MediaSubtype.Should().Be(subtype);
            part.Text.TrimEnd().Should().Be(body);
        }

        [Theory]
        [InlineData("not-an-address", "a.txt", typeof(FormatException))]
        [InlineData("to@x.it", "", typeof(ArgumentException))]
        public async Task SendMailAsync_InvalidModel_FailsWithoutConnecting(string to, string attachmentName, Type exceptionType)
        {
            using TcpListener listener = new(IPAddress.Loopback, 0);
            listener.Start();
            MailKitMailClient client = NewClient(((IPEndPoint)listener.LocalEndpoint).Port);
            MailModel model = new(false, "subject", "body", null, [to]);
            model.AddAttachment(attachmentName, [1]);

            Func<Task> act = () => client.SendMailAsync(model, TestContext.Current.CancellationToken);

            (await act.Should().ThrowAsync<Exception>()).Which.Should().BeAssignableTo(exceptionType);
            listener.Pending().Should().BeFalse();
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
            MailModel model = new(false, "subject", "body", null, ["to@x.it"]);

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
