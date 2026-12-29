using NSubstitute;
using NSubstitute.ExceptionExtensions;
using System;
using System.Data;
using System.Threading;

namespace Hector.Data.Tests.TestDoubles;

internal static class FakeConnectionFactory
{
    internal static IDbConnectionFactory Opening(FakeDbConnection connection, FakeDbTransaction? transaction)
    {
        IDbConnectionFactory factory = Substitute.For<IDbConnectionFactory>();
        factory
            .OpenAsync(Arg.Any<IsolationLevel>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new DbConnectionModel(connection, transaction));

        return factory;
    }

    internal static IDbConnectionFactory Failing(Exception error)
    {
        IDbConnectionFactory factory = Substitute.For<IDbConnectionFactory>();
        factory
            .OpenAsync(Arg.Any<IsolationLevel>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(error);

        return factory;
    }
}
