using System.Text.Json;
using System.Text.RegularExpressions;
using WordSnap.Models;

namespace WordSnap.Services;

public sealed class WordBookStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly object _sync = new();
    private readonly string _filePath;
    private WordBookData _data;

    public WordBookStore(string? filePath = null)
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WordSnap");
        Directory.CreateDirectory(directory);
        _filePath = filePath ?? Path.Combine(directory, "wordbook.json");
        _data = Load();
    }

    public string StoragePath => _filePath;

    public static string NormalizeTerm(string input)
    {
        var text = Regex.Replace(input ?? string.Empty, @"\s+", " ").Trim();
        text = text.Trim(' ', '\t', '\r', '\n', ',', '.', ';', ':', '!', '?', '"', '\'',
            '(', ')', '[', ']', '{', '}', '，', '。', '；', '：', '！', '？');
        return text;
    }

    public static TermKind GetKind(string term)
    {
        return term.Contains(' ') ? TermKind.Phrase : TermKind.Word;
    }

    public TermRecord AddCapture(string selectedText, string context, string? sourceTitle)
    {
        var selected = NormalizeTerm(selectedText);
        if (selected.Length == 0)
        {
            throw new InvalidOperationException("请先在句子中选择要记录的单词或词组。");
        }

        lock (_sync)
        {
            var source = ResolveSourceLocked(sourceTitle);
            var canonical = selected.ToLowerInvariant();
            var term = _data.Terms.FirstOrDefault(t =>
                string.Equals(t.Canonical, canonical, StringComparison.OrdinalIgnoreCase));

            if (term is null)
            {
                term = new TermRecord
                {
                    Canonical = selected,
                    Kind = GetKind(selected)
                };
                _data.Terms.Add(term);
            }

            var isDuplicate = term.Occurrences.Any(o =>
                string.Equals(o.Context, context, StringComparison.Ordinal) &&
                string.Equals(o.SelectedText, selected, StringComparison.OrdinalIgnoreCase));

            if (!isDuplicate)
            {
                term.Occurrences.Add(new OccurrenceRecord
                {
                    SelectedText = selected,
                    Context = context,
                    SourceId = source?.Id,
                    SourceTitle = source?.Title
                });
            }

            term.UpdatedAt = DateTime.UtcNow;
            SaveLocked();
            return CloneTerm(term);
        }
    }

    public IReadOnlyList<TermRecord> SearchTerms(
        string? query = null,
        TermKind? kind = null,
        TermStatus? status = null,
        Guid? sourceId = null)
    {
        lock (_sync)
        {
            IEnumerable<TermRecord> terms = _data.Terms;
            var keyword = (query ?? string.Empty).Trim();

            if (keyword.Length > 0)
            {
                terms = terms.Where(t => MatchesKeyword(t, keyword));
            }

            if (kind is not null)
            {
                terms = terms.Where(t => t.Kind == kind);
            }

            if (status is not null)
            {
                terms = terms.Where(t => t.Status == status);
            }

            if (sourceId is not null)
            {
                terms = terms.Where(t => t.Occurrences.Any(o => o.SourceId == sourceId));
            }

            return terms
                .OrderBy(t => ScoreTerm(t, keyword))
                .ThenByDescending(t => t.UpdatedAt)
                .Select(CloneTerm)
                .ToList();
        }
    }

    private static bool MatchesKeyword(TermRecord term, string keyword)
    {
        if (term.Canonical.Contains(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (term.Occurrences.Any(o =>
                o.Context.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                (o.SourceTitle ?? string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (term.Info is not { } info)
        {
            return false;
        }

        return Contains(info.Meaning, keyword) ||
               Contains(info.ContextMeaning, keyword) ||
               Contains(info.MemoryTip, keyword) ||
               info.Examples.Any(e => Contains(e, keyword)) ||
               info.Collocations.Any(c => Contains(c, keyword));
    }

    private static int ScoreTerm(TermRecord term, string keyword)
    {
        if (keyword.Length == 0)
        {
            return 0;
        }

        if (term.Canonical.Equals(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (term.Canonical.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        if (term.Canonical.Contains(keyword, StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }

        if (term.Info is not null &&
            (Contains(term.Info.Meaning, keyword) ||
             Contains(term.Info.ContextMeaning, keyword) ||
             Contains(term.Info.MemoryTip, keyword) ||
             term.Info.Examples.Any(e => Contains(e, keyword)) ||
             term.Info.Collocations.Any(c => Contains(c, keyword))))
        {
            return 3;
        }

        return 4;
    }

    private static bool Contains(string? value, string keyword)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               value.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }

    public TermRecord? GetTerm(Guid id)
    {
        lock (_sync)
        {
            var term = _data.Terms.FirstOrDefault(t => t.Id == id);
            return term is null ? null : CloneTerm(term);
        }
    }

    public IReadOnlyList<SourceRecord> GetSources()
    {
        lock (_sync)
        {
            return _data.Sources
                .Select(s => new SourceRecord
                {
                    Id = s.Id,
                    Title = s.Title,
                    CreatedAt = s.CreatedAt
                })
                .OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public IReadOnlyList<string> SuggestSources(string? query)
    {
        lock (_sync)
        {
            var keyword = (query ?? string.Empty).Trim();
            var ranked = _data.Sources
                .Select(s => new
                {
                    Source = s,
                    Count = _data.Terms.Count(t => t.Occurrences.Any(o => o.SourceId == s.Id)),
                    Last = _data.Terms
                        .Where(t => t.Occurrences.Any(o => o.SourceId == s.Id))
                        .Select(t => t.UpdatedAt)
                        .DefaultIfEmpty(DateTime.MinValue)
                        .Max()
                })
                .Where(x => keyword.Length == 0 ||
                            x.Source.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Count)
                .ThenByDescending(x => x.Last)
                .Select(x => x.Source.Title)
                .Take(8)
                .ToList();
            return ranked;
        }
    }

    public TermRecord SetGenerating(Guid id)
    {
        lock (_sync)
        {
            var term = FindTermLocked(id);
            term.Status = TermStatus.Generating;
            term.Error = null;
            term.UpdatedAt = DateTime.UtcNow;
            SaveLocked();
            return CloneTerm(term);
        }
    }

    public TermRecord SetReady(Guid id, GeneratedInfo info)
    {
        lock (_sync)
        {
            var term = FindTermLocked(id);
            term.Status = TermStatus.Ready;
            term.Info = info;
            term.Error = null;
            term.UpdatedAt = DateTime.UtcNow;
            SaveLocked();
            return CloneTerm(term);
        }
    }

    public TermRecord SetFailed(Guid id, string error)
    {
        lock (_sync)
        {
            var term = FindTermLocked(id);
            term.Status = TermStatus.Failed;
            term.Error = error;
            term.UpdatedAt = DateTime.UtcNow;
            SaveLocked();
            return CloneTerm(term);
        }
    }

    public IReadOnlyList<TermRecord> GetGenerationQueue()
    {
        lock (_sync)
        {
            return _data.Terms
                .Where(t => t.Status is TermStatus.Pending or TermStatus.Failed)
                .OrderBy(t => t.CreatedAt)
                .Select(CloneTerm)
                .ToList();
        }
    }

    public bool DeleteTerm(Guid id)
    {
        lock (_sync)
        {
            var removed = _data.Terms.RemoveAll(t => t.Id == id) > 0;
            if (removed)
            {
                SaveLocked();
            }
            return removed;
        }
    }

    public string ExportMarkdown(string folder)
    {
        lock (_sync)
        {
            Directory.CreateDirectory(folder);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var term in _data.Terms.OrderBy(t => t.Canonical))
            {
                var safeName = SanitizeFileName(term.Canonical);
                if (!usedNames.Add(safeName))
                {
                    safeName = $"{safeName}-{term.Id:N}";
                }

                var path = Path.Combine(folder, $"{safeName}.md");
                File.WriteAllText(path, BuildMarkdown(term));
            }

            File.WriteAllText(Path.Combine(folder, "README.md"), BuildReadme());
            return folder;
        }
    }

    private SourceRecord? ResolveSourceLocked(string? sourceTitle)
    {
        var title = (sourceTitle ?? string.Empty).Trim();
        if (title.Length == 0)
        {
            return null;
        }

        var existing = _data.Sources.FirstOrDefault(s =>
            string.Equals(s.Title, title, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing;
        }

        existing = new SourceRecord { Title = title };
        _data.Sources.Add(existing);
        return existing;
    }

    private TermRecord FindTermLocked(Guid id)
    {
        return _data.Terms.FirstOrDefault(t => t.Id == id)
               ?? throw new InvalidOperationException("词条不存在。");
    }

    private WordBookData Load()
    {
        if (!File.Exists(_filePath))
        {
            return new WordBookData();
        }

        try
        {
            return JsonSerializer.Deserialize<WordBookData>(File.ReadAllText(_filePath), JsonOptions)
                   ?? new WordBookData();
        }
        catch
        {
            return new WordBookData();
        }
    }

    private void SaveLocked()
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(_data, JsonOptions);
        File.WriteAllText(_filePath, json);
    }

    private static TermRecord CloneTerm(TermRecord term)
    {
        return JsonSerializer.Deserialize<TermRecord>(
                   JsonSerializer.Serialize(term, JsonOptions),
                   JsonOptions)
               ?? new TermRecord { Canonical = term.Canonical };
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars).TrimEnd('.', ' ');
    }

    private string BuildMarkdown(TermRecord term)
    {
        var kind = term.Kind == TermKind.Phrase ? "phrase" : "word";
        var status = term.Status.ToString();
        var lines = new List<string>
        {
            "---",
            $"term: \"{term.Canonical}\"",
            $"kind: {kind}",
            $"status: {status}",
            $"created: {term.CreatedAt:O}",
            "---",
            "",
            $"# {term.Canonical}"
        };

        if (term.Info is { } info)
        {
            if (!string.IsNullOrWhiteSpace(info.Phonetic))
            {
                lines.Add($"- 音标：{info.Phonetic}");
            }
            if (!string.IsNullOrWhiteSpace(info.PartOfSpeech))
            {
                lines.Add($"- 词性：{info.PartOfSpeech}");
            }
            if (!string.IsNullOrWhiteSpace(info.Meaning))
            {
                lines.Add($"- 释义：{info.Meaning}");
            }
            if (!string.IsNullOrWhiteSpace(info.ContextMeaning))
            {
                lines.Add($"- 语境含义：{info.ContextMeaning}");
            }
            if (info.Examples.Count > 0)
            {
                lines.Add("");
                lines.Add("## 例句");
                lines.AddRange(info.Examples.Select(e => $"- {e}"));
            }
            if (info.Collocations.Count > 0)
            {
                lines.Add("");
                lines.Add("## 搭配");
                lines.AddRange(info.Collocations.Select(c => $"- {c}"));
            }
            if (!string.IsNullOrWhiteSpace(info.MemoryTip))
            {
                lines.Add("");
                lines.Add("## 助记");
                lines.Add(info.MemoryTip);
            }
        }
        else if (term.Status == TermStatus.Failed && !string.IsNullOrWhiteSpace(term.Error))
        {
            lines.Add("");
            lines.Add($"生成失败：{term.Error}");
        }

        lines.Add("");
        lines.Add("## 语境");
        foreach (var occurrence in term.Occurrences.OrderByDescending(o => o.CreatedAt))
        {
            lines.Add($"- {occurrence.Context}");
            if (!string.IsNullOrWhiteSpace(occurrence.SourceTitle))
            {
                lines.Add($"  - 来源：{occurrence.SourceTitle}");
            }
        }

        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private string BuildReadme()
    {
        var wordCount = _data.Terms.Count(t => t.Kind == TermKind.Word);
        var phraseCount = _data.Terms.Count(t => t.Kind == TermKind.Phrase);
        var readyCount = _data.Terms.Count(t => t.Status == TermStatus.Ready);
        return string.Join(Environment.NewLine, new[]
        {
            "# WordSnap 导出",
            "",
            $"单词：{wordCount}",
            $"词组：{phraseCount}",
            $"已生成资料：{readyCount}",
            "",
            "此目录可作为一个 Obsidian vault 使用。"
        }) + Environment.NewLine;
    }
}
