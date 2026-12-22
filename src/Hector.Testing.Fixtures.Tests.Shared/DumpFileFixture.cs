using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Tests.Shared
{
    /// <summary>Makes, once per test class, a dump of a database holding table <c>items</c> with one row.</summary>
    public abstract class DumpFileFixture : IAsyncLifetime
    {
        private readonly TempFolder _folder = new();

        public string DumpFilePath => System.IO.Path.Combine(_folder.Path, "items.dump");

        protected abstract Task CreateDumpAsync(string dumpFilePath);

        public async ValueTask InitializeAsync() => await CreateDumpAsync(DumpFilePath);

        public ValueTask DisposeAsync()
        {
            System.GC.SuppressFinalize(this);
            _folder.Dispose();

            return ValueTask.CompletedTask;
        }
    }
}
