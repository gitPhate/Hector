using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Mail;
using System.Text;

namespace Hector.Mail
{
    public class MailModel : IDisposable
    {
        private readonly List<Attachment> _attachments;
        private bool _attachmentsTransferred;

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

        public IReadOnlyList<Attachment> Attachments => _attachments;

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
            Attachment attachment = new(new MemoryStream(imageBytes), name);
            _attachments.Add(attachment);
        }

        /// <summary>
        /// Adds an attachment read from <paramref name="stream"/>. The model takes ownership of the stream:
        /// it is closed after the mail is sent, or by <see cref="Dispose"/> if the mail is never sent.
        /// The caller must not use or dispose it.
        /// </summary>
        public void AddAttachment(string name, Stream stream)
        {
            Attachment attachment = new(stream, name);
            _attachments.Add(attachment);
        }

        /// <summary>
        /// Builds the <see cref="MailMessage"/>. A model with attachments is single-use: the attachments move into
        /// the message, whose disposal closes their streams, so a second call throws <see cref="InvalidOperationException"/>.
        /// </summary>
        public MailMessage ToMailMessage(string sender)
        {
            if (_attachmentsTransferred)
            {
                throw new InvalidOperationException("The mail model has already been sent; create a new one.");
            }

            MailMessage mailMessage = new()
            {
                From = new MailAddress(Sender ?? sender),
                Subject = Subject,
                IsBodyHtml = ContainsHtml
            };

            string footer = Footer;
            string separator = ContainsHtml ? "<br />" : Environment.NewLine;
            mailMessage.Body = string.IsNullOrEmpty(footer) ? Body : $"{Body}{separator}{footer}";

            mailMessage.To.Add(ToAddressList.StringJoin(","));

            if (!CCAddressList.IsNullOrEmpty())
            {
                mailMessage.CC.Add(CCAddressList!.StringJoin(","));
            }

            if (!BCCAddressList.IsNullOrEmpty())
            {
                mailMessage.Bcc.Add(BCCAddressList!.StringJoin(","));
            }

            if (_attachments.Count != 0)
            {
                foreach (Attachment attachment in _attachments)
                {
                    mailMessage.Attachments.Add(attachment);
                }

                _attachmentsTransferred = true;
            }

            return mailMessage;
        }

        public void Dispose()
        {
            _attachments
                .ForEach(x => x?.Dispose());
        }
    }
}
