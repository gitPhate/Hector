using System;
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
            foreach (string dir in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories))
            {
                DirectoryInfo di = new(dir);
                if (pathTokensToExclude is not null && FindDirectories(di, pathTokensToExclude))
                {
                    continue;
                }

                string dirName = di.Name;
                if (dirsToDelete is null || dirsToDelete.Contains(dirName, StringComparer.OrdinalIgnoreCase))
                {
                    di.Delete(true);
                }
            }

            if (!deleteFiles)
            {
                return;
            }

            foreach (string file in Directory.EnumerateFiles(path))
            {
                File.Delete(file);
            }
        }

        public static string? FindFilesInDirectoryTree(string dirPath, Func<string, bool> predicate)
        {
            DirectoryInfo di = new(dirPath);

            while (di.Parent is not null)
            {
                string? file = Directory
                    .EnumerateFiles(di.FullName, "*", SearchOption.TopDirectoryOnly)
                    .FirstOrDefault(predicate);

                if (file is not null)
                {
                    return file;
                }

                di = di.Parent;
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

        private static bool FindDirectories(DirectoryInfo di, string[] directoryNames)
        {
            bool found = false;
            while (di.Parent is not null)
            {
                if (directoryNames.Contains(di.Name, StringComparer.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
                di = di.Parent;
            }
            return found;
        }
    }
}
