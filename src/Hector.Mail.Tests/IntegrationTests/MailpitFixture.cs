using System.Threading.Tasks;

namespace Hector.Mail.Tests.IntegrationTests
{
    /// <summary>The two SMTP sinks shared by the integration tests.</summary>
    public sealed class MailpitFixture : IAsyncLifetime
    {
        /// <summary>Offers AUTH in clear and accepts any credentials.</summary>
        public MailpitSink AuthSink { get; private set; } = null!;

        /// <summary>Offers no AUTH.</summary>
        public MailpitSink NoAuthSink { get; private set; } = null!;

        public async ValueTask InitializeAsync()
        {
            Task<MailpitSink> auth = MailpitSink.StartAsync(acceptAnyAuthentication: true);
            Task<MailpitSink> noAuth = MailpitSink.StartAsync(acceptAnyAuthentication: false);
            await Task.WhenAll(auth, noAuth).ConfigureAwait(false);

            AuthSink = await auth.ConfigureAwait(false);
            NoAuthSink = await noAuth.ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            if (AuthSink is not null)
            {
                await AuthSink.DisposeAsync().ConfigureAwait(false);
            }

            if (NoAuthSink is not null)
            {
                await NoAuthSink.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
