using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

internal sealed record ExpirationFilterTab(ExpirationCategory? Category, string Title, bool IsSelected)
{
    public IBrush Background => IsSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface;
    public IBrush BorderBrush => IsSelected ? ThemeBrushes.Maple : ThemeBrushes.Line;
}

internal sealed class ExpirationRowModel
{
    private static readonly IBrush ExpiredBrush = new ImmutableSolidColorBrush(Color.Parse("#F2776B"));

    public required string Name { get; init; }
    public required string Subtitle { get; init; }
    public required Uri? Icon { get; init; }
    public required string BadgeText { get; init; }
    public required IBrush BadgeBrush { get; init; }
    public required string DateText { get; init; }

    public static ExpirationRowModel From(ExpirationItem item)
    {
        string badgeText;
        IBrush badgeBrush;
        string dateText;
        if (item.Expiry.At is not { } at)
        {
            badgeText = "만료됨";
            badgeBrush = ExpiredBrush;
            dateText = "기간 만료";
        }
        else
        {
            var today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);
            var target = DateOnly.FromDateTime(at.ToLocalTime().DateTime);
            var days = target.DayNumber - today.DayNumber;
            if (days < 0)
            {
                badgeText = "만료됨";
                badgeBrush = ExpiredBrush;
            }
            else if (days == 0)
            {
                badgeText = "오늘 만료";
                badgeBrush = ThemeBrushes.Maple;
            }
            else
            {
                badgeText = $"D-{days}";
                badgeBrush = days <= 7 ? ThemeBrushes.Maple : ThemeBrushes.Primary;
            }
            dateText = at.LocalTimeText();
        }

        return new ExpirationRowModel
        {
            Name = item.Name,
            Subtitle = $"{item.CategoryLabel} · {item.Slot}",
            Icon = item.Icon,
            BadgeText = badgeText,
            BadgeBrush = badgeBrush,
            DateText = dateText,
        };
    }
}

internal sealed record UrgencyBadge(string Text, IBrush Foreground);

internal sealed partial class ExpirationModel : ObservableObject
{
    private static readonly IBrush ExpiredBrush = new ImmutableSolidColorBrush(Color.Parse("#F2776B"));
    private readonly IReadOnlyList<ExpirationItem> source;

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

    public ExpirationModel(IReadOnlyList<ExpirationItem> items)
    {
        source = items;
        Rebuild();
    }

    [RelayCommand]
    private void SelectCategory(ExpirationCategory? category)
    {
        Category = category;
        Rebuild();
    }

    private void Rebuild()
    {
        FilterTabs =
        [
            new ExpirationFilterTab(null, $"전체 ({source.Count})", Category is null),
            new ExpirationFilterTab(ExpirationCategory.Equipment, $"장비 ({source.Count(item => item.Category == ExpirationCategory.Equipment)})", Category == ExpirationCategory.Equipment),
            new ExpirationFilterTab(ExpirationCategory.Pet, $"펫 ({source.Count(item => item.Category == ExpirationCategory.Pet)})", Category == ExpirationCategory.Pet),
            new ExpirationFilterTab(ExpirationCategory.Cash, $"캐시 ({source.Count(item => item.Category == ExpirationCategory.Cash)})", Category == ExpirationCategory.Cash),
        ];

        var summary = ExpirationSummary.From(source);
        var badges = new List<UrgencyBadge>();
        if (summary.Expired > 0) badges.Add(new($"만료 {summary.Expired}", ExpiredBrush));
        if (summary.WithinWeek > 0) badges.Add(new($"7일 내 {summary.WithinWeek}", ThemeBrushes.Maple));
        if (summary.WithinMonth > 0) badges.Add(new($"30일 내 {summary.WithinMonth}", ThemeBrushes.Secondary));
        UrgencyBadges = badges;

        var filtered = Category is { } selected
            ? source.Where(item => item.Category == selected).ToList()
            : [.. source];
        Rows = [.. filtered.Select(ExpirationRowModel.From)];
        IsEmpty = Rows.Count == 0;
        HasRows = Rows.Count > 0;
    }
}
