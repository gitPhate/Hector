namespace Hector.Mail
{
    /// <summary>
    /// How the connection to the SMTP server is secured. Each member maps one to one onto the
    /// <c>SecureSocketOptions</c> member of the same name.
    /// </summary>
    public enum SmtpSecurity
    {
        /// <summary>No TLS: the credentials and the mail travel in clear.</summary>
        None,

        /// <summary>Decided from the port: implicit TLS on 465, STARTTLS when offered otherwise. Open to a downgrade attack.</summary>
        Auto,

        /// <summary>Implicit TLS from the first byte, no clear-text phase (RFC 8314).</summary>
        SslOnConnect,

        /// <summary>STARTTLS, required: fails when the server does not offer it.</summary>
        StartTls,

        /// <summary>STARTTLS when the server offers it, clear text otherwise. Open to a downgrade attack.</summary>
        StartTlsWhenAvailable
    }
}
