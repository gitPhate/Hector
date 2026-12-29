using Hector.Data.DataReaders;

namespace Hector.Data.Tests.DataReaders;

public class ArrayDbDataReaderTests : BaseDbDataReaderTests
{
    protected override EnumerableDbDataReader<ReaderItem> NewReader(params ReaderItem[] items) =>
        new ArrayDbDataReader<ReaderItem>(items);
}
