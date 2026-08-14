using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using WordSnap.Services;

namespace WordSnap.Views;

public partial class CaptureView : UserControl
{
    private readonly WordBookStore _store;
    private readonly GenerationService _generation;
    private readonly List<TokenInfo> _tokens = new();
    private readonly List<TokenSpan> _spans = new();
    private readonly HashSet<Button> _hoveredButtons = new();
    private bool _suppressSourceSuggestions;
    private CancellationTokenSource? _flashCts;

    private static readonly IBrush TokenDefaultBackground = Brushes.White;
    private static readonly IBrush TokenDefaultForeground = new SolidColorBrush(Color.Parse("#111827"));
    private static readonly IBrush TokenDefaultBorder = new SolidColorBrush(Color.Parse("#D8DEE9"));
    private static readonly IBrush TokenHoverBackground = new SolidColorBrush(Color.Parse("#F1F5F9"));
    private static readonly IBrush TokenHoverBorder = new SolidColorBrush(Color.Parse("#CBD5E1"));
    private static readonly IBrush TokenSelectedBackground = new SolidColorBrush(Color.Parse("#2563EB"));
    private static readonly IBrush TokenSelectedHoverBackground = new SolidColorBrush(Color.Parse("#1D4ED8"));
    private static readonly IBrush TokenFlashBackground = new SolidColorBrush(Color.Parse("#F59E0B"));
    private static readonly IBrush TokenWhiteForeground = Brushes.White;

    public CaptureView(WordBookStore store, GenerationService generation)
    {
        _store = store;
        _generation = generation;
        InitializeComponent();
        SourcePopup.PlacementTarget = SourceBox;
        SentenceBox.TextChanged += SentenceBox_OnTextChanged;
        SentenceBox.AddHandler(
            InputElement.PointerReleasedEvent,
            SentenceBox_OnPointerReleased,
            RoutingStrategies.Bubble,
            true);
    }

    public void FocusSentenceBox()
    {
        SentenceBox.Focus();
    }

    private void SentenceBox_OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        RebuildTokens();
    }

    private void SentenceBox_OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_tokens.Count == 0 || SentenceTokensPanel.Children.Count == 0)
        {
            return;
        }

        var caret = SentenceBox.CaretIndex;
        var tokenIndex = _tokens.FindIndex(t => caret >= t.Start && caret <= t.End);
        if (tokenIndex < 0 || tokenIndex >= SentenceTokensPanel.Children.Count)
        {
            return;
        }

        if (SentenceTokensPanel.Children[tokenIndex] is not Button button)
        {
            return;
        }

        SentenceTokensScroll.Offset = new Vector(0, Math.Max(0, button.Bounds.Y - 8));
        FlashToken(button, _tokens[tokenIndex].Text);
    }

    private void RebuildTokens()
    {
        if (SentenceTokensPanel is null || SelectedTermsPanel is null)
        {
            return;
        }

        _tokens.Clear();
        _spans.Clear();
        _hoveredButtons.Clear();
        _flashCts?.Cancel();
        _flashCts = null;
        SentenceTokensPanel.Children.Clear();
        SelectedTermsPanel.Children.Clear();
        StatusText.Text = string.Empty;

        var text = SentenceBox.Text ?? string.Empty;
        foreach (Match match in Regex.Matches(text, @"[A-Za-z][A-Za-z'’\-]*|[0-9]+"))
        {
            var tokenIndex = _tokens.Count;
            _tokens.Add(new TokenInfo
            {
                Text = match.Value,
                Start = match.Index,
                End = match.Index + match.Length
            });

            var tokenHost = new Border
            {
                Child = new TextBlock
                {
                    Text = match.Value,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                },
                Padding = new Thickness(8, 4),
                CornerRadius = new CornerRadius(4),
                Background = TokenDefaultBackground,
                BorderBrush = TokenDefaultBorder,
                BorderThickness = new Thickness(1)
            };
            var button = new Button
            {
                Content = tokenHost,
                Tag = tokenIndex,
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                MinWidth = 30,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch
            };
            button.Classes.Add("token");
            button.AddHandler(
                InputElement.PointerPressedEvent,
                TokenButton_OnPointerPressed,
                RoutingStrategies.Bubble,
                true);
            button.PointerMoved += TokenButton_OnPointerMoved;
            button.PointerExited += TokenButton_OnPointerExited;
            SentenceTokensPanel.Children.Add(button);
        }
    }

    private void TokenButton_OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is Button button)
        {
            _hoveredButtons.Add(button);
            ApplyTokenVisual(button, IsTokenSelected(button), true);
        }
    }

    private void TokenButton_OnPointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is Button button)
        {
            _hoveredButtons.Remove(button);
            ApplyTokenVisual(button, IsTokenSelected(button), false);
        }
    }

    private void TokenButton_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Button { Tag: int index })
        {
            var extend = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            ToggleToken(index, extend);
            e.Handled = true;
        }
    }

    private void ToggleToken(int index, bool extend)
    {
        var existing = _spans.FirstOrDefault(s => s.Start <= index && index <= s.End);
        if (existing is not null)
        {
            if (existing.Start == existing.End)
            {
                _spans.Remove(existing);
            }
            else if (index == existing.Start)
            {
                existing.Start++;
            }
            else if (index == existing.End)
            {
                existing.End--;
            }
            else
            {
                _spans.Add(new TokenSpan { Start = index + 1, End = existing.End });
                existing.End = index - 1;
            }
        }
        else
        {
            if (extend)
            {
                var adjacent = _spans.FirstOrDefault(s =>
                    s.End + 1 == index || s.Start - 1 == index);
                if (adjacent is not null)
                {
                    if (adjacent.End + 1 == index)
                    {
                        adjacent.End = index;
                    }
                    else
                    {
                        adjacent.Start = index;
                    }
                }
                else
                {
                    _spans.Add(new TokenSpan { Start = index, End = index });
                }
            }
            else
            {
                _spans.Add(new TokenSpan { Start = index, End = index });
            }
        }

        if (extend)
        {
            MergeSpans();
        }

        UpdateTokenVisuals();
        RenderSelectedTerms();
    }

    private void MergeSpans()
    {
        _spans.Sort((a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<TokenSpan>();

        foreach (var span in _spans)
        {
            if (merged.Count == 0 || span.Start > merged[^1].End + 1)
            {
                merged.Add(span);
            }
            else if (span.End > merged[^1].End)
            {
                merged[^1].End = span.End;
            }
        }

        _spans.Clear();
        _spans.AddRange(merged);
    }

    private void UpdateTokenVisuals()
    {
        for (var i = 0; i < SentenceTokensPanel.Children.Count; i++)
        {
            if (SentenceTokensPanel.Children[i] is Button button)
            {
                var isSelected = _spans.Any(s => s.Start <= i && i <= s.End);
                ApplyTokenVisual(button, isSelected, _hoveredButtons.Contains(button));
                button.Classes.Remove("flash");
            }
        }
    }

    private bool IsTokenSelected(Button button)
    {
        return button.Tag is int index &&
               _spans.Any(s => s.Start <= index && index <= s.End);
    }

    private void ApplyTokenVisual(Button button, bool isSelected, bool isHovered, bool isFlash = false)
    {
        if (button.Content is not Border tokenHost)
        {
            return;
        }

        IBrush background;
        IBrush borderBrush;
        IBrush foreground;

        if (isFlash)
        {
            background = TokenFlashBackground;
            borderBrush = TokenFlashBackground;
            foreground = TokenWhiteForeground;
        }
        else if (isHovered)
        {
            background = isSelected ? TokenSelectedHoverBackground : TokenHoverBackground;
            borderBrush = isSelected ? TokenSelectedHoverBackground : TokenHoverBorder;
            foreground = isSelected ? TokenWhiteForeground : TokenDefaultForeground;
        }
        else
        {
            background = isSelected ? TokenSelectedBackground : TokenDefaultBackground;
            borderBrush = isSelected ? TokenSelectedBackground : TokenDefaultBorder;
            foreground = isSelected ? TokenWhiteForeground : TokenDefaultForeground;
        }

        tokenHost.Background = background;
        tokenHost.BorderBrush = borderBrush;
        if (tokenHost.Child is TextBlock tokenText)
        {
            tokenText.Foreground = foreground;
        }
    }

    private void RenderSelectedTerms()
    {
        SelectedTermsPanel.Children.Clear();
        foreach (var span in _spans)
        {
            var term = GetSpanText(span);
            AddChip(term, span);
        }
    }

    private void AddChip(string term, TokenSpan span)
    {
        var removeButton = new Button
        {
            Content = "×",
            Padding = new Thickness(6, 0),
            Margin = new Thickness(8, 0, 0, 0)
        };
        removeButton.Click += (_, _) => RemoveSpan(span);

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        panel.Children.Add(new TextBlock { Text = term, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(removeButton);

        var border = new Border
        {
            Tag = span,
            Child = panel,
            Background = new SolidColorBrush(Color.Parse("#E8F0FE")),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6),
            Margin = new Thickness(0, 0, 8, 8)
        };

        SelectedTermsPanel.Children.Add(border);
    }

    private void RemoveSpan(TokenSpan span)
    {
        _spans.Remove(span);
        UpdateTokenVisuals();
        RenderSelectedTerms();
    }

    private async void FlashToken(Button button, string token)
    {
        _flashCts?.Cancel();
        _flashCts = new CancellationTokenSource();
        var tokenToUse = _flashCts.Token;

        button.Classes.Add("flash");
        ApplyTokenVisual(button, IsTokenSelected(button), _hoveredButtons.Contains(button), true);
        StatusText.Text = $"已定位：{token}";

        try
        {
            await Task.Delay(900, tokenToUse);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        UpdateTokenVisuals();
    }

    private void SaveButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var context = SentenceBox.Text?.Trim() ?? string.Empty;
        if (_spans.Count == 0)
        {
            StatusText.Text = "还没有点击要记录的单词或词组。";
            return;
        }

        if (context.Length == 0)
        {
            StatusText.Text = "请输入或粘贴原句。";
            return;
        }

        var source = SourceBox.Text?.Trim();
        var saved = 0;
        var error = string.Empty;

        foreach (var term in _spans.Select(GetSpanText).ToList())
        {
            try
            {
                _store.AddCapture(term, context, source);
                saved++;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        SentenceBox.Clear();
        SourceBox.Clear();
        SourceSuggestions.ItemsSource = null;
        SourcePopup.IsOpen = false;
        StatusText.Text = error.Length == 0
            ? $"已保存 {saved} 条记录。"
            : $"已保存 {saved} 条，有记录失败：{error}";

        _generation.EnqueuePending();
        FocusSentenceBox();
    }

    private string GetSpanText(TokenSpan span)
    {
        return string.Join(
            " ",
            _tokens
                .Skip(span.Start)
                .Take(span.End - span.Start + 1)
                .Select(t => t.Text));
    }

    private void SourceBox_OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_suppressSourceSuggestions)
        {
            return;
        }

        var suggestions = _store.SuggestSources(SourceBox.Text);
        SourceSuggestions.ItemsSource = suggestions;
        SourcePopup.IsOpen = suggestions.Count > 0;
    }

    private void SourceSuggestions_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (SourceSuggestions.SelectedItem is string selected)
        {
            _suppressSourceSuggestions = true;
            SourceBox.Text = selected;
            _suppressSourceSuggestions = false;
            SourceSuggestions.SelectedItem = null;
            SourcePopup.IsOpen = false;
        }
    }

    private sealed class TokenInfo
    {
        public required string Text { get; init; }
        public int Start { get; init; }
        public int End { get; init; }
    }

    private sealed class TokenSpan
    {
        public int Start { get; set; }
        public int End { get; set; }
    }
}
