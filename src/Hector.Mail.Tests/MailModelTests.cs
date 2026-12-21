using System;
using System.IO;
using FluentAssertions;

namespace Hector.Mail.Tests
{
    public class MailModelTests
    {
        private static readonly string[] _to = ["to@x.it"];

        [Fact]
        public void Body_Initial_ReturnsInitialValue()
        {
            using MailModel model = new(false, "subject", "body", "footer", _to);

            model.Body.Should().Be("body");
        }

        [Fact]
        public void Body_AfterAppendToBodyBuilder_ReflectsAppend()
        {
            using MailModel model = new(false, "subject", "body", "footer", _to);

            model.BodyBuilder.Append(" more");

            model.Body.Should().Be("body more");
        }

        [Fact]
        public void Footer_Initial_ReturnsInitialValue()
        {
            using MailModel model = new(false, "subject", "body", "footer", _to);

            model.Footer.Should().Be("footer");
        }

        [Fact]
        public void Footer_AfterAppendToFooterBuilder_ReflectsAppend()
        {
            using MailModel model = new(false, "subject", "body", "footer", _to);

            model.FooterBuilder.Append(" more");

            model.Footer.Should().Be("footer more");
        }

        [Fact]
        public void Footer_NullFooter_IsEmpty()
        {
            using MailModel model = new(false, "subject", "body", null, _to);

            model.Footer.Should().BeEmpty();
        }

        [Fact]
        public void Constructor_NullToAddressList_ThrowsArgumentNullException()
        {
            Action act = () => new MailModel(false, "subject", "body", null, null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("toAddressList");
        }

        [Fact]
        public void Constructor_NullToAddressListWithSender_ThrowsArgumentNullException()
        {
            Action act = () => new MailModel(false, sender: "sender@x.it", subject: "subject", "body", null, null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("toAddressList");
        }

        [Fact]
        public void Constructor_EmptyToAddressList_ThrowsArgumentException()
        {
            Action act = () => new MailModel(false, "subject", "body", null, []);

            act.Should().Throw<ArgumentException>()
                .WithParameterName("toAddressList")
                .WithMessage("At least one recipient is required.*");
        }

        [Fact]
        public void Constructor_EmptyToAddressListWithSender_ThrowsArgumentException()
        {
            Action act = () => new MailModel(false, sender: "sender@x.it", subject: "subject", "body", null, []);

            act.Should().Throw<ArgumentException>()
                .WithParameterName("toAddressList")
                .WithMessage("At least one recipient is required.*");
        }

        [Fact]
        public void Dispose_AttachmentFromStream_ClosesTheStream()
        {
            MemoryStream stream = new([1, 2, 3]);
            MailModel model = new(false, "subject", "body", null, _to);
            model.AddAttachment("a.bin", stream);

            model.Dispose();

            stream.CanRead.Should().BeFalse();
        }

        [Fact]
        public void Dispose_AttachmentFromBytes_ClosesTheStream()
        {
            MailModel model = new(false, "subject", "body", null, _to);
            model.AddAttachment("a.bin", [1, 2, 3]);
            Stream stream = model.Attachments[0].ContentStream;

            model.Dispose();

            stream.CanRead.Should().BeFalse();
        }
    }
}
