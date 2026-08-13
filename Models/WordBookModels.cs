using System.Text.Json.Serialization;

namespace WordSnap.Models;

public enum TermKind
{
    Word,
    Phrase
}

public enum TermStatus
{
    Pending,
    Generating,
    Ready,
    Failed
}

public sealed class SourceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Title { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class OccurrenceRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string SelectedText { get; set; }
    public required string Context { get; set; }
    public Guid? SourceId { get; set; }
    public string? SourceTitle { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class GeneratedInfo
{
    [JsonPropertyName("phonetic")]
    public string? Phonetic { get; set; }

    [JsonPropertyName("part_of_speech")]
    public string? PartOfSpeech { get; set; }

    [JsonPropertyName("meaning")]
    public string? Meaning { get; set; }

    [JsonPropertyName("context_meaning")]
    public string? ContextMeaning { get; set; }

    [JsonPropertyName("examples")]
    public List<string> Examples { get; set; } = new();

    [JsonPropertyName("collocations")]
    public List<string> Collocations { get; set; } = new();

    [JsonPropertyName("memory_tip")]
    public string? MemoryTip { get; set; }
}

public sealed class TermRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Canonical { get; set; }
    public TermKind Kind { get; set; }
    public TermStatus Status { get; set; } = TermStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public GeneratedInfo? Info { get; set; }
    public string? Error { get; set; }
    public List<OccurrenceRecord> Occurrences { get; set; } = new();
}

public sealed class WordBookData
{
    public int Version { get; set; } = 1;
    public List<SourceRecord> Sources { get; set; } = new();
    public List<TermRecord> Terms { get; set; } = new();
}
