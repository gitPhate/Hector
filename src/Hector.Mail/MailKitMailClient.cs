using MailKit;
using MailKit.Security;
using MimeKit;
using System;
using System.Net.Mail;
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
            using MailKit.Net.Smtp.SmtpClient smtpClient = new();
            await ConnectAndAuthenticateAsync(smtpClient, cancellationToken).ConfigureAwait(false);
            using MailMessage mailMessage = mailModel.ToMailMessage(_options.Sender);
            using MimeMessage msg = MimeMessage.CreateFromMailMessage(mailMessage);
            await smtpClient.SendAsync(msg, cancellationToken).ConfigureAwait(false);
            await smtpClient.DisconnectAsync(true, cancellationToken).ConfigureAwait(false);
        }
    }
}
