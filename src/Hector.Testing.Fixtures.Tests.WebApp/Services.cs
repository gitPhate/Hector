using Microsoft.Extensions.Hosting;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests.WebApp
{
    public interface IGreeter
    {
        string Greet();
    }

    public sealed class Greeter : IGreeter
    {
        public string Greet() => "Hello";
    }

    public interface IShutdownListener
    {
        void Stopped();
    }

    public sealed class NoOpShutdownListener : IShutdownListener
    {
        public void Stopped()
        {
        }
    }

    public sealed class ShutdownNotifierService(IShutdownListener listener) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken)
        {
            listener.Stopped();
            return Task.CompletedTask;
        }
    }
}
