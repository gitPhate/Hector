using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Hector.Mail.Tests.IntegrationTests
{
    public record MailpitAddress(string Name, string Address);

    public record MailpitAttachment(string PartID, string FileName, string ContentType, long Size);

    public record MailpitMessage(
        string ID,
        MailpitAddress From,
        MailpitAddress[]? To,
        MailpitAddress[]? Cc,
        MailpitAddress[]? Bcc,
        string Subject,
        string Text,
        string HTML,
        MailpitAttachment[]? Attachments);

    /// <summary>A Mailpit container used as an SMTP sink, read through its HTTP API.</summary>
    public sealed class MailpitSink : IAsyncDisposable
    {
        private const string Image = "axllent/mailpit:v1.35.1";
        private const ushort SmtpPort = 1025;
        private const ushort HttpPort = 8025;

        private static readonly JsonSerializerOptions _json = new() { PropertyNameCaseInsensitive = true };

        private readonly IContainer _container;
        private readonly HttpClient _http = new();

        private MailpitSink(IContainer container)
        {
            _container = container;
        }

        public string Host => _container.Hostname;

        public int SmtpMappedPort => _container.GetMappedPublicPort(SmtpPort);

        private Uri ApiUri(string path) => new UriBuilder(Uri.UriSchemeHttp, _container.Hostname, _container.GetMappedPublicPort(HttpPort), path).Uri;

        /// <summary>Starts a sink. With <paramref name="acceptAnyAuthentication"/> it offers AUTH in clear and accepts any credentials, otherwise it offers no AUTH.</summary>
        public static async Task<MailpitSink> StartAsync(bool acceptAnyAuthentication)
        {
            ContainerBuilder builder = new ContainerBuilder(Image)
                .WithPortBinding(SmtpPort, true)
                .WithPortBinding(HttpPort, true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(HttpPort).ForPath("/readyz")));

            if (acceptAnyAuthentication)
            {
                builder = builder
                    .WithEnvironment("MP_SMTP_AUTH_ACCEPT_ANY", "true")
                    .WithEnvironment("MP_SMTP_AUTH_ALLOW_INSECURE", "true");
            }

            IContainer container = builder.Build();
            await container.StartAsync().ConfigureAwait(false);

            return new MailpitSink(container);
        }

        public async Task ClearAsync()
        {
            using HttpResponseMessage response = await _http.DeleteAsync(ApiUri("/api/v1/messages")).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }

        public async Task<MailpitMessage[]> GetMessagesAsync()
        {
            using JsonDocument list = await _http.GetFromJsonAsync<JsonDocument>(ApiUri("/api/v1/messages")).ConfigureAwait(false) ?? throw new InvalidOperationException("Empty Mailpit response.");
            List<MailpitMessage> messages = [];

            foreach (JsonElement summary in list.RootElement.GetProperty("messages").EnumerateArray())
            {
                string id = summary.GetProperty("ID").GetString()!;
                MailpitMessage message = await _http.GetFromJsonAsync<MailpitMessage>(ApiUri($"/api/v1/message/{id}"), _json).ConfigureAwait(false) ?? throw new InvalidOperationException("Empty Mailpit response.");
                messages.Add(message);
            }

            return messages.ToArray();
        }

        public Task<byte[]> GetAttachmentAsync(MailpitMessage message, MailpitAttachment attachment) =>
            _http.GetByteArrayAsync(ApiUri($"/api/v1/message/{message.ID}/part/{attachment.PartID}"));

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            await _container.DisposeAsync().ConfigureAwait(false);
        }
    }
}
