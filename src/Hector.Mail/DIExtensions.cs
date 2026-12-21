using Hector.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Hector.Mail
{
    public static class DIExtensions
    {
        /// <summary>
        /// Registers <see cref="IMailClient"/>. The given <paramref name="options"/> are registered as they are;
        /// without them <see cref="SMTPOptions"/> is read from the "SMTPOptions" section of the configuration.
        /// </summary>
        public static IServiceCollection AddMailClient(this IServiceCollection services, SMTPOptions? options = null)
        {
            if (options is not null)
            {
                services = services.AddSingleton(options);
            }
            else
            {
                services = services.AddSingletonOption<SMTPOptions>();
            }

            return services
                .AddSingleton<IMailClient, MailKitMailClient>();
        }
    }
}
