using System;
using System.Collections.Generic;
using System.IO;

namespace Hector.Excel.Tests.Fixtures;

/// <summary>
/// Redirects the temp directory of the whole process to a folder of its own, so a test can see which temp files the code under
/// test leaves behind. A class using it belongs to <see cref="TempDirectoryCollection"/>, which runs alone.
/// </summary>
sealed class RedirectedTempDirectory : IDisposable
{
    static readonly string[] _variables = ["TMP", "TEMP", "TMPDIR"];

    readonly TempFolder _folder = new();
    readonly Dictionary<string, string?> _originals = [];

    public RedirectedTempDirectory()
    {
        foreach (string variable in _variables)
        {
            _originals[variable] = Environment.GetEnvironmentVariable(variable);
            Environment.SetEnvironmentVariable(variable, _folder.Path);
        }
    }

    public string[] Files() => Directory.GetFiles(_folder.Path);

    public void Dispose()
    {
        foreach (KeyValuePair<string, string?> original in _originals)
        {
            Environment.SetEnvironmentVariable(original.Key, original.Value);
        }

        _folder.Dispose();
    }
}
