using System;
using System.IO;

namespace Hector.Testing.Fixtures
{
    /// <summary>How a dump reaches a container: through a mounted folder, or copied into it.</summary>
    internal static class DumpFile
    {
        // Testcontainers builds the archive it copies in memory, which cannot exceed 2 GB
        private const long MaxCopiedSize = int.MaxValue - 4096L;

        public static string? FolderOf(string? dumpFilePath) =>
            File.Exists(dumpFilePath) ? Path.GetDirectoryName(Path.GetFullPath(dumpFilePath)) : null;

        /// <summary>The path of the file inside the container, or null when it is outside the mounted folder.</summary>
        public static string? MountedPath(string dumpFilePath, string? hostFolder, string containerFolder)
        {
            if (hostFolder is null)
            {
                return null;
            }

            string relativePath = Path.GetRelativePath(Path.GetFullPath(hostFolder), Path.GetFullPath(dumpFilePath));
            bool isOutside = Path.IsPathRooted(relativePath) || relativePath.StartsWith("..", StringComparison.Ordinal);

            return isOutside ? null : $"{containerFolder}/{relativePath.Replace('\\', '/')}";
        }

        public static FileInfo ForCopy(string dumpFilePath)
        {
            FileInfo file = new(dumpFilePath);

            if (file.Exists && file.Length > MaxCopiedSize)
            {
                throw new InvalidOperationException($"{dumpFilePath} is too large to be copied into the container: mount its folder with the DumpFolder container option.");
            }

            return file;
        }
    }
}
