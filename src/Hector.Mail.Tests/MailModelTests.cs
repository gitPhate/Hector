using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Mail.Tests
{
    public class MailModelTests
    {
        private static readonly string[] _to = ["to@x.it"];

        [Fact]
        public void Body_Initial_ReturnsInitialValue()
        {
            MailModel model = new(false, "subject", "body", "footer", _to);

            model.Body.Should().Be("body");
        }

        [Fact]
        public void Body_AfterAppendToBodyBuilder_ReflectsAppend()
        {
            MailModel model = new(false, "subject", "body", "footer", _to);

            model.BodyBuilder.Append(" more");

            model.Body.Should().Be("body more");
        }

        [Fact]
        public void Footer_Initial_ReturnsInitialValue()
        {
            MailModel model = new(false, "subject", "body", "footer", _to);

            model.Footer.Should().Be("footer");
        }

        [Fact]
        public void Footer_AfterAppendToFooterBuilder_ReflectsAppend()
        {
            MailModel model = new(false, "subject", "body", "footer", _to);

            model.FooterBuilder.Append(" more");

            model.Footer.Should().Be("footer more");
        }

        [Fact]
        public void Footer_NullFooter_IsEmpty()
        {
            MailModel model = new(false, "subject", "body", null, _to);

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
        public void Type_IsNotDisposable()
        {
            typeof(MailModel).Should().NotImplement<IDisposable>();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void ComposedBody_NoFooter_IsExactlyTheBody(string? footer)
        {
            MailModel model = new(false, "subject", "body", footer, _to);

            model.ComposedBody.Should().Be("body");
        }

        [Fact]
        public void ComposedBody_FooterPlainText_SeparatesWithNewLine()
        {
            MailModel model = new(false, "subject", "body", "footer", _to);

            model.ComposedBody.Should().Be("body" + Environment.NewLine + "footer");
        }

        [Fact]
        public void ComposedBody_FooterHtml_SeparatesWithBr()
        {
            MailModel model = new(true, "subject", "<p>body</p>", "footer", _to);

            model.ComposedBody.Should().Be("<p>body</p><br />footer");
        }

        [Fact]
        public void AddAttachment_FromBytes_ExposesNameAndContent()
        {
            MailModel model = new(false, "subject", "body", null, _to);

            model.AddAttachment("a.bin", [1, 2, 3]);

            model.Attachments.Should().ContainSingle().Which.Should().BeEquivalentTo(new MailAttachment("a.bin", [1, 2, 3]));
        }

        [Fact]
        public async Task AddAttachmentAsync_Stream_ReadsTheContentAndLeavesItOpen()
        {
            MailModel model = new(false, "subject", "body", null, _to);
            using MemoryStream stream = new([1, 2, 3]);

            await model.AddAttachmentAsync("a.bin", stream);

            stream.CanRead.Should().BeTrue();
            model.Attachments.Should().ContainSingle().Which.Content.Should().Equal(1, 2, 3);
        }

        [Fact]
        public async Task AddAttachmentAsync_Stream_ReadsFromTheCurrentPosition()
        {
            MailModel model = new(false, "subject", "body", null, _to);
            using MemoryStream stream = new([1, 2, 3]) { Position = 1 };

            await model.AddAttachmentAsync("a.bin", stream);

            model.Attachments.Should().ContainSingle().Which.Content.Should().Equal(2, 3);
        }

        [Fact]
        public async Task AddAttachmentAsync_NonSeekableStream_ReadsTheContent()
        {
            MailModel model = new(false, "subject", "body", null, _to);
            using MemoryStream compressed = new();
            using (GZipStream zip = new(compressed, CompressionMode.Compress, leaveOpen: true))
            {
                zip.Write([1, 2, 3]);
            }

            compressed.Position = 0;
            using GZipStream stream = new(compressed, CompressionMode.Decompress);

            await model.AddAttachmentAsync("a.bin", stream);

            model.Attachments.Should().ContainSingle().Which.Content.Should().Equal(1, 2, 3);
        }
    }
}
