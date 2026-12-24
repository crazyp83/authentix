using Authentix.Core.Roms;

namespace Authentix.Desktop.ViewModels;

public enum BadgeKind
{
    Neutral,
    Good,
    Warn,
    Bad,
}

public sealed record Badge(string Text, BadgeKind Kind, string? Detail = null)
{
    public bool IsGood => Kind == BadgeKind.Good;

    public bool IsWarn => Kind == BadgeKind.Warn;

    public bool IsBad => Kind == BadgeKind.Bad;

    public static Badge For(RomStatus status, string? detail = null) => new(
        status.ToString(),
        status switch
        {
            RomStatus.Valid => BadgeKind.Good,
            RomStatus.Outdated => BadgeKind.Warn,
            _ => BadgeKind.Bad,
        },
        detail);
}
