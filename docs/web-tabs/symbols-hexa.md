# 심볼 탭과 HEXA 탭 (웹)

데스크톱의 심볼 탭(`Hexa/SymbolsView.axaml`)과 HEXA 탭(`Hexa/HexaView.axaml`)을 웹으로 옮길 때 필요한 것이다. 2026-12-24 의 `main` 과 웹 틀(개요, 장비)을 보고 적었다. 코드와 어긋나면 코드가 맞다. 다른 탭과 함께 쓰는 것은 [common.md](common.md)에 있고 먼저 들어가 있다고 본다.

모두 만들었다. 8절의 브라우저로 볼 것은 `e2e.mjs` 가 본다.

- 앱의 파일은 `windows/MapleDock.App/`, 웹의 파일은 `web/MapleDock.Web/` 을 뺀 경로로 적는다.
- 여기에 옮긴 코드는 지어낸 응답으로 시험 삼아 만들어 빌드하고, 창 없는 Chrome 에서 돌려 봤다. 돌려 보지 않은 것은 그렇게 적었다.
- 두 탭 모두 보기만 하는 화면이다. 데스크톱에 고르기·검색·펼치기가 없으므로 웹에도 두지 않는다.

## 1. 넥슨 API

| 탭 | 부르는 것 (차례) | 처음 열 때 | 다시 열 때 | 새로고침 |
|---|---|---|---|---|
| 심볼 | `character/symbol-equipment` | 1건 | 0건 | 0~1건 |
| HEXA | `character/hexamatrix`, `character/hexamatrix-stat` | 2건 | 못 받은 것만 | 0~2건 |

- 새로고침은 받은 지 15분이 지난 것만 부른다.
- 매개변수는 `ocid` 뿐이고 `date` 는 넣지 않는다.
- `basic` 은 배너와 경험치 바가 쓴다. 개요에서 받지 못했을 때만 함께 받는다(+1).
- 레벨이 낮아도 부른다. 데스크톱도 탭에서는 레벨로 거르지 않는다.
- 심볼과 `hexamatrix` 를 받으면 개요의 점검과 요약이 달라진다. 넥슨은 다시 부르지 않고 개요 조각만 다시 받는다(5절).

## 2. 서버 조각

이름은 넥슨 주소의 끝과 같고 값은 응답 원문이다. 공개 명세에 따르면 이 응답들에는 `ocid` 나 계정 식별자가 없다.

| 조각 | 본문 | 꼭 있어야 하는 것 | 돌려주는 것 |
|---|---|---|---|
| `POST /fragments/symbols` | `{"basic":{}, "symbol-equipment":{}}` | 둘 다. 없거나 풀리지 않으면 400 | `<div class="page-content" data-page="symbols">` |
| `POST /fragments/hexa` | `{"basic":{}, "hexamatrix":{}, "hexamatrix-stat":{}}` | `basic` | `<div class="page-content" data-page="hexa">` |

- HEXA 의 둘 가운데 풀리지 않는 것은 없는 것으로 치고 나머지를 그린다. 이름은 `data-unreadable` 에 적는다(공용의 `DecodeReadable`).
- `{}`, 목록이 null 이거나 빈 배열인 것은 풀리는 빈 값이다. 응답이 통째로 `null` 이면 서버는 보내지 않은 것과 가리지 못해 `data-unreadable` 도 붙지 않는다(확인). 그래서 `callNexon` 이 먼저 거른다.
- `Fragments.MaxItems`(300)를 심볼 수와, 코어·적용 중인 스탯·프리셋 스탯을 더한 수에도 걸어 넘으면 413 으로 돌려준다. 막지 않으면 빈 심볼 약 5,000개가 든 본문이 3.2MB 의 HTML 이 된다(잰 값).
- 그 밖의 제한과 오류는 지금의 `RenderAsync` 그대로다. 넉넉하게 지어낸 자료(심볼 20개, 코어 30개)로 본문은 28KB 와 17KB, 묶음은 23개와 170개, 돌려주는 HTML 은 20KB 아래였다. 상한을 올릴 까닭이 없다.

```csharp
// Fragments.cs. CharacterResponses 에 SymbolEquipment, HexaMatrix, HexaMatrixStat 을 더한다.
var unreadable = new List<string>();
return new RazorComponentResult<HexaPage>(new
{
    Basic = Decode(CharacterResource.Basic, responses.Basic),
    Matrix = DecodeReadable(CharacterResource.HexaMatrix, responses.HexaMatrix, "hexamatrix", unreadable),
    Stat = DecodeReadable(CharacterResource.HexaMatrixStat, responses.HexaMatrixStat, "hexamatrix-stat", unreadable),
    Unreadable = unreadable.Count > 0 ? string.Join(' ', unreadable) : null,
});
```

## 3. 파일

**그대로 쓰는 것**

| 어디 | 무엇 |
|---|---|
| Core | `SymbolEquipment`, `HexaMatrix`, `HexaMatrixStat`, `DiagnosticItem.Evaluate`, `CharacterSummaryText.Make` |
| 앱 (Compile Link) | `Hexa/SymbolsModel.cs`. 구역 나눔, 합계, 줄인 이름, 스탯 글, 퍼센트가 모두 여기 있다 |
| 앱 (DesktopAsset) | `Assets/Menu/symbols.png`, `Assets/Menu/hexa.png` |
| 웹 | `CharacterBanner`(얇은 것), `ExperienceBar`, `Guide`, `Gauge`, `NexonImage.Address`, `app.css` 의 `.scroll`·`.panel` |

`SymbolsModel` 은 `internal` 이라 화면의 파라미터로 받을 수 없다. Core 의 `SymbolEquipment` 를 받아 안에서 만든다(`@using MapleDock.App.Hexa`).

`Hexa/HexaModel.cs` 는 `HexaCoreCardModel` 이 Avalonia 붓(`IBrush`)을 들고 있어 연결할 수 없다. 코어 묶기는 Core 의 `HexaMatrix.GroupCores` 를 함께 쓰고, 나머지 규칙은 `HexaPage.razor` 에 다시 적는다.

**새로 쓰는 것**

- `Components/SymbolsPage.razor`, `Components/HexaPage.razor`
- `web/MapleDock.Web.Tests/SymbolsHexaTests.cs`
- `character.css` 의 한 토막

두 탭만의 스크립트는 없다.

## 4. 화면

위에서부터 얇은 배너, 스크롤 영역, 경험치 바다. 치수는 axaml 의 값이고, 여기에는 그것만 봐서는 알기 어려운 것을 적는다.

### 심볼

- 구역은 어센틱심볼, 아케인심볼 차례이고 없는 쪽은 구역째 뺀다. 개요의 요약은 아케인포스가 먼저라 차례가 반대다. 데스크톱도 그렇다.
- 필요한 성장치가 0 이면 막대가 가득 차고 `최대 레벨` 만 적는다. 퍼센트는 반올림하되 다 차기 전에는 99% 까지만 적는다. 성장치를 다 채웠으면 퍼센트 대신 `지금 올릴 수 있음` 을 `--gain` 색으로 적는다.
- 부가 효과는 글에 적힌 레벨에 닿았으면 본문 색, 아니면 `secondary` 다. 가리는 규칙은 Core 의 `EquippedSymbol.HasOtherEffect` 에 있다.
- 그림을 못 받거나 넥슨 주소가 아니면 빈 칸이 남는다.
- 막대 아래의 `성장 …` 은 axaml 에 `muted` 라고 적혀 있지만 카드 안에서는 `secondary` 색이다.

```razor
<li class="panel tile symbol">
    <div class="symbol-head">
        <span class="symbol-icon">@if (NexonImage.Address(symbol.Icon) is { } icon) { <img src="@icon" alt="" width="40" height="40" loading="lazy"> }</span>
        <div class="symbol-text"><strong class="tile-name">@symbol.DisplayName</strong><span class="secondary number">@symbol.LevelForceText</span></div>
    </div>
    @if (symbol.HasStats)
    {
        <p class="symbol-stats secondary number">@symbol.StatText</p>
    }
    @if (symbol.ShowsOtherEffect)
    {
        <p class="symbol-effect @(symbol.HasOtherEffect ? null : "secondary")">@symbol.OtherEffect</p>
    }
    <div class="tile-growth secondary number">
        <Gauge Value="symbol.Progress" />
        <div class="tile-line"><span>@symbol.ProgressText</span><span class="@(symbol.CanLevelUp ? "ready" : null)">@symbol.StateText</span></div>
    </div>
</li>
```

스크롤 영역과 구역의 뼈대는 아래 HEXA 와 같다. 구역의 오른쪽은 `ForceText` 다.

### HEXA

- 차례는 지금까지 쓴 솔 에르다(2026-12-27), 적용 중인 HEXA 스탯, 코어 구역들, 프리셋 HEXA 스탯이다. 비어 있는 구역은 없다. 쓴 솔 에르다의 셈과 글은 Core 의 `HexaSpending` 에 있고 코어가 없으면 두지 않는다.
- 코어 구역의 차례는 정해져 있고 모르는 종류는 맨 뒤 `기타` 에 모은다. 구역 안은 응답 차례다.
- 30 이상이면 레벨 글자와 막대가 `--star`, 아니면 `--maple` 이다. 막대는 30 에서 가득 찬다. 이벤트 레벨(`hexa_core_event_level`)은 제 레벨과 더하지 않고 따로 적으며, 막대와 만렙은 높은 쪽을 본다. 이 규칙과 글은 Core 의 `HexaCore` 에 있다.
- HEXA 스탯의 제목은 응답의 항목 이름(`character_hexa_stat_core`, `_2`~`_4`)에서 읽은 번호로 `HEXA 스탯 I`~`IV` 이고, 프리셋은 `HEXA 스탯 I · 프리셋 1` 이다. `slot_id` 는 코어 안의 칸이라 코어마다 0부터다. 1 을 더해 프리셋 번호로 적는데, 게임의 번호와 같은지는 보지 못했다. 이름이 빈 프리셋은 뺀다. 글은 Core 의 `HexaStatCore` 에 있다. 등급이 0 이면 적지 않고, 이름이 빈 부가 스탯은 줄을 두지 않는다.
- 연결된 스킬(`linked_skill`)은 데스크톱이 보이지 않으므로 두지 않는다.

```razor
@* 규칙은 데스크톱의 HexaModel.cs 와 같다. 그 파일은 Avalonia 의 붓에 기대어 그대로 쓰지 못한다. *@
<div class="page-content" data-page="hexa" data-unreadable="@Unreadable">
    <CharacterBanner Basic="Basic" />
    @if (Matrix is { Cores.Count: > 0 } || Stat is { ActiveCores.Count: > 0 } or { PresetCores.Count: > 0 })
    {
        <div class="scroll" tabindex="0" role="group" aria-label="HEXA">
            <div class="sections">
                @StatSection("적용 중인 HEXA 스탯", Stat?.ActiveCores, core => core.Title)
                @foreach (var group in Matrix?.GroupCores() ?? [])
                {
                    <section>
                        <div class="tile-line"><h3>@group.Title</h3><span class="secondary number">@(group.Cores.Count)개</span></div>
                        <ul class="tile-list">
                            @foreach (var core in group.Cores)
                            {
                                <li class="panel tile">
                                    <div class="tile-line tile-head">
                                        <span class="tile-name" title="@core.Name">@core.Name</span>
                                        <span class="tile-level number @(core.IsMaxed ? "maxed" : null)">@core.LevelText</span>
                                    </div>
                                    <Gauge Value="core.Progress" IsMaxed="core.IsMaxed" />
                                </li>
                            }
                        </ul>
                    </section>
                }
                @StatSection("프리셋 HEXA 스탯", Stat?.PresetCores, core => core.PresetTitle)
            </div>
        </div>
    }
    else
    {
        <Guide Title="@(Matrix is null || Stat is null ? "아직 불러온 HEXA 정보가 없습니다" : "활성화된 HEXA 코어가 없습니다")" />
    }
    <ExperienceBar Basic="Basic" />
</div>

@code {
    [Parameter, EditorRequired]
    public required CharacterBasic Basic { get; set; }

    /// <summary>받지 못했으면 null.</summary>
    [Parameter]
    public HexaMatrix? Matrix { get; set; }

    /// <summary>받지 못했으면 null.</summary>
    [Parameter]
    public HexaMatrixStat? Stat { get; set; }

    /// <summary>풀지 못한 응답의 이름. 브라우저가 알림 띠에 알린다.</summary>
    [Parameter]
    public string? Unreadable { get; set; }

    private static RenderFragment? StatSection(string title, IReadOnlyList<HexaStatCore>? cores, Func<HexaStatCore, string> titleOf) => cores is not { Count: > 0 } ? null :
        @<section>
            <h3>@title</h3>
            <ul class="tile-list">
                @foreach (var core in cores)
                {
                    <li class="panel tile hexa-stat">
                        <div class="tile-line">
                            <h4>@titleOf(core)</h4>
                            @if (core.StatGrade > 0)
                            {
                                <span class="stat-grade secondary">등급 @core.StatGrade</span>
                            }
                        </div>
                        <dl>
                            @Line($"메인 · {core.MainStatName}", core.MainStatLevel)
                            @if (core.SubStatName1.Length > 0)
                            {
                                @Line($"부가 · {core.SubStatName1}", core.SubStatLevel1)
                            }
                            @if (core.SubStatName2.Length > 0)
                            {
                                @Line($"부가 · {core.SubStatName2}", core.SubStatLevel2)
                            }
                        </dl>
                    </li>
                }
            </ul>
        </section>;

    private static RenderFragment Line(string label, int level) =>
        @<div class="tile-line"><dt class="tile-name secondary">@label</dt><dd class="number">Lv. @level</dd></div>;
}
```

### 막대

공용의 `Gauge.razor` 에 `IsMaxed`(선택, `bool`)를 더해 `svg` 의 클래스를 `gauge @(IsMaxed ? "maxed" : null)` 로 한다. 심볼은 쓰지 않는다.

### CSS

`.notices` 앞에 넣는다.

```css
/* 심볼과 HEXA */
.sections, .sections section { display: grid; grid-template-columns: minmax(0, 1fr); gap: 24px; }
.sections section { gap: 12px; }
.tile-line { display: flex; align-items: baseline; justify-content: space-between; gap: 12px; }
.tile-line > :last-child:not(:first-child) { flex: none; }
/* 폭이 남아도 카드를 늘리지 않는다. */
.tile-list { display: flex; flex-wrap: wrap; gap: 12px; }
.tile { display: grid; grid-template-columns: minmax(0, 1fr); align-content: start; gap: 8px; width: 250px; }
.tile-name { min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.symbol { gap: 10px; }
.symbol-head { display: grid; grid-template-columns: 52px minmax(0, 1fr); align-items: center; gap: 12px; }
.symbol-icon { display: grid; place-items: center; height: 52px; border: 1px solid var(--line); border-radius: 8px; background: var(--background); }
.symbol-icon img { object-fit: contain; image-rendering: pixelated; }
.symbol-text { display: grid; grid-template-columns: minmax(0, 1fr); gap: 3px; }
.symbol-text .number, .symbol-stats, .symbol-effect, .stat-grade { font-size: 12px; }
.tile-growth { display: grid; gap: 4px; font-size: 11px; }
.tile-growth .ready { color: var(--gain); }
.tile-head { gap: 8px; font-weight: 500; }
.tile-level { color: var(--maple); font-weight: 400; }
.tile-level.maxed { color: var(--star); }
.hexa-stat { width: 280px; }
.hexa-stat dl { display: grid; grid-template-columns: minmax(0, 1fr); gap: 6px; padding-top: 8px; border-top: 1px solid var(--line); }
.gauge.maxed .fill { fill: var(--star); }
```

파일 맨 뒤의 700px 묶음 안에 넣는다. 순서로 이기므로 앞에 두면 안 된다.

```css
    /* 한 칸짜리 카드 옆이 비지 않게 폭을 채운다. 도구 설명을 볼 수 없으니 이름은 줄을 바꿔 다 보인다. */
    .tile-list { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(250px, 100%), 1fr)); }
    .tile { width: auto; }
    .tile-name { white-space: normal; }
```

- 스탯 카드의 `등급` 에 `.grade` 를 쓰지 않는다. 장비 탭이 잠재능력 등급에 쓰는 이름이라 글자 크기가 함께 바뀐다.
- 색은 `:root` 의 변수만 쓴다. 값을 직접 적으면 `색이_데스크톱과_같다` 가 실패한다.
- 카드는 남는 폭으로 늘어나지 않는다. 오른쪽이 비는 것이 데스크톱의 모습이고, 구역 오른쪽의 합계와 개수는 카드가 아니라 내용 폭의 끝에 붙는다.
- 카드 높이는 정하지 않는다. Mac Chrome 에서 심볼 141, 코어 63, 스탯(세 줄) 129 가 나왔다. 데스크톱의 그림에서는 144, 63, 129 였다. 심볼의 차이는 글꼴의 줄 높이다(추측).

## 5. 다른 탭과 함께 만지는 파일

받기, 일부 실패, 안내 문구, 개요 다시 그리기, 탭 줄은 [common.md](common.md)에 있다. 이 탭들이 더하는 것만 적는다.

| 파일 | 더할 것 |
|---|---|
| `character.js` | `PAGES` 에 아래 둘. 개요의 `extras` 에 `symbol-equipment`, `hexamatrix` |
| `Home.razor` | `Pages` 의 장비(스킬이 있으면 스킬) 다음에 심볼, HEXA |
| `Fragments.cs` | 조각 둘. `/fragments/overview` 가 `symbol-equipment` 와 `hexamatrix` 도 받는다. `hexamatrix-stat` 은 점검과 요약에 쓰이지 않는다 |
| `OverviewPage.razor` | 둘을 받아 `Evaluate` 와 `Make` 에 넘긴다 |
| `Gauge.razor` | `IsMaxed` |
| `MapleDock.Web.csproj` | `Compile Include` 에 `Hexa/SymbolsModel.cs`, `DesktopAsset` 에 `Menu/symbols.png` 와 `Menu/hexa.png` |
| `web/Dockerfile.dockerignore` | `!windows/MapleDock.App/Hexa/SymbolsModel.cs` |
| `.github/workflows/web.yml` | `paths` 두 곳에 `windows/MapleDock.App/Hexa/SymbolsModel.cs` |

```js
    symbols: { calls: ["symbol-equipment"] },
    hexa: { calls: ["hexamatrix", "hexamatrix-stat"], optional: ["hexamatrix", "hexamatrix-stat"] },
```

**문서** [design.md](../design.md) 의 웹 절에서 "탭은 개요와 장비뿐이다"를 고친다. [status.md](../status.md) 의 웹이 그대로 쓰는 파일에 `Hexa/SymbolsModel.cs` 와 메뉴 그림 둘을, 옮겨 적은 규칙에 `Hexa/HexaModel.cs` 를 더한다. `web/README.md` 의 첫 줄도 개요와 장비만 적고 있다.

## 6. 비었을 때와 일부 실패

| 때 | 보이는 것 |
|---|---|
| 새로고침 중 | 보던 화면 그대로, 버튼은 "불러오는 중" |
| 심볼이 빈 값 | 얇은 배너, "장착한 심볼이 없습니다", 경험치 바 |
| HEXA 둘 다 빈 값 | 얇은 배너, "활성화된 HEXA 코어가 없습니다", 경험치 바 |
| 심볼을 못 받았거나 풀리지 않음 | "아직 불러온 심볼이 없습니다"와 알림 띠 |
| HEXA 하나만 `OPENAPI00004`·`00009` | 온 쪽의 구역만, 알림 띠에 그 오류 |
| HEXA 하나만 왔는데 그것도 빈 값 | "아직 불러온 HEXA 정보가 없습니다"와 알림 띠. 없다고 단정하지 않는다 |
| HEXA 하나가 풀리지 않음 | 처음이면 풀린 쪽만, 앞서 받은 값이 있으면 그것과 함께. 알림 띠에 "응답을 해석하지 못했습니다." |
| 한도·점검·네트워크 오류 | 먼저 온 것이 있으면 그것을 보이고 알림 띠 |
| 새로고침이 실패 | 보던 화면과 조회 시각이 남고 알림 띠 |
| 네트워크가 끊겼고 이 캐릭터의 것을 하나도 받지 못함 | 지금 틀의 "연결하지 못했습니다"와 "다시 받기" |

- 풀리지 않은 것은 받지 않은 것으로 쳐서, 탭을 다시 열면 그것만 다시 받는다.
- 접속하지 않은 캐릭터는 빈 값으로 올 수 있다([design.md](../design.md)). 웹만의 안내를 더하지 않고 빈 화면의 문구를 쓴다.
- 다른 탭에 다녀와도 화면과 스크롤 자리가 남는다. 뒤에서 다시 그린 개요도 보던 자리를 적어 두었다가 열 때 되돌린다.

## 7. 360px 과 접근성

- 360 에서 카드는 한 칸 328 로 폭을 채운다. 700 바로 아래에서는 두 칸이다. 360, 699, 701, 1040, 1200 폭에서 가로로 넘치지 않았다.
- 700 아래에서는 이름이 말줄임 대신 줄을 바꾼다. 손가락으로는 도구 설명을 볼 수 없다.
- 누를 것이 없는 화면이라 스크롤 영역에 `tabindex="0"` 과 이름을 두어 키보드로 밀 수 있게 한다.
- 제목은 캐릭터 이름(h2), 구역(h3), HEXA 스탯의 이름(h4)이다. 카드는 목록이고 스탯은 `dl` 이다.
- 아이콘은 `alt=""`, 막대는 `aria-hidden` 이다. 같은 내용이 글자로 있고, 만렙도 색만이 아니라 "최대 레벨", "Lv. 30" 으로 안다.

## 8. 시험

`SymbolsHexaTests.cs`. 두 탭의 자료는 `Fixtures` 에 없다. 시험 안에 지어 적는다. 경험치 바도 `class="fill"` 이라 막대의 폭을 볼 때는 `gauge` 안만 본다.

1. 심볼: 어센틱이 먼저이고 합계가 구역마다 맞다. 한쪽만 있으면 구역이 하나다
2. 심볼: 이름의 앞말이 빠지고(`그랜드 어센틱심볼 : 가` 는 `그랜드 가`), 0 인 스탯은 없고, `"5%"` 가 `드롭 +5%` 로 나온다
3. 심볼: 420/900 은 `47%` 와 막대 `46.67%`, 필요 성장치 0 은 `최대 레벨` 과 `100%`
4. 심볼: 넥슨 주소가 아닌 그림은 그리지 않는다
5. HEXA: 종류를 섞고 모르는 종류를 넣어도 구역의 차례가 맞다. 29 는 아니고 30 과 31 은 `maxed`, 31 의 막대는 `100%`
6. HEXA: 등급 0 이면 `등급` 이 없고 부가 이름이 비면 줄이 없다. `character_hexa_stat_core_3` 처럼 떨어진 묶음도 나온다
7. HEXA: 하나만 보내도 200. 하나만 왔는데 비었을 때와 둘 다 비었을 때의 안내가 다르다. 하나가 풀리지 않으면 `data-unreadable` 에 이름이 있다
8. `{}`, `{"symbol":null}`, `{"symbol":[]}` 은 200 이고 안내와 배너와 경험치 바가 있다
9. `basic` 이 없거나, 심볼이 없거나, `symbol` 이 글자이거나, 수치가 10억을 넘으면 400. 300개를 넘으면 413
10. 이름의 HTML 이 `title` 에서도 글자로 나온다
11. 개요에 심볼과 `hexamatrix` 를 함께 보내면 "성장 중인 심볼 N개", "HEXA 코어 x / y 만렙"이 나온다. 요약의 포스 줄은 심볼이 아니라 `stat` 의 아케인포스와 어센틱포스에서 온다

`WebTests.cs` 에서는 지문 붙은 주소의 이름 목록에 `hexa`, `symbols` 를, `조각에_스타일과_스크립트를_적지_않는다` 에 두 조각을 더한다.

가짜 넥슨을 둔 창 없는 Chrome 으로 보는 것(`e2e.mjs`):

- 개요 뒤에 심볼 1건, HEXA 2건, 장비 1건만 부르고 다시 오가도 늘지 않는다. 우리 서버로 가는 본문에 키와 `ocid` 가 없고, 심볼 본문에 장비와 스탯이 없다
- 심볼, HEXA, 장비를 받은 뒤 개요의 점검과 요약이 바뀌어 있다
- 개요를 받는 중에 심볼로 옮기면 개요가 끝난 뒤 심볼 1건만 더 부르고, 개요에 심볼 점검이 있다
- `hexamatrix-stat` 만 `OPENAPI00009` 이거나 풀리지 않을 때 코어가 보이고 알림이 나오며, 다시 열면 그 1건만 부른다
- 빈 심볼, 심볼을 못 받았을 때의 안내
- HEXA 의 두 번째 호출이 429 일 때, 네트워크나 우리 서버가 끊겼을 때
- 15분 안의 새로고침이 0건이고 알림이 나온다
- 개요를 다시 그리는 조각이 늦어도 HEXA 가 기다리지 않고, 끝에 남는 개요에 둘 다 들어 있다
- 받는 중에 캐릭터를 바꾸거나 키를 지우면 늦게 온 것이 붙지 않는다

## 9. 데스크톱과 다른 점

- 처음 받는 동안 배너와 경험치 바가 없다. 화면을 서버가 한 번에 그린다.
- 700px 아래에서 카드가 폭을 채우고 이름이 줄을 바꾼다.

## 10. 확인하지 못한 것

- 실제 응답으로는 보지 않았다. 필드 이름은 Core 가 읽는 것과 공개 명세가 같다. 레벨이 모자란 캐릭터에 빈 목록이 오는지 오류가 오는지 모른다(추측: 빈 목록).
- 공개 명세에는 "프라임 어센틱 심볼"의 `symbol_authentic_spectrum` 이 있는데 Core 는 읽지 않는다. 또 Core 는 이름의 `어센틱심볼`·`그랜드` 로 어센틱을 가리므로, 실제 이름이 `어센틱 심볼` 처럼 띄어 있으면 아케인 구역으로 간다. 고친다면 Core 에서 고쳐 두 화면이 함께 바뀌게 한다.
