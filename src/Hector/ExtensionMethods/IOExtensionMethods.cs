using System;
using System.IO;
using System.Linq;

namespace Hector
{
    public static class IOExtensionMethods
    {
        public static string CombinePaths(this string s, params string[] otherPaths) =>
            Path.Combine(s.AsArray().Concat(otherPaths.ToEmptyIfNull().Where(x => x.IsNotNullAndNotBlank())).ToArray());

        public static bool IsUncPath(this string path)
        {
            try
            {
                return new Uri(path).IsUnc;
            }
            catch (ArgumentNullException)
            {
                throw;
            }
            catch (ArgumentException)
            {
                throw;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Tells whether the path is on a mapped network drive.
        /// UNC paths have no drive, so they return <c>false</c>: use <see cref="IsNetworkPath"/> to include them.
        /// Relative and empty paths return <c>false</c> too.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> is <c>null</c>.</exception>
        public static bool HasNetworkDrive(this string path)
        {
            ArgumentNullException.ThrowIfNull(path);

            // DriveInfo reads a single character as a drive letter, so a relative path like "a" must not reach it
            if (!Path.IsPathRooted(path))
            {
                return false;
            }

            try
            {
                return new DriveInfo(path).DriveType == DriveType.Network;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Tells whether the path is on the network: either a UNC path or a path on a mapped network drive.
        /// Use <see cref="HasNetworkDrive"/> to check for a mapped drive only.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="path"/> is <c>null</c>.</exception>
        public static bool IsNetworkPath(this string path) => path.IsUncPath() || path.HasNetworkDrive();

        public static bool IsAbsolutePath(this string path)
        {
            if (path.IsNullOrBlankString() || path.IndexOfAny(Path.GetInvalidPathChars()) != -1 || !Path.IsPathRooted(path))
            {
                return false;
            }


            string pathRoot = Path.GetPathRoot(path) ?? string.Empty;
            if (pathRoot.Length <= 2 && pathRoot != "/") // Accepts X:\ and \\UNC\PATH, rejects empty string, \ and X:, but accepts / to support Linux
            {
                return false;
            }

            if (pathRoot[0] != '\\' || pathRoot[1] != '\\')
            {
                return true; // Rooted and not a UNC path
            }

            return pathRoot.Trim('\\').Contains('\\'); // A UNC server name without a share name (e.g "\\NAME" or "\\NAME\") is invalid
        }
    }
}
