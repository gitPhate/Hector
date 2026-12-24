using System;
using System.Text;

namespace Hector.Mail
{
    public record SMTPOptions(string Host, int Port, string Username, string Password, string Sender, SmtpSecurity Security = SmtpSecurity.SslOnConnect, bool Authenticate = true)
    {
        public SMTPOptions() : this(string.Empty, 0, string.Empty, string.Empty, string.Empty, SmtpSecurity.SslOnConnect, true) { }

        /// <summary>
        /// Checks that the options are usable and returns them normalised: a blank <see cref="Sender"/> is replaced by
        /// <see cref="Username"/>. <see cref="Username"/> and <see cref="Password"/> are required only when
        /// <see cref="Authenticate"/> is true; otherwise <see cref="Sender"/> is required, there being no username to fall back on.
        /// </summary>
        /// <exception cref="ArgumentException">A required field is missing or blank (<c>ParamName</c> is "options").</exception>
        public SMTPOptions Validate()
        {
            RequireNotBlank(Host, "host");

            if (Authenticate)
            {
                RequireNotBlank(Username, "username");
                RequireNotBlank(Password, "password");

                return this with { Sender = Sender.ToNullIfBlank() ?? Username };
            }

            RequireNotBlank(Sender, "sender");
            return this;
        }

        /// <summary>
        /// Replaces the compiler-generated member printing, so that <c>ToString()</c> never exposes <see cref="Password"/>.
        /// </summary>
        protected virtual bool PrintMembers(StringBuilder builder)
        {
            builder.Append($"Host = {Host}, Port = {Port}, Username = {Username}, Password = ***, Sender = {Sender}, Security = {Security}, Authenticate = {Authenticate}");
            return true;
        }

        private static void RequireNotBlank(string? value, string field)
        {
            if (value.IsNullOrBlankString())
            {
                throw new ArgumentException($"SMTP {field} is missing or blank.", "options");
            }
        }
    }
}
