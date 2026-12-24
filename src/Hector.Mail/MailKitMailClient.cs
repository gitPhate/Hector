using MailKit;
using MailKit.Security;
using MimeKit;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Mail
{
    public class MailKitMailClient(SMTPOptions options) : IMailClient
    {
        private readonly SMTPOptions _options = (options ?? throw new ArgumentNullException(nameof(options))).Validate();

        private static SecureSocketOptions ToSecureSocketOptions(SmtpSecurity security) =>
            security switch
            {
                SmtpSecurity.None => SecureSocketOptions.None,
                SmtpSecurity.Auto => SecureSocketOptions.Auto,
                SmtpSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
                SmtpSecurity.StartTls => SecureSocketOptions.StartTls,
                SmtpSecurity.StartTlsWhenAvailable => SecureSocketOptions.StartTlsWhenAvailable,
                _ => throw new ArgumentOutOfRangeException(nameof(security), security, "Unknown SMTP security mode.")
            };

        private static MimeMessage CreateMessage(MailModel mailModel, string defaultSender)
        {
            MimeMessage message = new() { Subject = mailModel.Subject };
            message.From.Add(MailboxAddress.Parse(mailModel.Sender.ToNullIfBlank() ?? defaultSender));
            message.To.AddRange(ParseAddresses(mailModel.ToAddressList));

            if (!mailModel.CCAddressList.IsNullOrEmpty())
            {
                message.Cc.AddRange(ParseAddresses(mailModel.CCAddressList!));
            }

            if (!mailModel.BCCAddressList.IsNullOrEmpty())
            {
                message.Bcc.AddRange(ParseAddresses(mailModel.BCCAddressList!));
            }

            BodyBuilder bodyBuilder = new();

            if (mailModel.ContainsHtml)
            {
                bodyBuilder.HtmlBody = mailModel.ComposedBody;
            }
            else
            {
                bodyBuilder.TextBody = mailModel.ComposedBody;
            }

            foreach (MailAttachment attachment in mailModel.Attachments)
            {
                bodyBuilder.Attachments.Add(attachment.Name, attachment.Content);
            }

            message.Body = bodyBuilder.ToMessageBody();

            return message;
        }

        private static InternetAddressList ParseAddresses(string[] addressList) => InternetAddressList.Parse(addressList.StringJoin(","));

        private async Task ConnectAndAuthenticateAsync(MailKit.Net.Smtp.SmtpClient smtpClient, CancellationToken cancellationToken)
        {
            await smtpClient
                .ConnectAsync(_options.Host, _options.Port, ToSecureSocketOptions(_options.Security), cancellationToken)
                .ConfigureAwait(false);

            if (_options.Authenticate)
            {
                await smtpClient
                    .AuthenticateAsync(_options.Username, _options.Password, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        public async Task SendMailAsync(MailModel mailModel, CancellationToken cancellationToken = default)
        {
            using MimeMessage msg = CreateMessage(mailModel, _options.Sender);
            using MailKit.Net.Smtp.SmtpClient smtpClient = new();
            await ConnectAndAuthenticateAsync(smtpClient, cancellationToken).ConfigureAwait(false);
            await smtpClient.SendAsync(msg, cancellationToken).ConfigureAwait(false);
            await smtpClient.DisconnectAsync(true, cancellationToken).ConfigureAwait(false);
        }
    }
}
