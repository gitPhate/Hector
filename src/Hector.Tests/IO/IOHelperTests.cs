using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using FluentAssertions;
using Hector.IO;

namespace Hector.Tests.IO
{
    public class IOHelperTests : IDisposable
    {
        private readonly string _baseDirPath = Path.Combine(Path.GetTempPath(), "Hector.Tests", Guid.NewGuid().ToString("N"));

        private readonly List<string> _links = [];

        public IOHelperTests() => Directory.CreateDirectory(_baseDirPath);

        public void Dispose()
        {
            // On Windows the recursive delete is denied on a nested junction, so remove the links first.
            foreach (string link in _links)
            {
                if (Directory.Exists(link))
                {
                    Directory.Delete(link);
                }
            }

            if (Directory.Exists(_baseDirPath))
            {
                Directory.Delete(_baseDirPath, recursive: true);
            }
        }

        private string CreateDir(params string[] segments)
        {
            string path = _baseDirPath.CombinePaths(segments);
            Directory.CreateDirectory(path);
            return path;
        }

        [Fact]
        public void GetDirectoryName_PathWithParent_ReturnsParentDirectory()
        {
            IOHelper.GetDirectoryName(Path.Combine(_baseDirPath, "file.txt")).Should().Be(_baseDirPath);
        }

        [Fact]
        public void GetDirectoryName_RootPath_ThrowsDirectoryNotFoundException()
        {
            string root = Path.GetPathRoot(_baseDirPath)!;

            Func<string> act = () => IOHelper.GetDirectoryName(root);

            act.Should().Throw<DirectoryNotFoundException>();
        }

        [Fact]
        public void DeleteFolders_NoFilters_DeletesAllSubfoldersButNotTheBase()
        {
            string dir1a = CreateDir("Folder1", "a");
            string dir2 = CreateDir("Folder2");

            IOHelper.DeleteFolders(_baseDirPath);

            Directory.Exists(dir1a).Should().BeFalse();
            Directory.Exists(dir2).Should().BeFalse();
            Directory.Exists(_baseDirPath).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_DirsToDelete_DeletesOnlyMatchingFoldersAtAnyDepth()
        {
            string dir1a = CreateDir("Folder1", "a");
            string dir1b = CreateDir("Folder1", "b");
            string dir2b = CreateDir("Folder2", "deep", "b");

            IOHelper.DeleteFolders(_baseDirPath, ["b"]);

            Directory.Exists(dir1a).Should().BeTrue();
            Directory.Exists(dir1b).Should().BeFalse();
            Directory.Exists(dir2b).Should().BeFalse();
            Directory.Exists(Path.GetDirectoryName(dir2b)).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_DirsToDelete_MatchesNamesIgnoringCase()
        {
            string dir = CreateDir("Folder1", "BIN");

            IOHelper.DeleteFolders(_baseDirPath, ["bin"]);

            Directory.Exists(dir).Should().BeFalse();
        }

        [Fact]
        public void DeleteFolders_DirsToDelete_DoesNotMatchPartialNames()
        {
            string dir = CreateDir("Folder1", "binary");

            IOHelper.DeleteFolders(_baseDirPath, ["bin"]);

            Directory.Exists(dir).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_PathTokensToExclude_KeepsFoldersInsideExcludedOnes()
        {
            string dir1a = CreateDir("Folder1", "a");
            string dir2a = CreateDir("Folder2", "a");

            IOHelper.DeleteFolders(_baseDirPath, ["a"], ["Folder1"]);

            Directory.Exists(dir1a).Should().BeTrue();
            Directory.Exists(dir2a).Should().BeFalse();
        }

        [Fact]
        public void DeleteFolders_PathTokensToExclude_MatchesNamesIgnoringCase()
        {
            string dir1a = CreateDir("Folder1", "a");

            IOHelper.DeleteFolders(_baseDirPath, ["a"], ["FOLDER1"]);

            Directory.Exists(dir1a).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_PathTokensToExclude_KeepsFoldersContainingExcludedOnes()
        {
            string excluded = CreateDir("a", "b", "keep");
            string sibling = CreateDir("a", "other");

            IOHelper.DeleteFolders(_baseDirPath, pathTokensToExclude: ["keep"]);

            Directory.Exists(excluded).Should().BeTrue();
            Directory.Exists(sibling).Should().BeFalse();
        }

        [Fact]
        public void DeleteFolders_PathTokensToExclude_EmptiesMatchingFoldersContainingExcludedOnes()
        {
            string excluded = CreateDir("a", "deep", "keep");
            string child = CreateDir("a", "other");
            string grandchild = CreateDir("a", "deep", "other");
            CreateDir("b", "keep");
            string outsideMatching = CreateDir("b", "other");

            IOHelper.DeleteFolders(_baseDirPath, ["a"], ["keep"]);

            Directory.Exists(excluded).Should().BeTrue();
            Directory.Exists(child).Should().BeFalse();
            Directory.Exists(grandchild).Should().BeFalse();
            Directory.Exists(outsideMatching).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_PathTokensToExclude_IgnoresFoldersAboveThePath()
        {
            string dir = CreateDir("keep", "root", "a");

            IOHelper.DeleteFolders(_baseDirPath.CombinePaths("keep", "root"), pathTokensToExclude: ["keep"]);

            Directory.Exists(dir).Should().BeFalse();
        }

        // Junctions need no privileges on Windows, unlike symbolic links.
        private void CreateDirLink(string link, string target)
        {
            _links.Add(link);

            if (!OperatingSystem.IsWindows())
            {
                Directory.CreateSymbolicLink(link, target);
                return;
            }

            using Process process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { RedirectStandardOutput = true })!;
            process.WaitForExit();
            process.ExitCode.Should().Be(0);
        }

        [Fact]
        public void DeleteFolders_DirsToDelete_DoesNotFollowLinks()
        {
            string outside = CreateDir("shared", "bin");
            string link = CreateDir("root", "project").CombinePaths("library");
            CreateDirLink(link, _baseDirPath.CombinePaths("shared"));

            IOHelper.DeleteFolders(_baseDirPath.CombinePaths("root"), ["bin"]);

            Directory.Exists(outside).Should().BeTrue();
            Directory.Exists(link).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_NoFilters_DeletesLinksButNotTheirTargets()
        {
            string outside = CreateDir("shared", "bin");
            string link = CreateDir("root").CombinePaths("library");
            CreateDirLink(link, _baseDirPath.CombinePaths("shared"));

            IOHelper.DeleteFolders(_baseDirPath.CombinePaths("root"));

            Directory.Exists(link).Should().BeFalse();
            Directory.Exists(outside).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_LinkInsideAFolderToDelete_DeletesTheFolderButNotTheTarget()
        {
            string outside = CreateDir("shared", "bin");
            string folder = CreateDir("root", "project");
            CreateDirLink(CreateDir("root", "project", "deps").CombinePaths("library"), _baseDirPath.CombinePaths("shared"));

            IOHelper.DeleteFolders(_baseDirPath.CombinePaths("root"));

            Directory.Exists(folder).Should().BeFalse();
            Directory.Exists(outside).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_DefaultDeleteFiles_KeepsFilesInTheBaseFolder()
        {
            string file = _baseDirPath.CombinePaths("a.txt");
            File.WriteAllText(file, "a");
            CreateDir("Folder1");

            IOHelper.DeleteFolders(_baseDirPath);

            File.Exists(file).Should().BeTrue();
        }

        [Fact]
        public void DeleteFolders_DeleteFiles_RemovesFilesOfTheBaseFolder()
        {
            string file = _baseDirPath.CombinePaths("a.txt");
            File.WriteAllText(file, "a");
            string dir = CreateDir("Folder1");

            IOHelper.DeleteFolders(_baseDirPath, deleteFiles: true);

            File.Exists(file).Should().BeFalse();
            Directory.Exists(dir).Should().BeFalse();
        }

        [Fact]
        public void DeleteFolders_DeleteFilesWithFilter_RemovesBaseFilesAndOnlyMatchingFolders()
        {
            string file = _baseDirPath.CombinePaths("a.txt");
            File.WriteAllText(file, "a");
            string kept = CreateDir("keep");
            string removed = CreateDir("remove");

            IOHelper.DeleteFolders(_baseDirPath, ["remove"], deleteFiles: true);

            File.Exists(file).Should().BeFalse();
            Directory.Exists(kept).Should().BeTrue();
            Directory.Exists(removed).Should().BeFalse();
        }

        [Fact]
        public void DeleteFolders_NonExistentPath_ThrowsDirectoryNotFoundException()
        {
            Action act = () => IOHelper.DeleteFolders(_baseDirPath.CombinePaths("missing"));

            act.Should().Throw<DirectoryNotFoundException>();
        }

        [Fact]
        public void FindFilesInDirectoryTree_FileInStartFolder_ReturnsIt()
        {
            string dir = CreateDir("a", "b");
            string file = Path.Combine(dir, "target.txt");
            File.WriteAllText(file, "x");

            IOHelper.FindFilesInDirectoryTree(dir, f => Path.GetFileName(f) == "target.txt").Should().Be(file);
        }

        [Fact]
        public void FindFilesInDirectoryTree_FileInAncestor_ReturnsIt()
        {
            string dir = CreateDir("a", "b", "c");
            string file = _baseDirPath.CombinePaths("a", "target.txt");
            File.WriteAllText(file, "x");

            IOHelper.FindFilesInDirectoryTree(dir, f => Path.GetFileName(f) == "target.txt").Should().Be(file);
        }

        [Fact]
        public void FindFilesInDirectoryTree_FileInStartAndAncestor_ReturnsTheClosest()
        {
            string dir = CreateDir("a", "b");
            string near = Path.Combine(dir, "target.txt");
            File.WriteAllText(near, "x");
            File.WriteAllText(_baseDirPath.CombinePaths("a", "target.txt"), "x");

            IOHelper.FindFilesInDirectoryTree(dir, f => Path.GetFileName(f) == "target.txt").Should().Be(near);
        }

        [Fact]
        public void FindFilesInDirectoryTree_FileInSiblingOrChildFolder_IsNotFound()
        {
            string fileName = "hector-" + Guid.NewGuid().ToString("N") + ".txt";
            string dir = CreateDir("a", "b");
            CreateDir("a", "sibling");
            File.WriteAllText(_baseDirPath.CombinePaths("a", "sibling", fileName), "x");
            Directory.CreateDirectory(Path.Combine(dir, "child"));
            File.WriteAllText(Path.Combine(dir, "child", fileName), "x");

            IOHelper.FindFilesInDirectoryTree(dir, f => Path.GetFileName(f) == fileName).Should().BeNull();
        }

        [Fact]
        public void FindFilesInDirectoryTree_NoMatch_ReturnsNull()
        {
            string dir = CreateDir("a");

            IOHelper.FindFilesInDirectoryTree(dir, f => Path.GetFileName(f) == "hector-does-not-exist.txt").Should().BeNull();
        }

        [Fact]
        public void FindFilesInDirectoryTree_NestedFolder_SearchesEveryParentUpToTheRoot()
        {
            string root = Path.GetPathRoot(_baseDirPath)!;
            string parent = Path.Combine(root, "a");
            string dir = Path.Combine(parent, "b");
            List<string> searched = [];

            string? result = IOHelper.FindFilesInDirectoryTree(dir, _ => true, path => { searched.Add(path); return []; });

            result.Should().BeNull();
            searched.Should().Equal(dir, parent, root);
        }

        [Fact]
        public void FindFilesInDirectoryTree_FileOnlyInRoot_ReturnsIt()
        {
            string root = Path.GetPathRoot(_baseDirPath)!;
            string file = Path.Combine(root, "target.txt");

            string? result = IOHelper.FindFilesInDirectoryTree(Path.Combine(root, "a", "b"), _ => true, path => path == root ? [file] : []);

            result.Should().Be(file);
        }

        [Fact]
        public void FindFilesInDirectoryTree_StartingFromRoot_SearchesIt()
        {
            string root = Path.GetPathRoot(_baseDirPath)!;
            string file = Path.Combine(root, "target.txt");

            string? result = IOHelper.FindFilesInDirectoryTree(root, _ => true, path => path == root ? [file] : []);

            result.Should().Be(file);
        }

        [Fact]
        public void FindFilesInDirectoryTree_UncPath_SearchesTheShareRootLast()
        {
            Assert.SkipUnless(OperatingSystem.IsWindows(), "UNC paths exist only on Windows");
            List<string> searched = [];

            IOHelper.FindFilesInDirectoryTree(@"\\server\share\a", _ => true, path => { searched.Add(path); return []; });

            searched.Should().Equal(@"\\server\share\a", @"\\server\share");
        }

        [Fact]
        public async Task MatchStringInFileAsync_TokenPresent_ReturnsTrue()
        {
            string file = WriteFile("first line\nhector is cool\nlast line");

            (await IOHelper.MatchStringInFileAsync(file, "is cool")).Should().BeTrue();
        }

        [Fact]
        public async Task MatchStringInFileAsync_DifferentCase_Matches()
        {
            string file = WriteFile("Hector is Cool");

            (await IOHelper.MatchStringInFileAsync(file, "HECTOR")).Should().BeTrue();
        }

        [Fact]
        public async Task MatchStringInFileAsync_TokenMissing_ReturnsFalse()
        {
            string file = WriteFile("first line\nsecond line");

            (await IOHelper.MatchStringInFileAsync(file, "missing")).Should().BeFalse();
        }

        [Fact]
        public async Task MatchStringInFileAsync_RevertedLogic_InvertsTheResult()
        {
            string file = WriteFile("hector");

            (await IOHelper.MatchStringInFileAsync(file, "hector", revertBooleanLogic: true)).Should().BeFalse();
            (await IOHelper.MatchStringInFileAsync(file, "missing", revertBooleanLogic: true)).Should().BeTrue();
        }

        [Fact]
        public async Task MatchStringInFileAsync_EmptyFile_ReturnsFalse()
        {
            string file = WriteFile(string.Empty);

            (await IOHelper.MatchStringInFileAsync(file, "hector")).Should().BeFalse();
        }

        [Fact]
        public async Task MatchStringInFileAsync_MissingFile_ThrowsFileNotFoundException()
        {
            Func<Task> act = () => IOHelper.MatchStringInFileAsync(_baseDirPath.CombinePaths("missing.txt"), "x");

            await act.Should().ThrowAsync<FileNotFoundException>();
        }

        private string WriteFile(string content)
        {
            string file = _baseDirPath.CombinePaths(Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(file, content);
            return file;
        }
    }
}
