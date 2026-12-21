using System.Threading;
using System.Threading.Tasks;

namespace Hector.Mail
{
    public interface IMailClient
    {
        Task SendMailAsync(MailModel mailModel, CancellationToken cancellationToken = default);
    }
}
