using Hector.Data.Entities;
using NSubstitute;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.Tests.TestDoubles;

internal class TestAsyncDao(IDbConnectionFactory connectionFactory, string schema = "")
    : BaseAsyncDao(new AsyncDaoOptions("cs", schema, false), new TestAsyncDaoHelper(false), connectionFactory)
{
    public override Task<int> ExecuteBulkCopyAsync<T>(IEnumerable<T> items, string? tableName = null, int batchSize = 0, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override Task<int> ExecuteUpsertAsync<T>(IEnumerable<T> items, string? tableName = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public override ITransactionalAsyncDao NewTransactionalAsyncDao(DbConnectionContext connectionContext) =>
        Substitute.For<ITransactionalAsyncDao>();
}
