using System;
using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hector.Mail.Tests
{
    public class DIExtensionsTests
    {
        private static ServiceProvider BuildProvider(Action<IServiceCollection> register, Dictionary<string, string?>? configuration = null)
        {
            IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(configuration ?? []).Build();
            ServiceCollection services = new();
            services.AddSingleton(config);
            register(services);

            return services.BuildServiceProvider();
        }

        [Fact]
        public void AddMailClient_OptionsPassed_ResolvesAMailKitMailClient()
        {
            SMTPOptions options = new("smtp.x.it", 25, "user", "password", "sender@x.it");
            using ServiceProvider provider = BuildProvider(services => services.AddMailClient(options));

            IMailClient client = provider.GetRequiredService<IMailClient>();

            client.Should().BeOfType<MailKitMailClient>();
            provider.GetRequiredService<SMTPOptions>().Should().BeSameAs(options);
        }

        [Fact]
        public void AddMailClient_NoOptionsAndConfigurationSection_ResolvesWithTheConfiguredOptions()
        {
            Dictionary<string, string?> configuration = new()
            {
                ["SMTPOptions:Host"] = "smtp.x.it",
                ["SMTPOptions:Port"] = "587",
                ["SMTPOptions:Username"] = "user",
                ["SMTPOptions:Password"] = "password",
                ["SMTPOptions:Security"] = "StartTls",
                ["SMTPOptions:Authenticate"] = "false",
                ["SMTPOptions:Sender"] = "sender@x.it"
            };
            using ServiceProvider provider = BuildProvider(services => services.AddMailClient(), configuration);

            IMailClient client = provider.GetRequiredService<IMailClient>();

            client.Should().BeOfType<MailKitMailClient>();
            provider.GetRequiredService<SMTPOptions>().Should().Be(new SMTPOptions("smtp.x.it", 587, "user", "password", "sender@x.it", SmtpSecurity.StartTls, false));
        }

        [Fact]
        public void AddMailClient_NoOptionsAndNoConfigurationSection_ResolvingThrowsArgumentNullException()
        {
            using ServiceProvider provider = BuildProvider(services => services.AddMailClient());

            Action act = () => provider.GetRequiredService<IMailClient>();

            act.Should().Throw<ArgumentNullException>().WithParameterName("SMTPOptions");
        }

        [Fact]
        public void AddMailClient_ResolvedTwice_ReturnsTheSameInstance()
        {
            SMTPOptions options = new("smtp.x.it", 25, "user", "password", "sender@x.it");
            using ServiceProvider provider = BuildProvider(services => services.AddMailClient(options));

            IMailClient first = provider.GetRequiredService<IMailClient>();
            IMailClient second = provider.GetRequiredService<IMailClient>();

            second.Should().BeSameAs(first);
        }
    }
}
