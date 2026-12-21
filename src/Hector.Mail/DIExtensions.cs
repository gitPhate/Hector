using Hector.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Hector.Mail
{
    public static class DIExtensions
    {
        /// <summary>
        /// Registers <see cref="IMailClient"/>. <see cref="SMTPOptions"/> is read from the "SMTPOptions" section
        /// of the configuration; resolving the client throws if that section is missing.
        /// </summary>
        public static IServiceCollection AddMailClient(this IServiceCollection services) =>
            services
                .AddSingletonOption<SMTPOptions>()
                .AddSingleton<IMailClient>
                (p =>
                {
                    SMTPOptions options = p.GetRequiredService<SMTPOptions>();
                    return new MailKitMailClient(options);
                });
    }
}
