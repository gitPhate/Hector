using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Excel.Tests.Fixtures;

/// <summary>
/// A forward-only source whose reads fail, to exercise the temp-file staging error path. Overriding the
/// byte[] reads is enough: the base Stream forwards the Span/Memory overloads to them on every target.
/// </summary>
sealed class FailingNonSeekableStream : Stream
{
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new IOException("connection dropped");
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        Task.FromException<int>(new IOException("connection dropped"));
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
