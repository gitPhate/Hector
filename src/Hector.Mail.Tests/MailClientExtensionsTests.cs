using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NSubstitute;

namespace Hector.Mail.Tests
{
    public class MailClientExtensionsTests
    {
        private static readonly string[] _to = ["a@x.it", "b@x.it"];

        private readonly IMailClient _client = Substitute.For<IMailClient>();
        private MailModel? _sent;

        public MailClientExtensionsTests()
        {
            _client.SendMailAsync(Arg.Do<MailModel>(model => _sent = model), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SendMailAsync_SubjectBodyAndRecipients_SendsAPlainTextModel()
        {
            await _client.SendMailAsync("subject", "body", _to);

            _sent.Should().BeEquivalentTo(new
            {
                ContainsHtml = false,
                Sender = (string?)null,
                Subject = "subject",
                Body = "body",
                Footer = "",
                ToAddressList = _to,
                CCAddressList = (string[]?)null,
                BCCAddressList = (string[]?)null
            });
        }

        [Fact]
        public async Task SendMailAsync_SubjectBodySenderAndRecipients_SendsAPlainTextModelWithTheSender()
        {
            await _client.SendMailAsync("subject", "body", "sender@x.it", _to);

            _sent.Should().BeEquivalentTo(new
            {
                ContainsHtml = false,
                Sender = "sender@x.it",
                Subject = "subject",
                Body = "body",
                Footer = "",
                ToAddressList = _to,
                CCAddressList = (string[]?)null,
                BCCAddressList = (string[]?)null
            });
        }

        [Fact]
        public async Task SendMailAsync_NullSender_SendsAModelWithoutSender()
        {
            await _client.SendMailAsync("subject", "body", null, _to);

            _sent!.Sender.Should().BeNull();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task SendMailAsync_AllParameters_SendsTheModelAsGiven(bool containsHtml)
        {
            await _client.SendMailAsync(containsHtml, "subject", "body", "footer", "sender@x.it", _to);

            _sent.Should().BeEquivalentTo(new
            {
                ContainsHtml = containsHtml,
                Sender = "sender@x.it",
                Subject = "subject",
                Body = "body",
                Footer = "footer",
                ToAddressList = _to,
                CCAddressList = (string[]?)null,
                BCCAddressList = (string[]?)null
            });
        }

        [Fact]
        public async Task SendMailAsync_AllParametersWithNullSender_SendsAModelWithoutSender()
        {
            await _client.SendMailAsync(false, "subject", "body", null, null, _to);

            _sent!.Sender.Should().BeNull();
        }

        [Fact]
        public async Task SendMailAsync_ShortOverload_ForwardsTheCancellationToken()
        {
            using CancellationTokenSource source = new();

            await _client.SendMailAsync("subject", "body", _to, source.Token);

            await _client.Received(1).SendMailAsync(Arg.Any<MailModel>(), source.Token);
        }

        [Fact]
        public async Task SendMailAsync_SenderOverload_ForwardsTheCancellationToken()
        {
            using CancellationTokenSource source = new();

            await _client.SendMailAsync("subject", "body", "sender@x.it", _to, source.Token);

            await _client.Received(1).SendMailAsync(Arg.Any<MailModel>(), source.Token);
        }

        [Fact]
        public async Task SendMailAsync_AllParametersOverload_ForwardsTheCancellationToken()
        {
            using CancellationTokenSource source = new();

            await _client.SendMailAsync(true, "subject", "body", "footer", "sender@x.it", _to, source.Token);

            await _client.Received(1).SendMailAsync(Arg.Any<MailModel>(), source.Token);
        }
    }
}
