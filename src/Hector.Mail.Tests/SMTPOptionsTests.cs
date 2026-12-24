using System;
using FluentAssertions;

namespace Hector.Mail.Tests
{
    public class SMTPOptionsTests
    {
        private static readonly SMTPOptions _valid = new("smtp.x.it", 25, "user", "password", "sender@x.it");

        [Fact]
        public void Constructor_Parameterless_SecurityIsSslOnConnect()
        {
            SMTPOptions options = new();

            options.Security.Should().Be(SmtpSecurity.SslOnConnect);
        }

        [Fact]
        public void Constructor_Parameterless_AuthenticateIsTrue()
        {
            SMTPOptions options = new();

            options.Authenticate.Should().BeTrue();
        }

        [Fact]
        public void ToString_MasksThePasswordAndKeepsTheOtherProperties()
        {
            SMTPOptions options = new("smtp.x.it", 25, "user", "SECRET", "sender@x.it");

            string printed = options.ToString();

            printed.Should().Be("SMTPOptions { Host = smtp.x.it, Port = 25, Username = user, Password = ***, Sender = sender@x.it, Security = SslOnConnect, Authenticate = True }");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Validate_MissingHost_ThrowsArgumentException(string? host)
        {
            Action act = () => (_valid with { Host = host! }).Validate();

            act.Should().Throw<ArgumentException>()
                .WithParameterName("options")
                .WithMessage("SMTP host is missing or blank.*");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Validate_MissingUsername_ThrowsArgumentException(string? username)
        {
            Action act = () => (_valid with { Username = username! }).Validate();

            act.Should().Throw<ArgumentException>()
                .WithParameterName("options")
                .WithMessage("SMTP username is missing or blank.*");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Validate_MissingPassword_ThrowsArgumentException(string? password)
        {
            Action act = () => (_valid with { Password = password! }).Validate();

            act.Should().Throw<ArgumentException>()
                .WithParameterName("options")
                .WithMessage("SMTP password is missing or blank.*");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Validate_BlankSender_SenderBecomesUsername(string? sender)
        {
            SMTPOptions validated = (_valid with { Sender = sender! }).Validate();

            validated.Sender.Should().Be("user");
        }

        [Fact]
        public void Validate_SenderSet_KeepsTheSender()
        {
            SMTPOptions validated = _valid.Validate();

            validated.Sender.Should().Be("sender@x.it");
        }

        [Fact]
        public void Validate_AuthenticateFalseWithBlankUsernameAndPassword_IsAccepted()
        {
            SMTPOptions options = _valid with { Authenticate = false, Username = "", Password = "" };

            Action act = () => options.Validate();

            act.Should().NotThrow();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Validate_AuthenticateFalseWithBlankSender_ThrowsArgumentException(string? sender)
        {
            SMTPOptions options = _valid with { Authenticate = false, Sender = sender! };

            Action act = () => options.Validate();

            act.Should().Throw<ArgumentException>()
                .WithParameterName("options")
                .WithMessage("SMTP sender is missing or blank.*");
        }
    }
}
