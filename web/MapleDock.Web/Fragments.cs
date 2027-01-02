using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Web.Components;
using Microsoft.AspNetCore.Http.HttpResults;
using Endpoint = MapleDock.Core.OpenApi.Endpoint;

namespace MapleDock.Web;

/// <summary>브라우저가 넥슨에서 받은 응답을 HTML 조각으로 그려 준다. 받은 것은 저장하지도 로그에 남기지도 않는다.</summary>
internal static class Fragments
{
    /// <summary>장비 응답이 가장 크다. 100벌(착용 25 + 프리셋 25씩 셋)이 든 시험 자료가 250KB 라, 설명이 긴 장비까지 보아 네 배로 둔다.</summary>
    public const int MaxBody = 1024 * 1024;

    /// <summary>빈 항목 `{}` 도 하나하나 장비로 풀려, 크기만 막으면 1MiB 가 수백 MB 로 불어난다. 같은 시험 자료에는 700개쯤 있다.</summary>
    public const int MaxObjects = 5000;

    /// <summary>HTML 에서 바꿔 적어야 하는 글자는 1바이트가 그릴 때마다 수십 바이트의 메모리를 쓴다. 같은 시험 자료에는 400개쯤 있다. 이모지처럼 여러 바이트인 글자는 세지 않고 본문 크기로만 막는다.</summary>
    public const int MaxEscapes = 20_000;

    /// <summary>한 벌이 서른 자리쯤이라 프리셋 셋이 백 벌을 넘지 않는다. 장비 하나를 그리는 데 드는 메모리가 읽을 때의 수십 배라 따로 막는다. 카드로 그리는 심볼과 HEXA 에도 건다.</summary>
    public const int MaxItems = 300;

    /// <summary>한 줄씩 그리는 목록(만료, 일정)과 세팅의 줄 수.</summary>
    public const int MaxRows = 500;

    /// <summary>유니온의 줄 수. 모든 프리셋이 같은 효과를 한 줄씩 두어, 열 벌의 글에서 수치를 하나도 떼지 못하면 천 줄이 넘는다.</summary>
    public const int MaxUnionRows = 2000;

    /// <summary>유니온 스탯은 읽을 때 이미 프리셋 수와 효과 수를 곱한 만큼 줄이 생긴다. 1MiB 로 수천만 줄을 만들 수 있어 풀기 전에 따옴표의 수로 막는다. 열 벌에 서른 줄씩이면 800개쯤이다.</summary>
    public const int MaxRaiderQuotes = 4000;

    /// <summary>기록 탭은 날마다의 장비를 보내 따로 정한다. 이틀에 한 곳씩 바뀐 3년치가 1.3MB 다. 넘는 날은 records.js 가 빼고 보낸다.
    /// 본문이 4MiB 면 한꺼번에 넷을 그리다 메모리(512MB)가 모자랐다.</summary>
    public const int MaxRecordsBody = 2 * MaxBody, MaxRecordsObjects = 20_000, MaxRecordsEscapes = 60_000;

    /// <summary>넥슨ID 하나에 메이플ID 셋, 월드 열여덟, 월드마다 51명이면 2,754명이다. 넘으면 아무것도 열지 못하므로 그보다 넉넉히 둔다.</summary>
    public const int MaxCharacters = 3000;

    /// <summary>날짜별 기록은 풀고 그리는 동안 본문의 수십 배를 잠깐 쓰고, 본문을 가득 채운 캐릭터 목록은 8MB 의 HTML 이 된다. 넷이 겹치면 메모리(512MB)가 모자라 둘을 합쳐 하나씩 한다. CPU 가 하나라 나눠 해도 빨라지지 않는다.</summary>
    internal static readonly SemaphoreSlim LargeGate = new(1);

    /// <summary>한꺼번에 그리는 조각의 수. 메모리(512MB)가 모자라지 않게 한다. Cloud Run 의 동시 수로 막으면 넥슨의 답을 기다리기만 하는 요청(<see cref="Lookup"/>)이 자리를 차지해 조각이 밀린다.</summary>
    private const int MaxDrawing = 4;

    private static readonly SemaphoreSlim DrawingGate = new(MaxDrawing);

    /// <summary>본문을 받을 때부터 다 보낼 때까지 한 자리를 쓴다.</summary>
    public static void UseFragmentGate(this WebApplication app) => app.Use(async (context, next) =>
    {
        if (!context.Request.Path.StartsWithSegments("/fragments"))
        {
            await next(context);
            return;
        }
        await DrawingGate.WaitAsync(context.RequestAborted);
        try
        {
            await next(context);
        }
        finally
        {
            DrawingGate.Release();
        }
    });

    public static void MapFragments(this IEndpointRouteBuilder app)
    {
        app.MapPost("/fragments/characters", (HttpRequest request) => RenderAsync(request, body =>
        {
            var list = Endpoint.CharacterList.Decode(body);
            if (list.Accounts.Sum(account => account.Characters.Count) > MaxCharacters) return RefuseTooLarge();
            return new RazorComponentResult<CharacterPicker>(new { List = list });
        }, gate: LargeGate));

        app.MapPost("/fragments/overview", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = CharacterResponses.Read(body);
            if (responses.IsPast)
            {
                var (past, record) = (DecodePast(CharacterResource.Basic, responses.Basic), DecodePast(CharacterResource.Stat, responses.Stat));
                return past is null || record is null ? EmptyDay("overview", past) : new RazorComponentResult<OverviewPage>(new { Basic = past, Stat = record, IsPast = true });
            }
            List<string> unreadable = [];
            return new RazorComponentResult<OverviewPage>(new
            {
                Basic = Decode(CharacterResource.Basic, responses.Basic),
                // 접속하지 않은 캐릭터는 스탯이 비어 온다. 이름과 레벨은 그린다.
                Stat = DecodeReadable(CharacterResource.Stat, responses.Stat, "stat", unreadable),
                // 풀리지 않는다는 것은 그 응답을 받은 탭이 이미 알려, 이름은 돌려주지 않는다.
                Gear = DecodeReadable(CharacterResource.ItemEquipment, responses.ItemEquipment, "item-equipment", []),
                Symbols = DecodeReadable(CharacterResource.SymbolEquipment, responses.SymbolEquipment, "symbol-equipment", []),
                HexaMatrix = DecodeReadable(CharacterResource.HexaMatrix, responses.HexaMatrix, "hexamatrix", []),
                Scheduler = DecodeReadable(CharacterResource.Scheduler, responses.Scheduler, "scheduler", []),
                Pets = DecodeReadable(CharacterResource.PetEquipment, responses.PetEquipment, "pet-equipment", []),
                Cash = DecodeReadable(CharacterResource.CashItemEquipment, responses.CashItemEquipment, "cashitem-equipment", []),
                responses.IsAdded,
                Potions = responses.Potions is { } potions ? Potion.Of(potions.OfType<string>()) : null,
                HuntingText = DecodeReadable(CharacterResource.Ability, responses.Ability, "ability", [])?.HuntingText,
                Dummy = ReadDummy(responses.Dummy),
                Unreadable = Join(unreadable),
            });
        }));

        app.MapPost("/fragments/equipment", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = CharacterResponses.Read(body);
            var basic = responses.IsPast ? DecodePast(CharacterResource.Basic, responses.Basic) : Decode(CharacterResource.Basic, responses.Basic);
            var gear = responses.IsPast ? DecodePast(CharacterResource.ItemEquipment, responses.ItemEquipment) : Decode(CharacterResource.ItemEquipment, responses.ItemEquipment);
            if (basic is null || gear is null) return EmptyDay("equipment", basic);
            if (gear.Presets.Sum(items => items.Count) > MaxItems) return RefuseTooLarge();
            return new RazorComponentResult<EquipmentPage>(new { Basic = basic, Gear = gear });
        }));

        // 매물의 숫자만 온다. 캡처는 브라우저가 읽고 보내지 않는다.
        app.MapPost("/fragments/listing", (HttpRequest request) => RenderAsync(request, body =>
        {
            var listing = JsonSerializer.Deserialize<Listing>(body, JsonSerializerOptions.Web) ?? throw new JsonException();
            var (grade, reason) = listing.Measure();
            return new RazorComponentResult<ListingGrade>(new { Grade = grade, Reason = reason });
        }));

        // 적은 글자와 켠 도핑, 스탯과 장비만 온다. 누구의 것인지는 오지 않는다.
        app.MapPost("/fragments/dummy-damage", (HttpRequest request) => RenderAsync(request, body =>
        {
            var input = DummyInput.Read(body);
            var state = input.ReadState();
            return new RazorComponentResult<DummyResult>(new { Input = input, State = state, Record = input.Record(state) });
        }));

        app.MapPost("/fragments/symbols", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = CharacterResponses.Read(body);
            var symbols = Decode(CharacterResource.SymbolEquipment, responses.SymbolEquipment);
            if (symbols.Symbols.Count > MaxItems) return RefuseTooLarge();
            return new RazorComponentResult<SymbolsPage>(new
            {
                Basic = Decode(CharacterResource.Basic, responses.Basic),
                Symbols = symbols,
            });
        }));

        app.MapPost("/fragments/hexa", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = CharacterResponses.Read(body);
            List<string> unreadable = [];
            var matrix = DecodeReadable(CharacterResource.HexaMatrix, responses.HexaMatrix, "hexamatrix", unreadable);
            var stat = DecodeReadable(CharacterResource.HexaMatrixStat, responses.HexaMatrixStat, "hexamatrix-stat", unreadable);
            if ((matrix?.Cores.Count ?? 0) + (stat is null ? 0 : stat.ActiveCores.Count + stat.PresetCores.Count) > MaxItems) return RefuseTooLarge();
            return new RazorComponentResult<HexaPage>(new
            {
                Basic = Decode(CharacterResource.Basic, responses.Basic),
                Matrix = matrix,
                Stat = stat,
                Unreadable = Join(unreadable),
            });
        }));

        app.MapPost("/fragments/loadout", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = CharacterResponses.Read(body);
            List<string> unreadable = [];
            var hyper = DecodeReadable(CharacterResource.HyperStat, responses.HyperStat, "hyper-stat", unreadable);
            var ability = DecodeReadable(CharacterResource.Ability, responses.Ability, "ability", unreadable);
            var effect = DecodeReadable(CharacterResource.SetEffect, responses.SetEffect, "set-effect", unreadable);
            var rows = (hyper?.Presets.Sum(preset => preset.Stats.Count) ?? 0) + (ability?.Presets.Sum(preset => preset.Lines.Count) ?? 0) + (effect?.Sets.Sum(set => 1 + set.Active.Count) ?? 0);
            // 공격대의 줄이 너무 많으면 그것만 풀지 못한 것으로 치고 나머지를 그린다.
            var isRaiderTooLong = responses.UnionRaider is { } raider && JsonMarshal.GetRawUtf8Value(raider).Count((byte)'"') > MaxRaiderQuotes;
            var union = new UnionCheck(
                Part(CharacterResource.Union, responses.Union, "union"), Part(CharacterResource.UnionRaider, isRaiderTooLong ? null : responses.UnionRaider, "union-raider"),
                Part(CharacterResource.UnionArtifact, responses.UnionArtifact, "union-artifact"), Part(CharacterResource.UnionChampion, responses.UnionChampion, "union-champion"));
            if (isRaiderTooLong || union.Raider is not null && RowsOf(union) > MaxUnionRows)
            {
                union = union with { Raider = null };
                unreadable.Add("union-raider");
            }
            if (rows > MaxRows || RowsOf(union) > MaxUnionRows) return RefuseTooLarge();
            return new RazorComponentResult<LoadoutPage>(new
            {
                Basic = Decode(CharacterResource.Basic, responses.Basic),
                Loadout = new Loadout(hyper, ability, effect),
                Union = union,
                Unreadable = Join(unreadable),
            });

            UnionPart<T>? Part<T>(CharacterResource<T> resource, JsonElement? response, string name) where T : class =>
                DecodeReadable(resource, response, name, unreadable) is not { } value ? null
                : responses.UnionFetchedAt?.TryGetValue(name, out var at) is true ? new(value, KoreanTime(at)) : throw new JsonException();
        }));

        app.MapPost("/fragments/expiration", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = CharacterResponses.Read(body);
            List<string> unreadable = [];
            var gear = DecodeReadable(CharacterResource.ItemEquipment, responses.ItemEquipment, "item-equipment", unreadable);
            var pets = DecodeReadable(CharacterResource.PetEquipment, responses.PetEquipment, "pet-equipment", unreadable);
            var cash = DecodeReadable(CharacterResource.CashItemEquipment, responses.CashItemEquipment, "cashitem-equipment", unreadable);
            var items = ExpirationItem.Collect(gear, pets, cash);
            if (items.Count > MaxRows) return RefuseTooLarge();
            return new RazorComponentResult<ExpirationPage>(new
            {
                Basic = Decode(CharacterResource.Basic, responses.Basic),
                Items = items,
                HasPetsAndCash = pets is not null && cash is not null,
                Unreadable = Join(unreadable),
            });
        }));

        // 본문은 넥슨 주소의 이름마다 그 응답이다. 받지 못한 것은 없다.
        app.MapPost("/fragments/compare", (HttpRequest request) => RenderAsync(request, body =>
        {
            var pair = JsonSerializer.Deserialize<ComparedResponses>(body, JsonSerializerOptions.Web);
            if (pair is not { Left: { } left, Right: { } right }) throw new JsonException();
            List<string> unreadable = [];
            List<CharacterBasic?> basics = [.. new[] { left, right }.Select((responses, side) => DecodeReadable(CharacterResource.Basic, responses.Basic ?? throw new JsonException(), $"{side}.basic", unreadable))];
            // 그릴 수 없다. 어느 것 때문인지만 알린다.
            if (unreadable.Count > 0) return Results.Content($"<div class=\"compare-result\" data-unreadable=\"{Join(unreadable)}\"></div>", "text/html; charset=utf-8");
            var characters = new[] { left, right }.Select((responses, side) => new ComparedCharacter(
                basics[side]!,
                DecodeReadable(CharacterResource.Stat, responses.Stat, $"{side}.stat", unreadable),
                DecodeReadable(CharacterResource.ItemEquipment, responses.ItemEquipment, $"{side}.item-equipment", unreadable),
                DecodeReadable(CharacterResource.HexaMatrix, responses.HexaMatrix, $"{side}.hexamatrix", unreadable))).ToList();
            if (characters.Any(character => (character.Gear?.Presets.Sum(items => items.Count) ?? 0) + (character.Hexa?.Cores.Count ?? 0) > MaxItems)) return RefuseTooLarge();
            return new RazorComponentResult<CompareResult>(new { Comparison = CharacterComparison.Of(characters[0], characters[1]), Left = characters[0].Basic.Name, Right = characters[1].Basic.Name, Unreadable = Join(unreadable) });
        }));

        app.MapPost("/fragments/news", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(body) ?? throw new JsonException();
            var now = DateTimeOffset.UtcNow;
            List<string> unreadable = [];
            // 지난번에 본 가장 늦은 등록 시각. 처음이거나 배포 전부터 열려 있던 창이면 없고, 그러면 새 글로 표시하지 않는다.
            var seen = responses.GetValueOrDefault("seen");
            List<(NoticeSection, IReadOnlyList<NoticeRow>?, DateTimeOffset?)> cards = [];
            foreach (var section in NoticeSection.All)
            {
                var list = DecodeReadable(Endpoint.Notices(section), responses.TryGetValue(section.Name, out var json) ? json : null, section.Name, unreadable);
                var rows = list?.Rows(now, seen.ValueKind == JsonValueKind.Object && seen.TryGetProperty(section.Name, out var last) && last.ValueKind == JsonValueKind.String && last.TryGetDateTimeOffset(out var at) ? at : null);
                if (rows?.Count > MaxRows) return RefuseTooLarge();
                cards.Add((section, rows, list?.Latest));
            }
            return new RazorComponentResult<NewsPage>(new { Cards = cards, Unreadable = Join(unreadable) });
        }));

        // 캐릭터마다 일정과 그것을 받은 시각만 온다. 이름은 브라우저가 채우고, 줄은 온 차례대로 돌려준다.
        app.MapPost("/fragments/weekly-boss", (HttpRequest request) => RenderAsync(request, body =>
        {
            var received = JsonSerializer.Deserialize<WeeklyBossResponses>(body);
            if (received is not { Schedules: { } schedules }) throw new JsonException();
            if (schedules.Count > MaxRows) return RefuseTooLarge();
            var now = KoreanTime(received.Now);
            return new RazorComponentResult<WeeklyBossRows>(new { Rows = schedules.Select(schedule => Row(schedule, now)).ToList() });
        }));

        app.MapPost("/fragments/scheduler", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = CharacterResponses.Read(body);
            List<string> unreadable = [];
            var basic = Decode(CharacterResource.Basic, responses.Basic);
            var scheduler = responses.IsAdded ? BossTable.Schedule : DecodeReadable(CharacterResource.Scheduler, responses.Scheduler, "scheduler", unreadable);
            if (scheduler is not null && scheduler.Daily.Count + scheduler.Weekly.Count + scheduler.Boss.Count > MaxRows) return RefuseTooLarge();
            // 접속하지 않은 캐릭터는 스탯이 비어 온다. 보스컷만 빼고 일정은 그린다.
            var stat = DecodeReadable(CharacterResource.Stat, responses.Stat, "stat", unreadable);
            var fetchedAt = responses.Stat is null ? default : KoreanTime(responses.StatFetchedAt ?? throw new JsonException());
            // 장비와 어빌리티는 다른 탭에서 받아 두었을 때만 온다. 풀리지 않는다는 것은 그 탭이 이미 알렸다.
            var gear = DecodeReadable(CharacterResource.ItemEquipment, responses.ItemEquipment, "item-equipment", []);
            var cut = CombatState.From(basic, stat, gear) is { } state ? new BossCutModel(BossTable.Current, state, basic.Job, fetchedAt, GameDate.Containing(DateTimeOffset.UtcNow)) : null;
            var picked = cut is { CanPickPotions: true } && responses.Potions is { } ids ? Potion.Of(ids.OfType<string>()) : null;
            return new RazorComponentResult<SchedulerPage>(new
            {
                Basic = basic,
                Scheduler = scheduler,
                responses.IsAdded,
                Cut = picked is null ? cut : cut?.With(picked),
                Picked = picked,
                HuntingText = DecodeReadable(CharacterResource.Ability, responses.Ability, "ability", [])?.HuntingText,
                Unreadable = Join(unreadable),
            });
        }));

        app.MapPost("/fragments/growth", (HttpRequest request) => RenderAsync(request, body =>
        {
            var basic = Decode(CharacterResource.Basic, CharacterResponses.Read(body).Basic);
            return new RazorComponentResult<GrowthPage>(new
            {
                Basic = basic,
                Model = GrowthModel.Read(body, basic.CreatedOn, GameDate.LatestRecorded(DateTimeOffset.UtcNow)),
            });
        }));

        app.MapPost("/fragments/history", (HttpRequest request) => RenderAsync(request, body =>
        {
            var basic = Decode(CharacterResource.Basic, CharacterResponses.Read(body).Basic);
            if (HistoryModel.Read(body, GameDate.LatestRecorded(DateTimeOffset.UtcNow)) is not { } model) return RefuseTooLarge();
            return new RazorComponentResult<HistoryPage>(new { Basic = basic, Model = model });
        }, MaxRecordsBody, MaxRecordsObjects, MaxRecordsEscapes, LargeGate));

        // 기록 탭에서 고른 두 날만 온다. 누구의 것인지는 오지 않는다.
        app.MapPost("/fragments/history-between", (HttpRequest request) => RenderAsync(request, body =>
            HistoryModel.Compare(body, GameDate.LatestRecorded(DateTimeOffset.UtcNow)) is { } days
                ? new RazorComponentResult<HistoryBetween>(new { Days = days })
                : RefuseTooLarge()));

        app.MapSkillFragments();
    }

    /// <summary>저장해 둔 것이 깨졌으면 없는 것으로 친다. 그 때문에 개요를 못 여는 일이 없어야 한다.</summary>
    private static OverviewPage.Measured? ReadDummy(JsonElement? json)
    {
        try
        {
            return json is { } value && DummyInput.Read(JsonMarshal.GetRawUtf8Value(value)) is var input && GameDate.Parse(input.Date ?? "") is { } day && input.Record(input.ReadState()) is { } record
                ? new(record, day, input.PickedPotions)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <param name="gate">있으면 풀고 그리는 것을 하나씩 한다.</param>
    internal static async Task<IResult> RenderAsync(HttpRequest request, Func<byte[], IResult> render, int maxBody = MaxBody, int maxObjects = MaxObjects, int maxEscapes = MaxEscapes, SemaphoreSlim? gate = null)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        // 다른 사이트가 폼으로 보낼 수 없는 형식만 받는다.
        if (!request.HasJsonContentType()) return Refuse(StatusCodes.Status415UnsupportedMediaType, "JSON 만 받습니다.");

        try
        {
            if (await ReadBodyAsync(request, maxBody) is not { } body || body.AsSpan().Count((byte)'{') > maxObjects || body.AsSpan().CountAny("+&<>'\\"u8) > maxEscapes) return RefuseTooLarge();
            return gate is null ? render(body) : await DrawAsync(gate, request.HttpContext, () => render(body));
        }
        // 압축이 깨졌으면 InvalidDataException 이다.
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            return Refuse(StatusCodes.Status400BadRequest, "응답을 해석하지 못했습니다.");
        }
    }

    /// <summary>차례를 기다려 메모리에 그려 둔다. 보내는 동안은 막지 않아, 받는 것이 느린 사람을 다른 사람이 기다리지 않는다.</summary>
    private static async Task<IResult> DrawAsync(SemaphoreSlim gate, HttpContext context, Func<IResult> render)
    {
        var response = context.Response;
        var body = response.Body;
        var html = new MemoryStream();
        await gate.WaitAsync(context.RequestAborted);
        try
        {
            response.Body = html;
            await render().ExecuteAsync(context);
        }
        finally
        {
            response.Body = body;
            gate.Release();
        }
        return Results.Bytes(html.GetBuffer().AsMemory(0, (int)html.Length), response.ContentType);
    }

    /// <summary>압축해 보내면 푼 것을 센다. 푸는 만큼만 읽어, 작게 압축한 큰 본문도 한도에서 멈춘다. 너무 크면 null.</summary>
    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, int maxBody)
    {
        if (request.ContentLength > maxBody) return null;
        var read = await request.BodyReader.ReadAtLeastAsync(maxBody + 1, request.HttpContext.RequestAborted);
        var body = read.Buffer.Length > maxBody ? null : read.Buffer.ToArray();
        request.BodyReader.AdvanceTo(read.Buffer.End);
        return body;
    }

    internal static IResult RefuseTooLarge() => Refuse(StatusCodes.Status413PayloadTooLarge, "응답이 너무 큽니다.");

    private static IResult Refuse(int status, string reason) => Results.Text(reason, statusCode: status);

    private static int RowsOf(UnionCheck union) =>
        new[] { union.Raider?.Value.Stats, union.Artifact?.Value.Effects }.Sum(presets => presets?.Shown.Sum(preset => preset.Effects.Count) ?? 0)
        + (union.Raider?.Value.Members.Count ?? 0) + (union.Champion?.Value.Badges.Count ?? 0);

    private static WeeklyBossRows.Row Row(WeeklyBossResponses.Schedule? schedule, DateTimeOffset now)
    {
        if (schedule is null) throw new JsonException();
        List<string> unreadable = [];
        var scheduler = DecodeReadable(CharacterResource.Scheduler, schedule.Scheduler, "scheduler", unreadable);
        var fetchedAt = scheduler is null ? default : KoreanTime(schedule.FetchedAt ?? throw new JsonException());
        var isUnreadable = unreadable.Count > 0;
        return new(WeeklyBossStatus.From(scheduler, fetchedAt, now, isUnreadable ? WeeklyBossAttempt.Failed : schedule.Attempt), scheduler is { IsEmpty: true } or { IsReduced: true }, isUnreadable);
    }

    /// <summary>보스컷은 넘긴 시간대 그대로 적는다. 달력의 양 끝은 시간대나 주의 시작으로 옮기면 넘친다.</summary>
    private static DateTimeOffset KoreanTime(DateTimeOffset time) =>
        time.Year is > 1 and < 9999 ? time.ToOffset(TimeSpan.FromHours(9)) : throw new JsonException();

    internal static T Decode<T>(CharacterResource<T> resource, JsonElement? response) where T : class =>
        DecodeOptional(Of(resource), response) ?? throw new JsonException();

    /// <summary>식별자는 요청 주소를 만들 때만 쓰여 비워 둔다.</summary>
    private static Endpoint<T> Of<T>(CharacterResource<T> resource) => Endpoint.Character(resource, "");

    private static T? DecodeOptional<T>(Endpoint<T> endpoint, JsonElement? response) where T : class =>
        response is { } json ? endpoint.Decode(JsonMarshal.GetRawUtf8Value(json).ToArray()) : null;

    /// <summary>풀리지 않으면 이름을 적고 없는 것으로 친다. 하나 때문에 조각 전체를 버리지 않는다. 적은 이름은 조각 뿌리의 data-unreadable 로 돌려준다.</summary>
    internal static T? DecodeReadable<T>(CharacterResource<T> resource, JsonElement? response, string name, List<string> unreadable) where T : class =>
        DecodeReadable(Of(resource), response, name, unreadable);

    private static T? DecodeReadable<T>(Endpoint<T> endpoint, JsonElement? response, string name, List<string> unreadable) where T : class
    {
        try
        {
            return DecodeOptional(endpoint, response);
        }
        catch (JsonException)
        {
            unreadable.Add(name);
            return null;
        }
    }

    /// <summary>지난 날의 응답. 값이 비어 온 날은 풀리지 않아, 데스크톱처럼 없는 것으로 친다.</summary>
    private static T? DecodePast<T>(CharacterResource<T> resource, JsonElement? response) where T : class => DecodeReadable(resource, response, "", []);

    private static RazorComponentResult<EmptyDayPage> EmptyDay(string page, CharacterBasic? basic) => new(new { Page = page, Basic = basic });

    private static string? Join(List<string> unreadable) => unreadable.Count > 0 ? string.Join(' ', unreadable) : null;

    /// <summary>주간 보스에서 보는 캐릭터들의 일정.</summary>
    private sealed class WeeklyBossResponses
    {
        /// <summary>브라우저의 지금. 받은 시각과 같은 시계로 견준다.</summary>
        [JsonPropertyName("now")]
        public required DateTimeOffset Now { get; init; }

        [JsonPropertyName("schedules")]
        public IReadOnlyList<Schedule?>? Schedules { get; init; }

        internal sealed class Schedule
        {
            /// <summary>넥슨의 응답. 받은 적이 없으면 없다.</summary>
            [JsonPropertyName("scheduler")]
            public JsonElement? Scheduler { get; init; }

            [JsonPropertyName("fetched-at")]
            public DateTimeOffset? FetchedAt { get; init; }

            [JsonPropertyName("attempt"), JsonConverter(typeof(JsonStringEnumConverter<WeeklyBossAttempt>))]
            public WeeklyBossAttempt Attempt { get; init; }
        }
    }

    /// <summary>브라우저가 지금까지 받은 넥슨 응답. 이름은 넥슨의 주소와 같다.</summary>
    private sealed record ComparedResponses(CharacterResponses? Left, CharacterResponses? Right);

    internal sealed class CharacterResponses
    {
        /// <summary>지난 하루의 개요나 장비다. 그날의 응답만 들어 있다.</summary>
        [JsonPropertyName("is-past")]
        public bool IsPast { get; init; }

        /// <summary>닉네임으로 추가한 캐릭터라 일정이 오지 않는다.</summary>
        [JsonPropertyName("is-added")]
        public bool IsAdded { get; init; }

        public JsonElement? Basic { get; init; }
        public JsonElement? Stat { get; init; }

        [JsonPropertyName("item-equipment")]
        public JsonElement? ItemEquipment { get; init; }

        [JsonPropertyName("symbol-equipment")]
        public JsonElement? SymbolEquipment { get; init; }

        public JsonElement? HexaMatrix { get; init; }

        [JsonPropertyName("hexamatrix-stat")]
        public JsonElement? HexaMatrixStat { get; init; }

        [JsonPropertyName("hyper-stat")]
        public JsonElement? HyperStat { get; init; }

        public JsonElement? Ability { get; init; }

        [JsonPropertyName("set-effect")]
        public JsonElement? SetEffect { get; init; }

        /// <summary>유니온 넷은 브라우저가 화면에 쓰는 것만 골라 보낸다(union.js).</summary>
        public JsonElement? Union { get; init; }

        [JsonPropertyName("union-raider")]
        public JsonElement? UnionRaider { get; init; }

        [JsonPropertyName("union-artifact")]
        public JsonElement? UnionArtifact { get; init; }

        [JsonPropertyName("union-champion")]
        public JsonElement? UnionChampion { get; init; }

        /// <summary>브라우저가 유니온을 하나하나 받은 시각.</summary>
        [JsonPropertyName("union-fetched-at")]
        public IReadOnlyDictionary<string, DateTimeOffset>? UnionFetchedAt { get; init; }

        public JsonElement? Scheduler { get; init; }

        /// <summary>브라우저가 스탯을 받은 시각. 넥슨의 응답이 아니다.</summary>
        [JsonPropertyName("stat-fetched-at")]
        public DateTimeOffset? StatFetchedAt { get; init; }

        /// <summary>보스컷에서 켠 물약의 이름. 브라우저가 고른 것이고 넥슨의 응답이 아니다. 보내지 않으면 흙도핑으로 보인다.</summary>
        public IReadOnlyList<string?>? Potions { get; init; }

        /// <summary>이 캐릭터의 허수딜 기록(<see cref="DummyInput"/>). 개요에만 온다.</summary>
        public JsonElement? Dummy { get; init; }

        [JsonPropertyName("pet-equipment")]
        public JsonElement? PetEquipment { get; init; }

        [JsonPropertyName("cashitem-equipment")]
        public JsonElement? CashItemEquipment { get; init; }

        public static CharacterResponses Read(byte[] body) =>
            JsonSerializer.Deserialize<CharacterResponses>(body, JsonSerializerOptions.Web) ?? throw new JsonException();
    }
}
