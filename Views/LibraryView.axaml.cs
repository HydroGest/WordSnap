using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using WordSnap.Models;
using WordSnap.Services;
using WordSnap.ViewModels;

namespace WordSnap.Views;

public partial class LibraryView : UserControl
{
    private readonly WordBookStore _store;
    private readonly GenerationService _generation;
    private Guid? _selectedTermId;

    public LibraryView(WordBookStore store, GenerationService generation)
    {
        _store = store;
        _generation = generation;
        InitializeComponent();
        _generation.TermUpdated += OnTermUpdated;
        Refresh();
    }

    public void Refresh()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            RefreshCore();
        }
        else
        {
            Dispatcher.UIThread.Post(RefreshCore);
        }
    }

    private void RefreshCore()
    {
        if (SearchBox is null || KindFilter is null || StatusFilter is null ||
            TermsList is null || SummaryText is null)
        {
            return;
        }

        var kind = KindFilter.SelectedIndex switch
        {
            1 => TermKind.Word,
            2 => TermKind.Phrase,
            _ => (TermKind?)null
        };
        var status = StatusFilter.SelectedIndex switch
        {
            1 => TermStatus.Pending,
            2 => TermStatus.Generating,
            3 => TermStatus.Ready,
            4 => TermStatus.Failed,
            _ => (TermStatus?)null
        };

        var terms = _store.SearchTerms(SearchBox.Text, kind, status);
        var items = terms.Select(ToLibraryItem).ToList();
        TermsList.ItemsSource = items;
        SummaryText.Text = $"共 {items.Count} 条";

        if (_selectedTermId is { } selectedId)
        {
            var match = items.FirstOrDefault(i => i.Id == selectedId);
            if (match is not null)
            {
                TermsList.SelectedItem = match;
                return;
            }
        }

        _selectedTermId = null;
        ClearDetail();
    }

    private LibraryItem ToLibraryItem(TermRecord term)
    {
        var sourceCount = term.Occurrences
            .Where(o => o.SourceId is not null)
            .Select(o => o.SourceId)
            .Distinct()
            .Count();
        return new LibraryItem
        {
            Id = term.Id,
            Canonical = term.Canonical,
            KindText = term.Kind == TermKind.Phrase ? "词组" : "单词",
            StatusText = GetStatusText(term),
            MetaText = $"{term.Occurrences.Count} 个语境 · {sourceCount} 个来源",
            Term = term
        };
    }

    private void TermsList_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (TermsList.SelectedItem is LibraryItem item)
        {
            _selectedTermId = item.Id;
            LoadDetail(item.Id);
        }
    }

    private void LoadDetail(Guid id)
    {
        var term = _store.GetTerm(id);
        if (term is null)
        {
            ClearDetail();
            return;
        }

        DetailTerm.Text = term.Canonical;
        DetailKind.Text = term.Kind == TermKind.Phrase ? "词组" : "单词";
        DetailStatus.Text = GetStatusText(term);
        DetailMeaning.Text = string.Empty;
        DetailContextMeaning.Text = string.Empty;
        DetailPhonetic.Text = string.Empty;
        DetailPos.Text = string.Empty;
        DetailMemoryTip.Text = string.Empty;
        DetailError.Text = term.Error ?? string.Empty;
        ExamplesList.ItemsSource = null;
        CollocationsList.ItemsSource = null;
        OccurrencesList.ItemsSource = term.Occurrences
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(o.SourceTitle)
                    ? o.Context
                    : $"{o.Context}（{o.SourceTitle}）",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            })
            .ToList();

        if (term.Info is { } info)
        {
            DetailPhonetic.Text = string.IsNullOrWhiteSpace(info.Phonetic) ? string.Empty : $"音标 {info.Phonetic}";
            DetailPos.Text = info.PartOfSpeech ?? string.Empty;
            DetailMeaning.Text = string.IsNullOrWhiteSpace(info.Meaning) ? string.Empty : $"释义：{info.Meaning}";
            DetailContextMeaning.Text = string.IsNullOrWhiteSpace(info.ContextMeaning)
                ? string.Empty
                : $"语境含义：{info.ContextMeaning}";
            DetailMemoryTip.Text = string.IsNullOrWhiteSpace(info.MemoryTip)
                ? string.Empty
                : $"助记：{info.MemoryTip}";
            ExamplesList.ItemsSource = info.Examples
                .Select(e => new TextBlock
                {
                    Text = $"- {e}",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 6)
                })
                .ToList();
            CollocationsList.ItemsSource = info.Collocations
                .Select(c => new TextBlock
                {
                    Text = $"- {c}",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 6)
                })
                .ToList();
        }

        RegenerateButton.IsVisible = true;
    }

    private void ClearDetail()
    {
        DetailTerm.Text = string.Empty;
        DetailKind.Text = string.Empty;
        DetailStatus.Text = string.Empty;
        DetailMeaning.Text = string.Empty;
        DetailContextMeaning.Text = string.Empty;
        DetailPhonetic.Text = string.Empty;
        DetailPos.Text = string.Empty;
        DetailMemoryTip.Text = string.Empty;
        DetailError.Text = string.Empty;
        ExamplesList.ItemsSource = null;
        CollocationsList.ItemsSource = null;
        OccurrencesList.ItemsSource = null;
        RegenerateButton.IsVisible = false;
    }

    private void SearchBox_OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        Refresh();
    }

    private void Filter_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        Refresh();
    }

    private void RegenerateButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedTermId is { } id)
        {
            _generation.Enqueue(id);
            SummaryText.Text = "已加入生成队列。";
            Refresh();
        }
    }

    private void DeleteButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedTermId is { } id)
        {
            _store.DeleteTerm(id);
            _selectedTermId = null;
            Refresh();
        }
    }

    private void ExportButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "WordSnapExport");
        var path = _store.ExportMarkdown(folder);
        SummaryText.Text = $"已导出到 {path}";
    }

    private void OnTermUpdated()
    {
        Refresh();
    }

    private static string GetStatusText(TermRecord term)
    {
        return term.Status switch
        {
            TermStatus.Pending => "待生成",
            TermStatus.Generating => "生成中",
            TermStatus.Ready => "已生成",
            TermStatus.Failed => "失败",
            _ => term.Status.ToString()
        };
    }
}
