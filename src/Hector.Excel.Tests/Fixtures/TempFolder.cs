using System;
using System.IO;

namespace Hector.Excel.Tests.Fixtures;

/// <summary>A folder of its own for the files a test creates, deleted on dispose.</summary>
sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hector-excel-" + System.IO.Path.GetRandomFileName());

    public TempFolder() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
