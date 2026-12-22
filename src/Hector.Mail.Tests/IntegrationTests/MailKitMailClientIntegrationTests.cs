using Hector.Testing;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Mail.Tests.IntegrationTests
{
    [Trait(TestTraits.Category, TestTraits.Categories.Integration)]
    public class MailKitMailClientIntegrationTests(MailpitFixture fixture) : IClassFixture<MailpitFixture>, IAsyncLifetime
    {
        private static readonly string[] _to = ["to@x.it"];

        public async ValueTask InitializeAsync()
        {
            await fixture.AuthSink.ClearAsync();
            await fixture.NoAuthSink.ClearAsync();
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private static MailKitMailClient NewClient(MailpitSink sink, string sender = "options@x.it", SmtpSecurity security = SmtpSecurity.None, bool authenticate = true) =>
            new(new SMTPOptions(sink.Host, sink.SmtpMappedPort, "user@x.it", "password", sender, security, authenticate));

        [Fact]
        public async Task SendMailAsync_ModelWithSender_FromIsTheModelSender()
        {
            using MailModel model = new(false, sender: "model@x.it", subject: "subject", body: "body", footer: null, toAddressList: _to);

            await NewClient(fixture.AuthSink).SendMailAsync(model);

            MailpitMessage[] messages = await fixture.AuthSink.GetMessagesAsync();
            messages.Should().ContainSingle().Which.From.Address.Should().Be("model@x.it");
        }

        [Fact]
        public async Task SendMailAsync_ModelWithoutSender_FromIsTheOptionsSender()
        {
            using MailModel model = new(false, "subject", "body", null, _to);

            await NewClient(fixture.AuthSink).SendMailAsync(model);

            MailpitMessage[] messages = await fixture.AuthSink.GetMessagesAsync();
            messages.Should().ContainSingle().Which.From.Address.Should().Be("options@x.it");
        }

        [Fact]
        public async Task SendMailAsync_ModelAndOptionsWithoutSender_FromIsTheUsername()
        {
            using MailModel model = new(false, "subject", "body", null, _to);

            await NewClient(fixture.AuthSink, sender: "").SendMailAsync(model);

            MailpitMessage[] messages = await fixture.AuthSink.GetMessagesAsync();
            messages.Should().ContainSingle().Which.From.Address.Should().Be("user@x.it");
        }

        [Fact]
        public async Task SendMailAsync_Model_DeliversRecipientsAndSubject()
        {
            using MailModel model = new(false, "the subject", "body", null, ["to1@x.it", "to2@x.it"], ["cc@x.it"], ["bcc@x.it"]);

            await NewClient(fixture.AuthSink).SendMailAsync(model);

            MailpitMessage message = (await fixture.AuthSink.GetMessagesAsync()).Should().ContainSingle().Subject;
            message.Subject.Should().Be("the subject");
            message.To!.Select(x => x.Address).Should().BeEquivalentTo("to1@x.it", "to2@x.it");
            message.Cc!.Select(x => x.Address).Should().BeEquivalentTo("cc@x.it");
            message.Bcc!.Select(x => x.Address).Should().BeEquivalentTo("bcc@x.it");
        }

        [Fact]
        public async Task SendMailAsync_PlainTextModelWithFooter_DeliversTheBodyAndFooter()
        {
            using MailModel model = new(false, "subject", "body", "footer", _to);

            await NewClient(fixture.AuthSink).SendMailAsync(model);

            MailpitMessage message = (await fixture.AuthSink.GetMessagesAsync()).Should().ContainSingle().Subject;
            message.Text.Trim().ReplaceLineEndings("\n").Should().Be("body\nfooter");
        }

        [Fact]
        public async Task SendMailAsync_HtmlModelWithFooter_DeliversTheBodyAndFooter()
        {
            using MailModel model = new(true, "subject", "<p>body</p>", "footer", _to);

            await NewClient(fixture.AuthSink).SendMailAsync(model);

            MailpitMessage message = (await fixture.AuthSink.GetMessagesAsync()).Should().ContainSingle().Subject;
            message.HTML.Should().Contain("<p>body</p><br />footer");
        }

        [Fact]
        public async Task SendMailAsync_ModelWithAttachments_DeliversNamesAndContent()
        {
            using MailModel model = new(false, "subject", "body", null, _to);
            model.AddAttachment("bytes.txt", "from bytes"u8.ToArray());
            model.AddAttachment("stream.txt", new MemoryStream("from stream"u8.ToArray()));

            await NewClient(fixture.AuthSink).SendMailAsync(model);

            MailpitMessage message = (await fixture.AuthSink.GetMessagesAsync()).Should().ContainSingle().Subject;
            message.Attachments!.Select(x => x.FileName).Should().BeEquivalentTo("bytes.txt", "stream.txt");
            MailpitAttachment bytes = message.Attachments!.Single(x => x.FileName == "bytes.txt");
            MailpitAttachment stream = message.Attachments!.Single(x => x.FileName == "stream.txt");
            (await fixture.AuthSink.GetAttachmentAsync(message, bytes)).Should().Equal("from bytes"u8.ToArray());
            (await fixture.AuthSink.GetAttachmentAsync(message, stream)).Should().Equal("from stream"u8.ToArray());
        }

        [Theory]
        [InlineData(SmtpSecurity.SslOnConnect)]
        [InlineData(SmtpSecurity.StartTls)]
        public async Task SendMailAsync_SecurityNotOfferedByTheServer_FailsWithoutFallingBackToClearText(SmtpSecurity security)
        {
            using MailModel model = new(false, "subject", "body", null, _to);

            Func<Task> act = () => NewClient(fixture.AuthSink, security: security).SendMailAsync(model);

            await act.Should().ThrowAsync<Exception>();
            (await fixture.AuthSink.GetMessagesAsync()).Should().BeEmpty();
        }

        [Fact]
        public async Task SendMailAsync_AuthenticateFalseOnAServerWithoutAuth_DeliversTheMail()
        {
            using MailModel model = new(false, "subject", "body", null, _to);

            await NewClient(fixture.NoAuthSink, authenticate: false).SendMailAsync(model);

            (await fixture.NoAuthSink.GetMessagesAsync()).Should().ContainSingle();
        }

        [Fact]
        public async Task SendMailAsync_AuthenticateTrueOnAServerWithoutAuth_Fails()
        {
            using MailModel model = new(false, "subject", "body", null, _to);

            Func<Task> act = () => NewClient(fixture.NoAuthSink, authenticate: true).SendMailAsync(model);

            await act.Should().ThrowAsync<Exception>();
            (await fixture.NoAuthSink.GetMessagesAsync()).Should().BeEmpty();
        }

        [Fact]
        public async Task SendMailAsync_AlreadyCancelledToken_ThrowsOperationCanceledExceptionAndSendsNothing()
        {
            using MailModel model = new(false, "subject", "body", null, _to);
            using CancellationTokenSource source = new();
            await source.CancelAsync();

            Func<Task> act = () => NewClient(fixture.AuthSink).SendMailAsync(model, source.Token);

            await act.Should().ThrowAsync<OperationCanceledException>();
            (await fixture.AuthSink.GetMessagesAsync()).Should().BeEmpty();
        }
    }
}
