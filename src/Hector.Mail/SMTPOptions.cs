namespace Hector.Mail
{
    public record SMTPOptions(string Host, int Port, string Username, string Password, string Sender, SmtpSecurity Security = SmtpSecurity.SslOnConnect)
    {
        public SMTPOptions() : this(string.Empty, 0, string.Empty, string.Empty, string.Empty, SmtpSecurity.SslOnConnect) { }
    }
}
