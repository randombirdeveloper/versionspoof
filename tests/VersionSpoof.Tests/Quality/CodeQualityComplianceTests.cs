using System.IO;
using VersionSpoof.Tests.Fakes;
using Xunit;

namespace VersionSpoof.Tests.Quality;

public sealed class CodeQualityComplianceTests
{
    [Fact]
    public void SourceAndNativeFilesContainZeroCodeComments()
    {
        var root = TestPaths.RepositoryRoot;
        var scanRoots = new[]
        {
            Path.Combine(root, "src"),
            Path.Combine(root, "tests"),
            Path.Combine(root, "native")
        };

        var violations = new List<string>();

        foreach (var scanRoot in scanRoots)
        {
            if (!Directory.Exists(scanRoot))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(scanRoot, "*.*", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                    file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                    file.Contains($"{Path.DirectorySeparatorChar}out{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var ext = Path.GetExtension(file).ToLowerInvariant();
                var text = File.ReadAllText(file);

                if (ext is ".cs" or ".cpp" or ".hpp" or ".h")
                {
                    if (ContainsCStyleComment(text))
                    {
                        violations.Add(Path.GetRelativePath(root, file));
                    }
                }
                else if (ext == ".xaml")
                {
                    if (text.Contains("<!--", StringComparison.Ordinal))
                    {
                        violations.Add(Path.GetRelativePath(root, file));
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, $"Comment violations found in: {string.Join(", ", violations)}");
    }

    private static bool ContainsCStyleComment(string source)
    {
        var inString = false;
        var inVerbatimString = false;
        var inChar = false;

        for (var i = 0; i < source.Length - 1; i++)
        {
            var c = source[i];
            var next = source[i + 1];

            if (inVerbatimString)
            {
                if (c == '"' && next == '"')
                {
                    i++;
                    continue;
                }
                if (c == '"')
                {
                    inVerbatimString = false;
                }
                continue;
            }

            if (inString)
            {
                if (c == '\\')
                {
                    i++;
                    continue;
                }
                if (c == '"')
                {
                    inString = false;
                }
                continue;
            }

            if (inChar)
            {
                if (c == '\\')
                {
                    i++;
                    continue;
                }
                if (c == '\'')
                {
                    inChar = false;
                }
                continue;
            }

            if (c == '@' && next == '"')
            {
                inVerbatimString = true;
                i++;
                continue;
            }

            if (c == '"')
            {
                inString = true;
                continue;
            }

            if (c == '\'')
            {
                inChar = true;
                continue;
            }

            if (c == '/' && (next == '/' || next == '*'))
            {
                return true;
            }
        }

        return false;
    }
}
