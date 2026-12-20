using Xunit;

// Tests that check the shared temp folder (see ExcelWriterCancellationShould) must not overlap with tests that write temp files.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
