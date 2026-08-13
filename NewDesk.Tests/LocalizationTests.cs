using System.ComponentModel;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Data;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void SupportedLanguages_IncludeChineseEnglishJapaneseAndMajorLocales()
    {
        string[] cultures = LocalizationService.SupportedLanguages.Select(language => language.CultureName).ToArray();

        Assert.Contains("zh-CN", cultures);
        Assert.Contains("zh-TW", cultures);
        Assert.Contains("en-US", cultures);
        Assert.Contains("ja-JP", cultures);
        Assert.Contains("ko-KR", cultures);
        Assert.Contains("fr-FR", cultures);
        Assert.Contains("de-DE", cultures);
        Assert.Contains("es-ES", cultures);
    }

    [Fact]
    public void EveryLanguageCatalog_HasSameCompleteKeysAndPreservesPlaceholders()
    {
        Dictionary<string, string> chinese = Load("zh-CN");
        Assert.True(chinese.Count >= 900);
        foreach (SupportedLanguage language in LocalizationService.SupportedLanguages)
        {
            Dictionary<string, string> catalog = Load(language.CultureName);
            Assert.Equal(chinese.Keys.Order(), catalog.Keys.Order());
            Assert.All(catalog, pair =>
            {
                Assert.False(string.IsNullOrWhiteSpace(pair.Value));
                Assert.Equal(Placeholders(pair.Key), Placeholders(pair.Value));
            });
        }
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("ko-KR")]
    [InlineData("fr-FR")]
    [InlineData("de-DE")]
    [InlineData("es-ES")]
    public void NonCjkLanguageCatalog_DoesNotLeaveChineseCharacters(string culture)
    {
        Assert.DoesNotContain(Load(culture).Values, value => Regex.IsMatch(value, "[\\u3400-\\u9fff]"));
    }

    [Fact]
    public void SourceTreeLocalizableLiterals_AreCoveredByCatalog()
    {
        string root = FindProjectRoot();
        Dictionary<string, string> catalog = Load("zh-CN");
        var discovered = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                path.Contains($"{Path.DirectorySeparatorChar}.codex-build{Path.DirectorySeparatorChar}") ||
                path.Contains($"{Path.DirectorySeparatorChar}NewDesk.Tests{Path.DirectorySeparatorChar}") ||
                Path.GetExtension(path) is not (".xaml" or ".cs")) continue;
            string content = File.ReadAllText(path);
            if (Path.GetExtension(path) == ".xaml")
            {
                foreach (Match match in Regex.Matches(content, "=\\\"([^\\\"\\r\\n]*[\\u3400-\\u9fff][^\\\"\\r\\n]*)\\\""))
                    discovered.Add(WebUtility.HtmlDecode(match.Groups[1].Value).Trim());
                foreach (Match match in Regex.Matches(content, ">([^<>]*[\\u3400-\\u9fff][^<>]*)<"))
                    discovered.Add(WebUtility.HtmlDecode(match.Groups[1].Value).Trim());
                continue;
            }

            foreach (Match match in Regex.Matches(content, "\\$\\\"((?:\\\\.|[^\\\"\\\\])*)\\\""))
            {
                int index = 0;
                string template = Regex.Replace(match.Groups[1].Value, "\\{[^{}\\r\\n]+\\}", _ => $"{{{index++}}}");
                discovered.Add(NormalizeLiteral(template));
            }
            foreach (Match match in Regex.Matches(content, "(?<!\\$)\\\"((?:\\\\.|[^\\\"\\\\])*)\\\""))
                discovered.Add(NormalizeLiteral(match.Groups[1].Value));
        }

        string[] missing = discovered
            .Where(value => Regex.IsMatch(value, "[\\u3400-\\u9fff]") && !catalog.ContainsKey(value))
            .Order()
            .ToArray();
        Assert.True(missing.Length == 0, "Missing localization entries:\n" + string.Join("\n", missing.Take(30)));
    }

    [Fact]
    public void Translator_HandlesExactAndParameterizedRuntimeMessages()
    {
        LocalizationService.Initialize("en-US");
        try
        {
            Assert.NotEqual("系统设置", LocalizationService.Translate("系统设置"));
            string translated = LocalizationService.Translate("12 分钟前");
            Assert.Contains("12", translated);
            Assert.DoesNotContain("分钟前", translated);
        }
        finally
        {
            LocalizationService.SetLanguage("zh-CN");
        }
    }

    [Fact]
    public void DatabaseBoundText_IsExcludedEvenWhenItMatchesAnInterfaceLabel()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                LocalizationService.Initialize("en-US");
                var block = new TextBlock { DataContext = new DatabaseRow { Name = "系统设置" } };
                block.SetBinding(TextBlock.TextProperty, new Binding(nameof(DatabaseRow.Name)));
                var literal = new TextBlock { Text = "系统设置" };
                var statusRow = new StatusRow { StatusText = "系统设置" };
                var boundStatus = new TextBlock { DataContext = statusRow };
                boundStatus.SetBinding(TextBlock.TextProperty, new Binding(nameof(StatusRow.StatusText)));

                LocalizationService.LocalizeTree(block);
                LocalizationService.LocalizeTree(literal);
                LocalizationService.LocalizeTree(boundStatus);

                Assert.Equal("系统设置", block.Text);
                Assert.NotEqual("系统设置", literal.Text);
                Assert.NotEqual("系统设置", boundStatus.Text);
                Assert.True(BindingOperations.IsDataBound(boundStatus, TextBlock.TextProperty));
                statusRow.StatusText = "取消";
                Assert.Equal("Cancel", boundStatus.Text);
                boundStatus.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.FrameworkElement.UnloadedEvent));
            }
            catch (Exception ex) { failure = ex; }
            finally { LocalizationService.SetLanguage("zh-CN"); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [Fact]
    public void GridViewColumnHeaders_AreLocalizedOutsideTheVisualTree()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                LocalizationService.Initialize("en-US");
                var gridView = new GridView();
                var column = new GridViewColumn { Header = "名称 / 平台" };
                gridView.Columns.Add(column);
                var listView = new ListView { View = gridView };

                LocalizationService.LocalizeTree(listView);

                Assert.Equal("Name/Platform", column.Header);
            }
            catch (Exception ex) { failure = ex; }
            finally { LocalizationService.SetLanguage("zh-CN"); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [Fact]
    public void ReportedPasswordHelpAndDiagnosticsLabels_AreTranslated()
    {
        LocalizationService.Initialize("en-US");
        try
        {
            string[] labels =
            [
                "复制账号", "复制密码", "编辑", "删除",
                "搜索名称、账号或备注", "共 {0} 条密码", "找不到匹配的密码",
                "尝试其他关键词或清除搜索条件。", "清除搜索", "双击任意记录可快速编辑",
                "? 帮助与关于", "快捷键指南", "设置检查：未发现明显问题"
            ];

            Assert.All(labels, label =>
            {
                string translated = LocalizationService.Translate(label);
                Assert.NotEqual(label, translated);
                Assert.DoesNotMatch("[\\u3400-\\u9fff]", translated);
            });
        }
        finally { LocalizationService.SetLanguage("zh-CN"); }
    }

    private static Dictionary<string, string> Load(string culture)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Localization", $"strings.{culture}.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
    }

    private static string[] Placeholders(string value) =>
        Regex.Matches(value, @"\{\d+\}").Select(match => match.Value).Distinct().Order().ToArray();

    private static string NormalizeLiteral(string value) => value
        .Replace("\\r\\n", "\n").Replace("\\n", "\n").Replace("\\t", "\t")
        .Replace("\\\"", "\"").Replace("\\\\", "\\").Trim();

    private static string FindProjectRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("NewDesk project root was not found.");
    }

    private sealed class DatabaseRow
    {
        public string Name { get; init; } = string.Empty;
    }

    private sealed class StatusRow : INotifyPropertyChanged
    {
        private string _statusText = string.Empty;
        public string StatusText
        {
            get => _statusText;
            set
            {
                _statusText = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
