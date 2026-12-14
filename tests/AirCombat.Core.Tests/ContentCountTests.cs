using System.Text.RegularExpressions;

namespace AirCombat.Core.Tests;

/// <summary>
/// Guards the current-state docs (<c>AGENTS.md</c>, <c>README.md</c>) against data
/// drift: every numeric content claim - "N aircraft model JSON files", "N missile type
/// JSON files", "N map JSON files" - must match what <c>data/</c> actually holds. A
/// content addition that forgets the docs fails here instead of drifting silently (the
/// 24-vs-25 missile drift, 2026-12-09 - <c>arm.json</c> made five generics + twenty
/// named and the docs kept saying four + twenty). Prose word-numerals ("twenty-five
/// missile types") are deliberately not parsed; the numeric claims in the layout
/// sections are the contract. Historical documents (<c>docs/review-*.md</c>, the
/// CHANGELOG) record the state at their writing and are not scanned.
/// </summary>
public class ContentCountTests
{
    /// <summary>The (label, documented phrase, data directory) triples to check.</summary>
    private static readonly (string Label, string Phrase, string DataDir)[] Kinds =
    [
        ("aircraft", "aircraft model JSON files", "aircraft"),
        ("missiles", "missile type JSON files", "missiles"),
        ("maps", "map JSON files", "maps"),
    ];

    /// <summary>The current-state docs that carry numeric content claims.</summary>
    private static readonly string[] DocFiles = ["AGENTS.md", "README.md"];

    [Fact]
    public void Documented_Content_Counts_Match_The_Data_Directories()
    {
        var root = FindRepoRoot();
        foreach (var (label, phrase, dataDir) in Kinds)
        {
            var actual = Directory.GetFiles(Path.Combine(root.FullName, "data", dataDir), "*.json").Length;
            Assert.True(actual > 0, $"data/{dataDir} holds no JSON — the harness itself is broken");

            foreach (var doc in DocFiles)
            {
                var text = File.ReadAllText(Path.Combine(root.FullName, doc));
                foreach (Match match in Regex.Matches(text, $"(\\d+) {Regex.Escape(phrase)}"))
                {
                    var documented = int.Parse(match.Groups[1].Value);
                    Assert.True(documented == actual,
                        $"{doc} claims {documented} {label} JSON files (\"{match.Value}\") but " +
                        $"data/{dataDir} holds {actual} — update the doc and the data together");
                }
            }
        }
    }

    /// <summary>Locates the repo root by walking up from the test bin (the TestData convention).</summary>
    private static DirectoryInfo FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "data", "aircraft"))
                && File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            {
                return dir;
            }
        }

        throw new DirectoryNotFoundException($"Could not locate the repo root from {AppContext.BaseDirectory}");
    }
}