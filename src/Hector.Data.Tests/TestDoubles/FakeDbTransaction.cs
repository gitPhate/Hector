using System;
using System.Data;
using System.Data.Common;

namespace Hector.Data.Tests.TestDoubles;

internal class FakeDbTransaction : DbTransaction
{
    public Exception? CommitError { get; init; }
    public Exception? RollbackError { get; init; }

    public bool IsCommitted { get; private set; }
    public bool IsRolledBack { get; private set; }

    public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
    protected override DbConnection? DbConnection => null;

    public override void Commit()
    {
        if (CommitError is not null)
        {
            throw CommitError;
        }

        IsCommitted = true;
    }

    public override void Rollback()
    {
        if (RollbackError is not null)
        {
            throw RollbackError;
        }

        IsRolledBack = true;
    }
}
