using WordSnap.Models;

namespace WordSnap.ViewModels;

public sealed class LibraryItem
{
    public required Guid Id { get; init; }
    public required string Canonical { get; init; }
    public required string KindText { get; init; }
    public required string StatusText { get; init; }
    public required string MetaText { get; init; }
    public required TermRecord Term { get; init; }
}
