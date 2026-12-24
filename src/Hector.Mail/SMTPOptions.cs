using MimeKit;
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
        /// The resulting sender must be a single e-mail address, with or without a display name.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// A required field is missing or blank, or the sender is not a valid address (<c>ParamName</c> is "options").
        /// </exception>
        public SMTPOptions Validate()
        {
            RequireNotBlank(Host, nameof(Host));

            if (Authenticate)
            {
                RequireNotBlank(Username, nameof(Username));
                RequireNotBlank(Password, nameof(Password));

                string sender = Sender.ToNullIfBlank() ?? Username;
                RequireAddress(sender);

                return this with { Sender = sender };
            }

            RequireNotBlank(Sender, nameof(Sender));
            RequireAddress(Sender);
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

        private static void RequireAddress(string sender)
        {
            // The parser also takes a display name with a local-only address ("Name <apikey>"), hence the check on the domain.
            if (!MailboxAddress.TryParse(sender, out MailboxAddress? mailbox) || !mailbox.Address.Contains('@'))
            {
                throw new ArgumentException("A valid SMTP sender is required.", "options");
            }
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
