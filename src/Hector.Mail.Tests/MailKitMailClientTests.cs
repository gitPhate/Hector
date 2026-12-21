using System;
using FluentAssertions;

namespace Hector.Mail.Tests
{
    public class MailKitMailClientTests
    {
        [Fact]
        public void Constructor_NullOptions_ThrowsArgumentNullException()
        {
            Action act = () => new MailKitMailClient(null!);

            act.Should().Throw<ArgumentNullException>().WithParameterName("options");
        }

        [Fact]
        public void Constructor_InvalidOptions_ThrowsTheValidationException()
        {
            Action act = () => new MailKitMailClient(new SMTPOptions());

            act.Should().Throw<ArgumentException>()
                .WithParameterName("options")
                .WithMessage("SMTP host is missing or blank.*");
        }
    }
}
