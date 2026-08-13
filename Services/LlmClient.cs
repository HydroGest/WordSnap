using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using WordSnap.Models;

namespace WordSnap.Services;

public sealed class LlmClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly SettingsStore _settings;
    private readonly HttpClient _http;

    public LlmClient(SettingsStore settings)
    {
        _settings = settings;
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(Math.Max(10, settings.Current.TimeoutSeconds))
        };
    }

    public async Task<GeneratedInfo> GenerateAsync(TermRecord term, CancellationToken cancellationToken)
    {
        var settings = _settings.Current;
        if (string.IsNullOrWhiteSpace(settings.BaseUrl))
        {
            throw new InvalidOperationException("请先配置 LLM Base URL。");
        }

        if (string.IsNullOrWhiteSpace(settings.ApiKey) && !IsLocalEndpoint(settings.BaseUrl))
        {
            throw new InvalidOperationException("请先配置 LLM API Key。");
        }

        var endpoint = BuildEndpoint(settings.BaseUrl);
        var payload = new
        {
            model = settings.Model,
            temperature = 0.2,
            messages = new[]
            {
                new
                {
                    role = "system",
                    content = "你是英语学习助手。根据词条和语境生成学习资料。只输出 JSON，不要输出 Markdown。"
                },
                new
                {
                    role = "user",
                    content = BuildPrompt(term)
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload)
        };

        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        }

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"LLM 请求失败（{(int)response.StatusCode}）：{Truncate(body, 400)}");
        }

        using var document = JsonDocument.Parse(body);
        var content = document.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new InvalidOperationException("LLM 返回内容为空。");
        }

        var json = StripMarkdownFence(content);
        var info = JsonSerializer.Deserialize<GeneratedInfo>(json, JsonOptions);
        if (info is null)
        {
            throw new InvalidOperationException("无法解析 LLM 返回的资料。");
        }

        info.Meaning = info.Meaning?.Trim();
        info.ContextMeaning = info.ContextMeaning?.Trim();
        return info;
    }

    private static string BuildPrompt(TermRecord term)
    {
        var kind = term.Kind == TermKind.Phrase ? "词组" : "单词";
        var context = term.Occurrences.OrderByDescending(o => o.CreatedAt).FirstOrDefault();
        var source = context?.SourceTitle;
        var lines = new List<string>
        {
            $"词条：{term.Canonical}",
            $"类型：{kind}"
        };

        if (context is not null)
        {
            lines.Add($"语境：{context.Context}");
            if (!string.IsNullOrWhiteSpace(source))
            {
                lines.Add($"来源：{source}");
            }
        }

        lines.Add("");
        lines.Add("请生成以下 JSON 字段：");
        lines.Add("phonetic: 单词音标，词组填空字符串");
        lines.Add("part_of_speech: 词性");
        lines.Add("meaning: 该词条常用中文释义");
        lines.Add("context_meaning: 在当前语境中的具体中文含义");
        lines.Add("examples: 2 到 3 个英文例句数组");
        lines.Add("collocations: 2 到 4 个常见搭配数组");
        lines.Add("memory_tip: 简短中文助记");
        return string.Join(Environment.NewLine, lines);
    }

    private static string BuildEndpoint(string baseUrl)
    {
        var url = baseUrl.Trim().TrimEnd('/');
        if (url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }

        return $"{url}/chat/completions";
    }

    private static bool IsLocalEndpoint(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Host is "localhost" or "127.0.0.1" or "::1";
    }

    private static string StripMarkdownFence(string content)
    {
        var text = content.Trim();
        if (text.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
        {
            text = text["```json".Length..].Trim();
        }
        else if (text.StartsWith("```", StringComparison.Ordinal))
        {
            text = text["```".Length..].Trim();
        }

        if (text.EndsWith("```", StringComparison.Ordinal))
        {
            text = text[..^3].Trim();
        }

        return text;
    }

    private static string Truncate(string value, int length)
    {
        return value.Length <= length ? value : value[..length] + "...";
    }
}
