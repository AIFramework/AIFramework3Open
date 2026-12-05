using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AIFramework.UnitTests.Dsp;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Каждый проект репозитория собирается в CI: он входит в AIFramework.Full.sln (тогда его видят и храповики по IL),
/// собирается отдельным шагом CI или записан в <c>Tools/Verify/outside-full-sln.txt</c> с причиной.
/// </summary>
/// <remarks>
/// Волна 7: вне решения было 41 проект, CI их не собирал. Живые (собираются) — 12 — внесены в решение; мёртвые
/// (нацелены на net6.0/net8.0 или старого формата .NET Framework) — в списке, решение о них за владельцем.
/// Новый проект вне решения и вне списка роняет тест, иначе он молча выпал бы из сборки.
/// </remarks>
public sealed partial class SolutionCoverageTests
{
    /// <summary>Собираются в CI отдельными шагами (build-and-test.yml, docs-lint.yml).</summary>
    private static readonly string[] BuiltSeparately =
    [
        "Tests/AI.ML.Integration/AI.ML.Integration.csproj",
        "Tools/SnippetCheck/SnippetCheck.csproj",
    ];

    [Fact]
    public void EveryProject_IsBuiltOrListedAsDead()
    {
        string root = DspGolden.RepositoryRoot;

        var inSolution = new HashSet<string>(
            SlnProject().Matches(File.ReadAllText(Path.Combine(root, "AIFramework.Full.sln"))).Select(m => m.Groups[1].Value.Replace('\\', '/')),
            StringComparer.OrdinalIgnoreCase);

        var dead = new HashSet<string>(
            File.ReadAllLines(Path.Combine(root, "Tools", "Verify", "outside-full-sln.txt"))
                .Where(line => line.Length > 0 && !line.StartsWith('#'))
                .Select(line => line.Split('|')[0].Trim()),
            StringComparer.OrdinalIgnoreCase);

        string[] all = [.. new[] { "src", "Tests", "Demo", "Tools" }
            .SelectMany(dir => Directory.EnumerateFiles(Path.Combine(root, dir), "*.csproj", SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(path => !Regex.IsMatch(path, "/(bin|obj|bin-light|obj-light)/"))];

        string[] orphans = [.. all.Where(p => !inSolution.Contains(p) && !dead.Contains(p) && !BuiltSeparately.Contains(p)).Order()];
        Assert.True(orphans.Length == 0,
            "Проекты вне AIFramework.Full.sln не собираются в CI: внесите в решение (dotnet sln AIFramework.Full.sln add …) " +
            "или в Tools/Verify/outside-full-sln.txt с причиной:\n  " + string.Join("\n  ", orphans));

        string[] revived = [.. dead.Where(p => inSolution.Contains(p) || !all.Contains(p, StringComparer.OrdinalIgnoreCase)).Order()];
        Assert.True(revived.Length == 0, "Уберите из Tools/Verify/outside-full-sln.txt (проект в решении или удалён):\n  " + string.Join("\n  ", revived));
    }

    [GeneratedRegex(@"Project\(""\{[^}]+\}""\)\s*=\s*""[^""]*""\s*,\s*""([^""]+\.csproj)""")]
    private static partial Regex SlnProject();
}
