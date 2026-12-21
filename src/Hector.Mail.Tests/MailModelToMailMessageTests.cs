using System;
using System.IO;
using System.Linq;
using System.Net.Mail;
using FluentAssertions;

namespace Hector.Mail.Tests
{
    public class MailModelToMailMessageTests
    {
        private static readonly string[] _to = ["to@x.it"];

        private static string ReadContent(Attachment attachment)
        {
            attachment.ContentStream.Position = 0;
            using StreamReader reader = new(attachment.ContentStream, leaveOpen: true);
            return reader.ReadToEnd();
        }

        [Fact]
        public void ToMailMessage_ModelWithSender_FromIsTheModelSender()
        {
            using MailModel model = new(false, sender: "model@x.it", subject: "subject", "body", null, _to);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.From!.Address.Should().Be("model@x.it");
        }

        [Fact]
        public void ToMailMessage_ModelWithoutSender_FromIsTheArgument()
        {
            using MailModel model = new(false, "subject", "body", null, _to);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.From!.Address.Should().Be("argument@x.it");
        }

        [Fact]
        public void ToMailMessage_Always_CopiesSubject()
        {
            using MailModel model = new(false, "the subject", "body", null, _to);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.Subject.Should().Be("the subject");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ToMailMessage_Always_CopiesContainsHtml(bool containsHtml)
        {
            using MailModel model = new(containsHtml, "subject", "body", null, _to);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.IsBodyHtml.Should().Be(containsHtml);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void ToMailMessage_NoFooter_BodyIsExactlyTheBody(string? footer)
        {
            using MailModel model = new(false, "subject", "body", footer, _to);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.Body.Should().Be("body");
        }

        [Fact]
        public void ToMailMessage_NoFooterHtml_BodyIsExactlyTheBody()
        {
            using MailModel model = new(true, "subject", "<p>body</p>", null, _to);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.Body.Should().Be("<p>body</p>");
        }

        [Fact]
        public void ToMailMessage_FooterPlainText_SeparatesWithNewLine()
        {
            using MailModel model = new(false, "subject", "body", "footer", _to);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.Body.Should().Be("body" + Environment.NewLine + "footer");
        }

        [Fact]
        public void ToMailMessage_FooterHtml_SeparatesWithBr()
        {
            using MailModel model = new(true, "subject", "<p>body</p>", "footer", _to);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.Body.Should().Be("<p>body</p><br />footer");
        }

        [Fact]
        public void ToMailMessage_SeveralToAddresses_AddsAllOfThem()
        {
            using MailModel model = new(false, "subject", "body", null, ["a@x.it", "b@x.it"]);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.To.Select(x => x.Address).Should().Equal("a@x.it", "b@x.it");
        }

        [Fact]
        public void ToMailMessage_QuotedDisplayNameWithComma_KeepsSingleRecipient()
        {
            using MailModel model = new(false, "subject", "body", null, ["\"Rossi, Mario\" <m@x.it>"]);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.To.Should().ContainSingle();
            message.To[0].DisplayName.Should().Be("Rossi, Mario");
            message.To[0].Address.Should().Be("m@x.it");
        }

        [Fact]
        public void ToMailMessage_NullCcAndBcc_HasNoCcAndBcc()
        {
            using MailModel model = new(false, "subject", "body", null, _to, null, null);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.CC.Should().BeEmpty();
            message.Bcc.Should().BeEmpty();
        }

        [Fact]
        public void ToMailMessage_EmptyCcAndBcc_HasNoCcAndBcc()
        {
            using MailModel model = new(false, "subject", "body", null, _to, [], []);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.CC.Should().BeEmpty();
            message.Bcc.Should().BeEmpty();
        }

        [Fact]
        public void ToMailMessage_CcAndBcc_AddsAllOfThem()
        {
            using MailModel model = new(false, "subject", "body", null, _to, ["c1@x.it", "c2@x.it"], ["b1@x.it", "b2@x.it"]);

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.CC.Select(x => x.Address).Should().Equal("c1@x.it", "c2@x.it");
            message.Bcc.Select(x => x.Address).Should().Equal("b1@x.it", "b2@x.it");
        }

        [Fact]
        public void ToMailMessage_AttachmentsFromBothOverloads_ArePresentWithNameAndContent()
        {
            using MailModel model = new(false, "subject", "body", null, _to);
            model.AddAttachment("bytes.txt", "from bytes"u8.ToArray());
            model.AddAttachment("stream.txt", new MemoryStream("from stream"u8.ToArray()));

            using MailMessage message = model.ToMailMessage("argument@x.it");

            message.Attachments.Select(x => x.Name).Should().Equal("bytes.txt", "stream.txt");
            ReadContent(message.Attachments[0]).Should().Be("from bytes");
            ReadContent(message.Attachments[1]).Should().Be("from stream");
        }

        [Fact]
        public void ToMailMessage_SecondCallWithAttachments_ThrowsInvalidOperationException()
        {
            using MailModel model = new(false, "subject", "body", null, _to);
            model.AddAttachment("a.txt", "content"u8.ToArray());
            using MailMessage first = model.ToMailMessage("argument@x.it");

            Action act = () => model.ToMailMessage("argument@x.it");

            act.Should().Throw<InvalidOperationException>().WithMessage("*already been sent*");
        }

        [Fact]
        public void ToMailMessage_SecondCallWithoutAttachments_Succeeds()
        {
            using MailModel model = new(false, "subject", "body", null, _to);
            using MailMessage first = model.ToMailMessage("argument@x.it");

            Action act = () => model.ToMailMessage("argument@x.it").Dispose();

            act.Should().NotThrow();
        }
    }
}
