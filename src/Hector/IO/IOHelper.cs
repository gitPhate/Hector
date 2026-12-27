using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Hector.IO
{
    public static class IOHelper
    {
        public static string GetDirectoryName(string path) => Path.GetDirectoryName(path) ?? throw new DirectoryNotFoundException("No directory retrieved");

        public static void DeleteFolders(string path, string[]? dirsToDelete = null, string[]? pathTokensToExclude = null, bool deleteFiles = false)
        {
            DeleteSubfolders(new DirectoryInfo(path), dirsToDelete, pathTokensToExclude ?? []);

            if (!deleteFiles)
            {
                return;
            }

            foreach (string file in Directory.EnumerateFiles(path))
            {
                File.Delete(file);
            }
        }

        public static string? FindFilesInDirectoryTree(string dirPath, Func<string, bool> predicate) =>
            FindFilesInDirectoryTree(dirPath, predicate, Directory.EnumerateFiles);

        // The file listing is a parameter so that tests can search a root without writing to it.
        internal static string? FindFilesInDirectoryTree(string dirPath, Func<string, bool> predicate, Func<string, IEnumerable<string>> enumerateFiles)
        {
            for (DirectoryInfo? di = new(dirPath); di is not null; di = di.Parent)
            {
                string? file = enumerateFiles(di.FullName).FirstOrDefault(predicate);

                if (file is not null)
                {
                    return file;
                }
            }

            return null;
        }

        public static async Task<bool> MatchStringInFileAsync(string filePath, string token, bool revertBooleanLogic = false)
        {
            using FileStream fileStream = File.OpenRead(filePath);
            using StreamReader streamReader = new(fileStream, Encoding.UTF8, true, 4096);

            string? line;
            while ((line = await streamReader.ReadLineAsync().ConfigureAwait(false)) is not null)
            {
                if (line.ContainsIgnoreCase(token))
                {
                    return !revertBooleanLogic;
                }
            }

            return revertBooleanLogic;
        }

        private static void DeleteSubfolders(DirectoryInfo parent, string[]? dirsToDelete, string[] namesToExclude)
        {
            foreach (DirectoryInfo dir in parent.GetDirectories())
            {
                if (IsNamedIn(dir, namesToExclude))
                {
                    continue;
                }

                bool matches = dirsToDelete is null || IsNamedIn(dir, dirsToDelete);
                if (matches && !ContainsFolder(dir, namesToExclude))
                {
                    DeleteFolder(dir);
                }
                else if (!IsLink(dir)) // Never entered: the target may be outside the path.
                {
                    // A matching folder that has to stay still loses all its other subfolders.
                    DeleteSubfolders(dir, matches ? null : dirsToDelete, namesToExclude);
                }
            }
        }

        private static void DeleteFolder(DirectoryInfo dir)
        {
            // On Windows the recursive delete is denied on a nested junction, so the links go first.
            DeleteLinksBelow(dir);
            dir.Delete(true);
        }

        private static void DeleteLinksBelow(DirectoryInfo parent)
        {
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) // Never entered: the target may be outside the path.
            {
                return;
            }

            foreach (DirectoryInfo dir in parent.GetDirectories())
            {
                if (IsLink(dir))
                {
                    dir.Delete();
                }
                else
                {
                    DeleteLinksBelow(dir);
                }
            }
        }

        // Folders behind a link need no protection: deleting the parent leaves the link target untouched.
        private static bool ContainsFolder(DirectoryInfo parent, string[] names) =>
            names.Length > 0
            && !IsLink(parent)
            && parent
                .EnumerateDirectories()
                .Any(dir => IsNamedIn(dir, names) || ContainsFolder(dir, names));

        private static bool IsNamedIn(DirectoryInfo di, string[] names) => names.Contains(di.Name, StringComparer.OrdinalIgnoreCase);

        // LinkTarget reads from disk, so check the already loaded attributes first.
        private static bool IsLink(DirectoryInfo di) =>
            di.Attributes.HasFlag(FileAttributes.ReparsePoint) && di.LinkTarget is not null;
    }
}
