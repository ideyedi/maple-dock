using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Sync;

namespace MapleDock.App.News;

/// <summary>소식의 카드 하나.</summary>
/// <param name="Text">줄이 없을 때의 글. 줄이 있으면 null.</param>
internal sealed record NewsCard(string Title, IReadOnlyList<NoticeRow> Rows, string? Text);

/// <summary>홈페이지의 이벤트와 공지. 화면을 열 때만 받고 메모리에만 둔다.</summary>
internal sealed partial class NewsModel(ApiAccess access) : ObservableObject
{
    private readonly Dictionary<NoticeSection, (NoticeList List, DateTimeOffset At)> received = [];

    [ObservableProperty]
    public partial NewsCard? Events { get; private set; }

    [ObservableProperty]
    public partial NewsCard? Updates { get; private set; }

    [ObservableProperty]
    public partial NewsCard? Notices { get; private set; }

    /// <summary>카드 대신 보일 안내. 카드를 보이면 null.</summary>
    [ObservableProperty]
    public partial Guide? EmptyGuide { get; private set; }

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>알림 옆에 키를 넣는 버튼을 둔다. 키 없이 보는 한도를 다 썼을 때다.</summary>
    [ObservableProperty]
    public partial bool NoticeAsksKey { get; private set; }

    public System.Windows.Input.ICommand AskKeyCommand => access.AskKeyCommand;

    partial void OnNoticeChanged(string? value) => NoticeAsksKey = false;

    /// <summary>카드마다 받은 때가 다르면 가장 오래된 것을 적는다.</summary>
    [ObservableProperty]
    public partial string FetchedText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RefreshText))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRefreshing { get; private set; }

    public string RefreshText => IsRefreshing ? "불러오는 중" : "새로고침";

    private bool CanRefresh => !IsRefreshing && access.Viewer is not null;

    /// <summary>화면을 열 때 부른다. 남은 날을 다시 세고, 받은 지 15분(키 없이 볼 때는 10분)이 지난 것만 다시 받는다.</summary>
    /// <param name="at">시험에서 시각을 정해 줄 때만 쓴다.</param>
    public async Task LoadAsync(DateTimeOffset? at = null)
    {
        if (IsRefreshing) return;
        Notice = null;
        await FetchAsync(at ?? DateTimeOffset.UtcNow);
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task Refresh()
    {
        Notice = null;
        if (!await FetchAsync(DateTimeOffset.UtcNow)) Notice = access.Viewer is { } client ? RecentText.For(client) : null;
    }

    /// <summary>키가 없어도 우리 서버를 거쳐 받을 수 있으면 null.</summary>
    private Guide? KeyGuide => access.Viewer is null ? Guide.ForKey(access, "소식은 넥슨 Open API 로 받습니다.") : null;

    /// <returns>부를 것이 없었으면 false.</returns>
    private async Task<bool> FetchAsync(DateTimeOffset now)
    {
        EmptyGuide = KeyGuide ?? (received.Count == 0 ? new Guide("소식을 불러오는 중") : null);
        RefreshCommand.NotifyCanExecuteChanged();
        if (access.Viewer is not { } client) return false;
        List<NoticeSection> wanted = [.. NoticeSection.All.Where(section => !received.TryGetValue(section, out var last) || now - last.At >= SnapshotLoader.IntervalOf(client))];
        Recount(now);
        if (wanted.Count == 0) return false;
        IsRefreshing = true;
        try
        {
            foreach (var section in wanted)
            {
                try
                {
                    var endpoint = Endpoint.Notices(section);
                    var (body, at) = await client.ReceiveAsync(endpoint);
                    // 우리 서버가 받아 둔 것이면 그만큼 앞서 받은 것이다.
                    received[section] = (endpoint.Decode(body), client.IsKeyless ? at : now);
                }
                catch (Exception error) when (SnapshotLoader.IsLimitedToCharacter(error))
                {
                    // 그 종류만의 오류라 나머지를 마저 받는다.
                    Notice = NoticeList.PartlyFailed;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 받는 동안 키를 지우거나 바꿨다. 다시 열 때 남은 것을 받는다.
        }
        catch (Exception error)
        {
            Notice = ErrorMessage.For(error);
            NoticeAsksKey = error is OpenApiException { SuggestsKey: true };
        }
        finally
        {
            IsRefreshing = false;
        }
        // 받는 동안 키를 지웠을 수 있다.
        EmptyGuide = KeyGuide;
        Show(now);
        return true;
    }

    /// <summary>받아 둔 것으로 남은 날만 다시 센다. 켜 둔 채 날이 바뀔 때 부르고, 넥슨은 부르지 않는다.</summary>
    public void Recount(DateTimeOffset now)
    {
        if (received.Count > 0) Show(now);
    }

    private void Show(DateTimeOffset now)
    {
        (Events, Updates, Notices) = (Card(NoticeSection.Events, Events), Card(NoticeSection.Updates, Updates), Card(NoticeSection.Notices, Notices));
        FetchedText = received.Count > 0 ? $"{received.Values.Min(last => last.At).ToLocalTime():M월 d일 HH:mm} 조회" : "";

        NewsCard Card(NoticeSection section, NewsCard? shown)
        {
            if (!received.TryGetValue(section, out var last)) return new NewsCard(section.Title, [], NoticeList.NotReceived);
            var rows = last.List.Rows(now);
            var text = rows.Count == 0 ? section.EmptyText : null;
            // 달라진 것이 없으면 그대로 둔다. 창으로 돌아오며 누른 줄이 새로 놓이면 누른 것이 사라질 수 있다.
            return shown is not null && shown.Text == text && shown.Rows.SequenceEqual(rows) ? shown : new NewsCard(section.Title, rows, text);
        }
    }
}
