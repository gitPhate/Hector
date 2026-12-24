using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Mail
{
    /// <summary>A file attached to a <see cref="MailModel"/>.</summary>
    public record MailAttachment(string Name, byte[] Content);

    public class MailModel
    {
        private readonly List<MailAttachment> _attachments;

        public bool ContainsHtml { get; }

        public string Subject { get; }

        public StringBuilder BodyBuilder = new();
        public StringBuilder FooterBuilder = new();

        public string? Sender { get; }
        public string[] ToAddressList { get; }
        public string[]? CCAddressList { get; }
        public string[]? BCCAddressList { get; }

        public string Body => BodyBuilder.ToString();
        public string Footer => FooterBuilder.ToString();

        /// <summary>
        /// <see cref="Body"/> followed by <see cref="Footer"/>, separated by a line break (<c>&lt;br /&gt;</c> when
        /// <see cref="ContainsHtml"/>). Without a footer it is the body alone.
        /// </summary>
        public string ComposedBody
        {
            get
            {
                if (FooterBuilder.Length == 0)
                {
                    return Body;
                }

                string separator = ContainsHtml ? "<br />" : Environment.NewLine;
                return $"{Body}{separator}{Footer}";
            }
        }

        public MailAttachment[] Attachments => _attachments.ToArray();

        public MailModel(bool containsHtml, string subject, string body, string? footer, string[] toAddressList, string[]? ccAddressList = null, string[]? bccAddressList = null)
            : this(containsHtml, null, subject, body, footer, toAddressList, ccAddressList, bccAddressList)
        {
        }

        public MailModel(bool containsHtml, string? sender, string subject, string body, string? footer, string[] toAddressList, string[]? ccAddressList = null, string[]? bccAddressList = null)
        {
            ArgumentNullException.ThrowIfNull(toAddressList);

            if (toAddressList.Length == 0)
            {
                throw new ArgumentException("At least one recipient is required.", nameof(toAddressList));
            }

            _attachments = [];

            BodyBuilder = new(body);
            FooterBuilder = new(footer);

            ContainsHtml = containsHtml;
            Sender = sender;
            Subject = subject;

            ToAddressList = toAddressList;
            CCAddressList = ccAddressList;
            BCCAddressList = bccAddressList;
        }

        public void AddAttachment(string name, byte[] imageBytes)
        {
            ArgumentNullException.ThrowIfNull(imageBytes);

            _attachments.Add(new(name, imageBytes));
        }

        /// <summary>
        /// Adds an attachment read from <paramref name="stream"/>, from its current position to the end. The stream
        /// is read immediately and left open: it still belongs to the caller, who can dispose it before the send.
        /// </summary>
        public async Task AddAttachmentAsync(string name, Stream stream, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);

            _attachments.Add(new(name, await ReadToEndAsync(stream, cancellationToken).ConfigureAwait(false)));
        }

        private static async Task<byte[]> ReadToEndAsync(Stream stream, CancellationToken cancellationToken = default)
        {
            // Reading straight into an array of the right size avoids the intermediate buffers of a MemoryStream.
            if (stream.CanSeek)
            {
                byte[] content = new byte[Math.Max(0, stream.Length - stream.Position)];
                await stream.ReadExactlyAsync(content, cancellationToken).ConfigureAwait(false);
                return content;
            }

            using MemoryStream buffer = new();
            await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            return buffer.ToArray();
        }
    }
}
