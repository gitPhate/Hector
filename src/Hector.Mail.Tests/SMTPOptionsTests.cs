using FluentAssertions;

namespace Hector.Mail.Tests
{
    public class SMTPOptionsTests
    {
        [Fact]
        public void Constructor_Parameterless_SecurityIsSslOnConnect()
        {
            SMTPOptions options = new();

            options.Security.Should().Be(SmtpSecurity.SslOnConnect);
        }
    }
}
