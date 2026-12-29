using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

internal sealed record ExpirationFilterTab(ExpirationCategory? Category, string Title, bool IsSelected);

internal sealed class ExpirationRowModel
{
    public required string Name { get; init; }
    public required string Subtitle { get; init; }
    public required Uri? Icon { get; init; }
    public required string BadgeText { get; init; }
    public required IBrush BadgeBrush { get; init; }
    public required string DateText { get; init; }

    public static ExpirationRowModel From(ExpirationItem item, DateTimeOffset now) => new()
    {
        Name = item.Name,
        Subtitle = $"{item.CategoryLabel} · {item.Slot}",
        Icon = item.Icon,
        BadgeText = item.Expiry.BadgeText(now),
        BadgeBrush = item.Urgency(now) switch
        {
            ExpirationUrgency.Expired => ThemeBrushes.Loss,
            ExpirationUrgency.Soon => ThemeBrushes.Maple,
            _ => ThemeBrushes.Primary,
        },
        DateText = item.Expiry.DateText,
    };
}

internal sealed record UrgencyBadge(string Text, IBrush Foreground);

internal sealed partial class ExpirationModel : ObservableObject
{
    private IReadOnlyList<ExpirationItem> source;

    [ObservableProperty]
    public partial ExpirationCategory? Category { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<ExpirationFilterTab> FilterTabs { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<UrgencyBadge> UrgencyBadges { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ExpirationRowModel> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial bool HasRows { get; private set; }

    public ExpirationModel(IReadOnlyList<ExpirationItem> items, DateTimeOffset now) => Update(items, now);

    /// <summary>새 값으로 바꾼다. 고른 종류는 남긴다.</summary>
    [MemberNotNull(nameof(source))]
    public void Update(IReadOnlyList<ExpirationItem> items, DateTimeOffset now)
    {
        source = items;
        Rebuild(now);
    }

    [RelayCommand]
    private void SelectCategory(ExpirationCategory? category)
    {
        Category = category;
        Rebuild(DateTimeOffset.UtcNow);
    }

    private void Rebuild(DateTimeOffset now)
    {
        FilterTabs =
        [
            new ExpirationFilterTab(null, $"전체 ({source.Count})", Category is null),
            new ExpirationFilterTab(ExpirationCategory.Equipment, $"장비 ({source.Count(item => item.Category == ExpirationCategory.Equipment)})", Category == ExpirationCategory.Equipment),
            new ExpirationFilterTab(ExpirationCategory.Pet, $"펫 ({source.Count(item => item.Category == ExpirationCategory.Pet)})", Category == ExpirationCategory.Pet),
            new ExpirationFilterTab(ExpirationCategory.Cash, $"캐시 ({source.Count(item => item.Category == ExpirationCategory.Cash)})", Category == ExpirationCategory.Cash),
        ];

        var summary = ExpirationSummary.From(source, now);
        var badges = new List<UrgencyBadge>();
        if (summary.Expired > 0) badges.Add(new($"만료 {summary.Expired}", ThemeBrushes.Loss));
        if (summary.WithinWeek > 0) badges.Add(new($"7일 내 {summary.WithinWeek}", ThemeBrushes.Maple));
        if (summary.WithinMonth > 0) badges.Add(new($"30일 내 {summary.WithinMonth}", ThemeBrushes.Secondary));
        UrgencyBadges = badges;

        var filtered = Category is { } selected
            ? source.Where(item => item.Category == selected).ToList()
            : [.. source];
        Rows = [.. filtered.Select(item => ExpirationRowModel.From(item, now))];
        IsEmpty = Rows.Count == 0;
        HasRows = Rows.Count > 0;
    }
}
