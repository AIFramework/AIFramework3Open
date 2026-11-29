using System.Text.RegularExpressions;
using System.Xml.Linq;
using AIFramework.UnitTests.Dsp;
using Xunit;

namespace AIFramework.UnitTests;

/// <summary>
/// Храповик уведомлений о стороннем коде и пакетах.
/// </summary>
/// <remarks>
/// <para>
/// Уведомления живут в одном файле — THIRD-PARTY-NOTICES.md в корне — и одним правилом кладутся в
/// каждый пакет NuGet. Тесты ловят три способа это сломать: заимствование пропало из файла или его
/// код переехал; правило упаковки исчезло либо размножилось по проектам; у публикуемого проекта
/// появился или сменил версию пакет NuGet, а строки о нём в разделе «Зависимости NuGet» нет.
/// </para>
/// <para>
/// Строка нужна каждому пакету, а не только пакетам с лицензией вне MIT / Apache-2.0 / BSD: узнать
/// лицензию пакета, которого нет в таблице, тест может лишь из кэша NuGet на машине, и от машины
/// зависел бы его исход. Требование строки для всех от машины не зависит, а её автор вынужден
/// посмотреть лицензию.
/// </para>
/// </remarks>
public partial class ThirdPartyNoticesTests
{
    private const string NoticesFile = "THIRD-PARTY-NOTICES.md";

    /// <summary>Заимствования: название раздела, место в репозитории, строка об авторских правах.</summary>
    private static readonly (string Name, string Path, string Copyright)[] s_borrowed =
    [
        ("NWaves", "src/AI.DSP/BackEnds/DSP/NWaves/", "Copyright (c) 2017 Tim"),
        ("Стеммер Портера", "src/AI.NLP/Stemmers/Stemmer.cs", "Copyright (c) 2017 Sergei Galkovskii"),
        ("K-means", "src/AI.ML/Clustering/KMeans.cs", "Copyright (c) 2019 T.Yoshimura"),
        ("BertTokenizers", "src/AI.DataPrepaire/Backends/BertTokenizers/", "Copyright (c) 2021 Othneil Drew"),
        ("ONNX", "src/AI.NeuralNetworks.Onnx/Proto/onnx.proto", "ONNX Project Contributors"),
    ];

    /// <summary>Лицензии, с которыми зависимость не требует отдельного раздела.</summary>
    private static readonly HashSet<string> s_permissive = new(StringComparer.Ordinal)
    {
        "MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause",
    };

    private static string Root => DspGolden.RepositoryRoot;

    private static string Notices => File.ReadAllText(Path.Combine(Root, NoticesFile));

    [Fact]
    public void Notices_ListEveryBorrowedCodeWithPlaceAndCopyright()
    {
        string notices = Notices;

        foreach ((string name, string path, string copyright) in s_borrowed)
        {
            Assert.True(notices.Contains(name, StringComparison.Ordinal), $"В {NoticesFile} нет раздела о «{name}».");
            Assert.True(notices.Contains($"`{path}`", StringComparison.Ordinal), $"В {NoticesFile} не сказано, где лежит «{name}»: {path}");
            Assert.True(notices.Contains(copyright, StringComparison.Ordinal), $"В {NoticesFile} нет строки об авторских правах «{copyright}».");

            string full = Path.Combine(Root, path);

            // Код переехал или удалён — запись обязана переехать или уйти вместе с ним
            Assert.True(
                path.EndsWith('/') ? Directory.Exists(full) : File.Exists(full),
                $"{NoticesFile} ссылается на {path}, а там ничего нет.");
        }
    }

    [Fact]
    public void Notices_ArePackedIntoEveryPackageByOneRule()
    {
        string rootProps = File.ReadAllText(Path.Combine(Root, "Directory.Build.props"));
        string nugetProps = File.ReadAllText(Path.Combine(Root, "build", "NuGet.props"));

        Assert.True(
            rootProps.Contains(@"<Import Project=""$(MSBuildThisFileDirectory)build/NuGet.props"" />", StringComparison.Ordinal),
            "Directory.Build.props больше не подключает build/NuGet.props — правило упаковки уведомлений не действует.");

        // Правило — элемент группы с условием IsPackable: одно на все публикуемые проекты
        XElement[] rules = [.. XDocument.Parse(nugetProps).Descendants("None")
            .Where(item => ((string?)item.Attribute("Include") ?? string.Empty).EndsWith("/" + NoticesFile, StringComparison.Ordinal))];

        XElement rule = Assert.Single(rules);

        Assert.Equal("true", (string?)rule.Attribute("Pack"));
        Assert.Equal("$(MSBuildThisFileDirectory)../" + NoticesFile, (string?)rule.Attribute("Include"));
        Assert.Contains("'$(IsPackable)' == 'true'", (string?)rule.Parent!.Attribute("Condition"));

        string[] repeated = [.. ProjectFiles()
            .Where(file => File.ReadAllText(file).Contains($"{NoticesFile}\"", StringComparison.Ordinal))
            .Select(Relative)];

        Assert.True(repeated.Length == 0, "Правило упаковки уведомлений повторено в проектах: " + string.Join(", ", repeated));
    }

    [Fact]
    public void NuGetDependencies_OfPackableProjects_AllHaveRowWithLicense()
    {
        Dictionary<(string Id, string Version), string> rows = DependencyRows();
        var referenced = new HashSet<(string, string)>();
        var missing = new List<string>();

        foreach (string file in ProjectFiles())
        {
            XDocument project = XDocument.Load(file);

            if (project.Descendants("IsPackable").Any(node => node.Value.Trim() == "false")) continue;

            foreach (XElement reference in project.Descendants("PackageReference"))
            {
                string id = (string?)reference.Attribute("Include") ?? string.Empty;
                string version = (string?)reference.Attribute("Version") ?? reference.Element("Version")?.Value ?? string.Empty;

                referenced.Add((id, version));

                if (!rows.ContainsKey((id, version)))
                    missing.Add($"{id} {version} ({Relative(file)})");
            }
        }

        Assert.True(
            missing.Count == 0,
            $"У пакетов нет строки в разделе «Зависимости NuGet» файла {NoticesFile} (пакет, версия, лицензия, ссылка на текст):\n  "
            + string.Join("\n  ", missing.Distinct().Order(StringComparer.Ordinal)));

        string[] stale = [.. rows.Keys.Where(key => !referenced.Contains(key)).Select(key => $"{key.Id} {key.Version}").Order(StringComparer.Ordinal)];

        Assert.True(stale.Length == 0, "В разделе «Зависимости NuGet» остались строки о пакетах, которые никто не подключает:\n  " + string.Join("\n  ", stale));
    }

    [Fact]
    public void NuGetDependencies_WithNonPermissiveLicense_HaveOwnSection()
    {
        string notices = Notices;

        foreach (((string id, string _), string license) in DependencyRows())
        {
            if (s_permissive.Contains(license)) continue;

            // Копилефт и прочие условия не умещаются в строку таблицы: как подключён пакет, сказано отдельно
            Assert.True(
                HeadingLine().Matches(notices).Any(heading => heading.Value.Contains(id, StringComparison.Ordinal) && heading.Value.Contains(license, StringComparison.Ordinal)),
                $"Пакет {id} под лицензией {license}: в {NoticesFile} нужен свой раздел «### {id} ({license})» о том, как он подключён.");
        }

        Assert.Contains("### NCDK (LGPL-2.1-only)", notices);
        Assert.Contains("Код NCDK в", notices);
    }

    [Fact]
    public void NuGetDependencies_LicenseInRow_MatchesPackageMetadata()
    {
        // Сверка с описанием пакета в кэше NuGet. Кэша на машине может не быть в привычном месте — тогда
        // сверять не с чем, и это не отказ: наличие строк проверяет NuGetDependencies_OfPackableProjects_AllHaveRowWithLicense
        string cache = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

        var wrong = new List<string>();

        foreach (((string id, string version), string license) in DependencyRows())
        {
            string nuspec = Path.Combine(cache, id.ToLowerInvariant(), version, id.ToLowerInvariant() + ".nuspec");

            if (!File.Exists(nuspec)) continue;

            Match expression = LicenseExpression().Match(File.ReadAllText(nuspec));

            if (expression.Success && expression.Groups[1].Value != license)
                wrong.Add($"{id} {version}: в таблице {license}, в пакете {expression.Groups[1].Value}");
        }

        Assert.True(wrong.Count == 0, "Лицензия в разделе «Зависимости NuGet» расходится с описанием пакета:\n  " + string.Join("\n  ", wrong));
    }

    /// <summary>Строки таблицы раздела «Зависимости NuGet»: (пакет, версия) → лицензия.</summary>
    private static Dictionary<(string Id, string Version), string> DependencyRows()
    {
        string notices = Notices;
        int start = notices.IndexOf("## Зависимости NuGet", StringComparison.Ordinal);

        Assert.True(start >= 0, $"В {NoticesFile} нет раздела «Зависимости NuGet».");

        var rows = new Dictionary<(string, string), string>();

        foreach (Match row in DependencyRow().Matches(notices[start..]))
        {
            string license = row.Groups[3].Value.Trim();

            Assert.False(string.IsNullOrEmpty(license), $"У пакета {row.Groups[1].Value} в таблице не указана лицензия.");
            Assert.StartsWith("<https://", row.Groups[4].Value.Trim());

            rows[(row.Groups[1].Value.Trim(), row.Groups[2].Value.Trim())] = license;
        }

        Assert.NotEmpty(rows);

        return rows;
    }

    private static IEnumerable<string> ProjectFiles() =>
        Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(file => !Relative(file).Split('/').Any(part => part is "bin" or "obj" or "bin-light" or "obj-light"));

    private static string Relative(string file) => Path.GetRelativePath(Root, file).Replace('\\', '/');

    // | Пакет | 1.2.3 | Лицензия | <ссылка> | Кто подключает |
    [GeneratedRegex(@"^\|\s*([A-Za-z][\w.]*)\s*\|\s*(\d[\w.\-]*)\s*\|([^|]*)\|([^|]*)\|[^|]*\|\s*$", RegexOptions.Multiline)]
    private static partial Regex DependencyRow();

    [GeneratedRegex(@"^###? .*$", RegexOptions.Multiline)]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"<license\s+type=""expression"">([^<]+)</license>")]
    private static partial Regex LicenseExpression();
}
