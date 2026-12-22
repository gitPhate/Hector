using System;

namespace Hector.Testing.Fixtures.Tests.Shared
{
    /// <summary>Implemented by each provider's concrete shared server.</summary>
    public interface ISharedTestServer : ITestDatabaseProvider, IAsyncDisposable;
}
