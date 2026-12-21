using System.Threading;
using System.Threading.Tasks;

namespace Hector.Mail
{
    /// <summary>
    /// Convenience overloads that send a plain mail to one list of recipients. CC, BCC, attachments and footer
    /// go through <see cref="IMailClient.SendMailAsync(MailModel, CancellationToken)"/>.
    /// A null <c>sender</c> leaves the model without a sender, so the client's configured sender applies.
    /// </summary>
    public static class MailClientExtensions
    {
        public static Task SendMailAsync(this IMailClient client, string subject, string body, string[] toAddressList, CancellationToken cancellationToken = default) =>
            client.SendMailAsync(false, subject, body, null, null, toAddressList, cancellationToken);

        public static Task SendMailAsync(this IMailClient client, string subject, string body, string? sender, string[] toAddressList, CancellationToken cancellationToken = default) =>
            client.SendMailAsync(false, subject, body, null, sender, toAddressList, cancellationToken);

        public static async Task SendMailAsync(this IMailClient client, bool containsHtml, string subject, string body, string? footer, string? sender, string[] toAddressList, CancellationToken cancellationToken = default)
        {
            using MailModel model = new(containsHtml, sender, subject, body, footer, toAddressList);
            await client.SendMailAsync(model, cancellationToken).ConfigureAwait(false);
        }
    }
}
