using System;
using System.IO;

namespace Hector.Testing.Fixtures.Tests.Shared
{
    public sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("hector-testing-").FullName;

        public string WriteFile(string name, params string[] lines)
        {
            string path = System.IO.Path.Combine(Path, name);
            File.WriteAllLines(path, lines);

            return path;
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
