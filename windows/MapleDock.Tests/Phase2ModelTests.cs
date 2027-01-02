using System.Globalization;
using System.Text;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class Phase2ModelTests
{
    [Fact]
    public void 심볼_퍼센트_문자열과_빈_아이콘을_해석한다()
    {
        var json = Encoding.UTF8.GetBytes("""
        {
          "symbol": [
            {
              "symbol_name": "아케인심볼 : 소멸의 여로",
              "symbol_icon": "https://example.com/a.png",
              "symbol_force": "220",
              "symbol_level": 20,
              "symbol_str": "2200",
              "symbol_growth_count": 0,
              "symbol_require_growth_count": 0
            },
            {
              "symbol_name": "어센틱심볼 : 세르니움",
              "symbol_icon": "",
              "symbol_force": 60,
              "symbol_level": "6",
              "symbol_str": 1500,
              "symbol_drop_rate": "5%",
              "symbol_meso_rate": "10%",
              "symbol_exp_rate": "20%",
              "symbol_growth_count": 50,
              "symbol_require_growth_count": 100
            }
          ]
        }
        """);
        var decoded = Endpoint.Character(CharacterResource.SymbolEquipment, "test").Decode(json);
        Assert.Equal(2, decoded.Symbols.Count);
        Assert.False(decoded.Symbols[0].IsAuthentic);
        Assert.Equal(220, decoded.Symbols[0].Force);
        Assert.Equal(1.0, decoded.Symbols[0].Progress);
        Assert.True(decoded.Symbols[1].IsAuthentic);
        Assert.Null(decoded.Symbols[1].Icon);
        Assert.Equal(5, decoded.Symbols[1].DropRate);
        Assert.Equal(10, decoded.Symbols[1].MesoRate);
        Assert.Equal(20, decoded.Symbols[1].ExpRate);
        Assert.Equal(0.5, decoded.Symbols[1].Progress);
    }

    [Fact]
    public void HEXA_코어와_4슬롯_스탯을_해석한다()
    {
        var matrixJson = Encoding.UTF8.GetBytes("""
        {
          "character_hexa_core_equipment": [
            { "hexa_core_name": "오리진 스킬", "hexa_core_level": 10, "hexa_core_type": "스킬 코어", "linked_skill": [{"hexa_skill_id": "스킬A"}] },
            { "hexa_core_name": "강화 코어", "hexa_core_level": "30", "hexa_core_type": "강화 코어", "linked_skill": ["스킬B"] }
          ]
        }
        """);
        var matrix = Endpoint.Character(CharacterResource.HexaMatrix, "test").Decode(matrixJson);
        Assert.Equal(2, matrix.Cores.Count);
        Assert.Equal(["스킬A"], matrix.Cores[0].LinkedSkills);
        Assert.Equal(30, matrix.Cores[1].Level);
        Assert.Equal(["스킬B"], matrix.Cores[1].LinkedSkills);

        var statJson = Encoding.UTF8.GetBytes("""
        {
          "character_hexa_stat_core_4": [
            {
              "slot_id": 3,
              "main_stat_name": "공격력",
              "main_stat_level": 8,
              "sub_stat_name_1": "크리티컬 데미지",
              "sub_stat_level_1": 6,
              "sub_stat_name_2": "보스 데미지",
              "sub_stat_level_2": 6,
              "stat_grade": 20
            }
          ]
        }
        """);
        var stat = Endpoint.Character(CharacterResource.HexaMatrixStat, "test").Decode(statJson);
        Assert.Single(stat.ActiveCores);
        Assert.Equal((4, 3), (stat.ActiveCores[0].Number, stat.ActiveCores[0].Slot));
        Assert.Equal(20, stat.ActiveCores[0].StatGrade);
    }

    /// <summary>`slot_id` 는 코어의 번호가 아니라 그 코어 안의 칸이라 코어마다 0 부터다. 쓰지 않는 칸은 이름이 null 이다.</summary>
    [Fact]
    public void HEXA_스탯은_코어의_번호로_부르고_쓰지_않는_칸은_뺀다()
    {
        const string first = """{"slot_id":"0","main_stat_name":"가","main_stat_level":5}""", second = """{"slot_id":"1","main_stat_name":"나","main_stat_level":3}""", unused = """{"slot_id":"1","main_stat_name":null,"main_stat_level":0}""";
        var stat = Endpoint.Character(CharacterResource.HexaMatrixStat, "test").Decode(Stub.Utf8($$"""
            {"character_hexa_stat_core":[{{first}}],"character_hexa_stat_core_2":[{{first}}],"character_hexa_stat_core_4":[{{first}}],
             "preset_hexa_stat_core":[{{first}},{{unused}}],"preset_hexa_stat_core_2":[{{first}},{{second}}],"preset_hexa_stat_core_3":null}
            """));
        var model = new MapleDock.App.Hexa.HexaModel(null, stat);
        Assert.Equal(["HEXA 스탯 I", "HEXA 스탯 II", "HEXA 스탯 IV"], Assert.Single(model.ActiveStatSections).Cores.Select(card => card.Title));
        Assert.Equal(["HEXA 스탯 I · 프리셋 1", "HEXA 스탯 II · 프리셋 1", "HEXA 스탯 II · 프리셋 2"], Assert.Single(model.PresetStatSections).Cores.Select(card => card.Title));
    }

    [Fact]
    public void HEXA_코어는_종류의_차례로_묶고_모르는_종류는_맨_뒤에_모은다()
    {
        var matrix = new HexaMatrix([.. new[] { ("가", "공용 코어"), ("나", "새 코어"), ("다", "스킬 코어"), ("라", "마스터리 코어"), ("마", ""), ("바", "스킬 코어") }
            .Select(core => new HexaCore(core.Item1, 1, 0, core.Item2, []))]);
        Assert.Equal(["스킬 코어:다바", "마스터리 코어:라", "공용 코어:가", "기타:나마"], matrix.GroupCores().Select(group => $"{group.Title}:{string.Concat(group.Cores.Select(core => core.Name))}"));
        Assert.Empty(new HexaMatrix([]).GroupCores());
    }

    [Theory]
    [InlineData("6", "6차 스킬", "6차"), InlineData("2.5", "2.5차 스킬", "2.5차"), InlineData("0", "0차 스킬", "0차")]
    [InlineData("hyperactive", "하이퍼 액티브", "하이퍼A"), InlineData("hyperpassive", "하이퍼 패시브", "하이퍼P")]
    public void 스킬_묶음의_이름과_짧은_이름(string gradeKey, string title, string shortTitle)
    {
        Assert.Equal(title, SkillTitles.Of(gradeKey));
        Assert.Equal(shortTitle, SkillTitles.Short(title));
        Assert.Equal("링크", SkillTitles.Short(SkillTitles.Link));
    }

    [Fact]
    public void 스킬과_링크의_다음_레벨_효과를_해석한다()
    {
        const string skill = """{ "skill_name": "가", "skill_level": 1, "skill_effect": "지금", "skill_effect_next": "다음" }""", last = """{ "skill_name": "나", "skill_level": 30, "skill_effect_next": null }""";
        var skills = Endpoint.Character(CharacterResource.Skills("6"), "test").Decode(Encoding.UTF8.GetBytes($$"""{ "character_skill": [{{skill}}, {{last}}] }"""));
        Assert.Equal(["다음", null], skills.Skills.Select(item => item.NextEffect));
        var links = Endpoint.Character(CharacterResource.LinkSkills, "test").Decode(Encoding.UTF8.GetBytes($$"""{ "character_link_skill": [{{skill}}], "character_owned_link_skill": {{last}} }"""));
        Assert.Equal(("다음", null), (links.Received[0].NextEffect, links.Own?.NextEffect));
    }

    [Fact]
    public void 만료일_보드는_만료된_항목을_앞에_두고_펫장비도_포함한다()
    {
        var petJson = Encoding.UTF8.GetBytes("""
        {
          "pet_1_name": "시험펫",
          "pet_1_nickname": "멍멍",
          "pet_1_date_expire": "2027-01-10T23:59+09:00",
          "pet_1_equipment": {
            "item_name": "시험펫장비",
            "item_date_expire": "2026-12-28T23:59+09:00"
          }
        }
        """);
        var cashJson = Encoding.UTF8.GetBytes("""
        {
          "cash_item_equipment_base": [
            { "cash_item_equipment_part": "모자", "cash_item_equipment_slot": "모자", "cash_item_name": "만료모자", "date_expire": "expired" },
            { "cash_item_equipment_part": "무기", "cash_item_equipment_slot": "무기", "cash_item_name": "곧만료무기", "date_option_expire": "2026-12-25T23:59+09:00" }
          ]
        }
        """);
        var pets = Endpoint.Character(CharacterResource.PetEquipment, "test").Decode(petJson);
        var cash = Endpoint.Character(CharacterResource.CashItemEquipment, "test").Decode(cashJson);
        var items = ExpirationItem.Collect(null, pets, cash);
        Assert.Equal(4, items.Count);
        Assert.Equal(["만료모자", "곧만료무기", "시험펫장비", "멍멍 (시험펫)"], items.Select(item => item.Name));
    }

    [Theory]
    [InlineData("제로", "베타"), InlineData("엔젤릭버스터", "드레스 업")]
    public void 다른_모습의_캐시도_만료일을_모은다(string job, string look)
    {
        const string hat = """{ "cash_item_equipment_slot": "모자", "cash_item_name": "가", "date_expire": "2026-12-25T17:28+09:00" }""", cape = """{ "cash_item_equipment_slot": "망토", "cash_item_name": "나", "date_option_expire": "expired" }""";
        // 이름과 때가 같은 것끼리는 순서가 없다.
        Assert.Equivalent(new[] { $"{look} 망토 옵션", "모자", $"{look} 모자" }, CashSlots($$"""
            { "character_class": "{{job}}", "cash_item_equipment_base": [{{hat}}],
              "additional_cash_item_equipment_base": [{{hat}}], "additional_cash_item_equipment_preset_1": [{{hat}}], "additional_cash_item_equipment_preset_3": [{{cape}}] }
            """), strict: true);
    }

    [Theory]
    [InlineData("\"1\"", new[] { "월드 공유 망토" }), InlineData("\"0\"", new string[0]), InlineData("null", new string[0])]
    public void 월드_공유_마스터라벨은_켜_두었을_때만_모은다(string flag, string[] slots) =>
        Assert.Equal(slots, CashSlots($$"""{ "world_share_master_label_activate_flag": {{flag}}, "world_share_master_label_base": [{ "cash_item_equipment_slot": "망토", "cash_item_name": "가", "date_expire": "2026-12-25T17:28+09:00" }] }"""));

    private static IEnumerable<string> CashSlots(string json) =>
        ExpirationItem.Collect(null, null, Endpoint.Character(CharacterResource.CashItemEquipment, "test").Decode(Encoding.UTF8.GetBytes(json))).Select(item => item.Slot);

    [Theory]
    [InlineData("0", new[] { "펫 1" })]
    [InlineData("1", new[] { "월드 공유 펫 2 장비", "월드 공유 펫 2", "펫 1" })]
    [InlineData("2", new[] { "월드 링크 펫 1", "펫 1" })]
    public void 월드_공유_펫과_월드_링크_펫은_켜_둔_것만_모은다(string flag, string[] slots)
    {
        var pets = Endpoint.Character(CharacterResource.PetEquipment, "test").Decode(Encoding.UTF8.GetBytes($$"""
            { "pet_activate_flag": "{{flag}}", "pet_1_name": "가", "pet_1_date_expire": "2027-01-10T17:00+09:00",
              "world_share_pet_1_name": null, "world_share_pet_2_name": "나", "world_share_pet_2_date_expire": "2026-12-28T17:00+09:00",
              "world_share_pet_2_equipment": { "item_name": "다", "item_date_expire": "2026-12-25T17:00+09:00" },
              "world_link_pet_1_name": "라", "world_link_pet_1_date_expire": "2026-12-28T17:00+09:00", "world_link_pet_1_equipment": { "item_name": null, "item_date_expire": "-1" } }
            """));
        Assert.Equal(slots, ExpirationItem.Collect(null, pets, null).Select(item => item.Slot));
    }

    [Fact]
    public void 적용_중이_아닌_프리셋에만_있는_장비의_만료일도_모은다()
    {
        static string Item(string slot, string name, string expiry) => $$"""{"item_equipment_slot":"{{slot}}","item_name":"{{name}}","date_expire":{{expiry}}}""";
        const string soon = "\"2026-12-25T17:00+09:00\"", later = "\"2027-01-10T17:00+09:00\"";
        var gear = Endpoint.Character(CharacterResource.ItemEquipment, "test").Decode(Stub.Utf8($$"""
            {"preset_no":1,"item_equipment":[{{Item("반지1", "가", soon)}}],"item_equipment_preset_1":[{{Item("반지1", "가", soon)}}],
             "item_equipment_preset_2":[{{Item("반지2", "가", soon)}},{{Item("펜던트", "나", later)}},{{Item("모자", "다", "null")}}],
             "item_equipment_preset_3":[{{Item("펜던트2", "나", later)}},{{Item("반지1", "가", "\"expired\"")}}]}
            """));
        var items = ExpirationItem.Collect(gear, null, null);
        // 같은 장비는 프리셋마다 자리가 달라도 한 번만 센다.
        Assert.Equal(["프리셋 3 반지1 기간 만료", "반지1 2026년 12월 25일 17:00", "프리셋 2 펜던트 2027년 1월 10일 17:00"], items.Select(item => $"{item.Slot} {item.Expiry.DateText}"));
        Assert.Equal(3, items.Select(item => item.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("\"2027-01-10T17:28+09:00\"", "\"2026-12-25T17:00+09:00\"", "칭호 옵션 2026년 12월 25일 17:00, 칭호 2027년 1월 10일 17:28")]
    [InlineData("null", "\"expired\"", "칭호 옵션 기간 만료")]
    [InlineData("\"expired\"", "null", "칭호 기간 만료")]
    [InlineData("null", "null", ""), InlineData("\"\"", "\"\"", "")]
    public void 적용_중인_칭호와_옵션의_만료일을_모은다(string expiry, string optionExpiry, string expected)
    {
        var gear = Endpoint.Character(CharacterResource.ItemEquipment, "test").Decode(Encoding.UTF8.GetBytes($$"""
            { "item_equipment": [], "title": { "title_name": "시험 칭호", "date_expire": {{expiry}}, "date_option_expire": {{optionExpiry}},
              "title_preset_2": { "title_name": "쓰지 않는 칭호", "date_expire": "expired" } } }
            """));
        var items = ExpirationItem.Collect(gear, null, null);
        Assert.All(items, item => Assert.Equal(("시험 칭호", "장비"), (item.Name, item.CategoryLabel)));
        Assert.Equal(expected, string.Join(", ", items.Select(item => $"{item.Slot} {item.Expiry.DateText}")));
    }

    [Theory]
    [InlineData("null"), InlineData("""{ "title_name": null, "date_expire": "expired", "date_option_expire": "expired" }""")]
    public void 칭호를_달지_않았으면_만료일도_없다(string title) =>
        Assert.Empty(ExpirationItem.Collect(Endpoint.Character(CharacterResource.ItemEquipment, "test").Decode(Encoding.UTF8.GetBytes($$"""{ "item_equipment": [], "title": {{title}} }""")), null, null));

    [Theory]
    // 한국 시각 12월 24일 00:30 이고, 세계 표준시로는 아직 23일이다.
    [InlineData("2026-12-23T23:59+09:00", "만료됨", ExpirationUrgency.Expired, "2026년 12월 23일 23:59")]
    [InlineData("2026-12-24T00:10+09:00", "만료됨", ExpirationUrgency.Expired, "2026년 12월 24일 00:10")]
    [InlineData("2026-12-23T15:30Z", "만료됨", ExpirationUrgency.Expired, "2026년 12월 24일 00:30")]
    [InlineData("2026-12-24T00:31+09:00", "오늘 만료", ExpirationUrgency.Soon, "2026년 12월 24일 00:31")]
    // 00:00 은 시각을 적지 않은 것으로 본다.
    [InlineData("2026-12-24T00:00+09:00", "오늘 만료", ExpirationUrgency.Soon, "2026년 12월 24일 00:00")]
    [InlineData("2026-12-24T23:59+09:00", "오늘 만료", ExpirationUrgency.Soon, "2026년 12월 24일 23:59")]
    [InlineData("2026-12-24T15:00Z", "D-1", ExpirationUrgency.Soon, "2026년 12월 25일 00:00")]
    [InlineData("2026-12-31T00:00", "D-7", ExpirationUrgency.Soon, "2026년 12월 31일 00:00")]
    [InlineData("2027-01-01", "D-8", ExpirationUrgency.Upcoming, "2027년 1월 1일 00:00")]
    [InlineData("2027-01-23T23:59+09:00", "D-30", ExpirationUrgency.Upcoming, "2027년 1월 23일 23:59")]
    [InlineData("2027-01-24T00:00+09:00", "D-31", ExpirationUrgency.Later, "2027년 1월 24일 00:00")]
    [InlineData("2027-01-24T00:00:00.000-05:00", "D-31", ExpirationUrgency.Later, "2027년 1월 24일 14:00")]
    [InlineData("9999-12-31T23:59", "D-2912085", ExpirationUrgency.Later, "9999년 12월 31일 23:59")]
    [InlineData("expired", "만료됨", ExpirationUrgency.Expired, "기간 만료")]
    public void 만료일은_기기의_시간대와_관계없이_한국_날짜로_센다(string text, string badge, ExpirationUrgency urgency, string date)
    {
        var now = DateTimeOffset.Parse("2026-12-23T15:30:00Z", CultureInfo.InvariantCulture);
        var expiry = ItemExpiry.Parse(text)!;
        Assert.Equal((badge, date), (expiry.BadgeText(now), expiry.DateText));
        var item = new ExpirationItem("", ExpirationCategory.Cash, "", "", null, expiry);
        Assert.Equal(urgency, item.Urgency(now));
        Assert.Equal(urgency == ExpirationUrgency.Expired ? 1 : 0, ExpirationSummary.From([item], now).Expired);
    }

    [Theory]
    [InlineData("0001-01-01"), InlineData("0001-01-01T00:00+09:00"), InlineData("0001-01-01T00:00:00+09:00"), InlineData("9999-12-31T23:59:59Z"), InlineData("언젠가"), InlineData("-1")]
    public void 읽을_수_없는_만료일은_없는_것으로_본다(string text) => Assert.Null(ItemExpiry.Parse(text));

    [Fact]
    public void 스케줄러_공식_스키마를_해석한다()
    {
        var json = Encoding.UTF8.GetBytes("""
        {
          "daily_contents": [
            {"content_name": "몬스터파크", "type": "contents", "registration_flag": "true", "now_count": 7, "max_count": 7},
            {"content_name": "일일 퀘스트", "type": "quest", "registration_flag": "false", "now_count": 0, "max_count": 1, "quest_state": "1"}
          ],
          "weekly_contents": [
            {"content_name": "에픽 던전", "type": "quest", "registration_flag": "true", "now_count": 1, "max_count": 1, "quest_state": "2"}
          ],
          "boss_contents": [
            {"content_name": "데미안", "difficulty": "하드", "cycle": "bossWeekly", "list_order_no": 2, "registration_flag": "false", "complete_flag": "false"},
            {"content_name": "스우", "difficulty": "하드", "cycle": "bossWeekly", "list_order_no": 1, "registration_flag": "false", "complete_flag": "true"}
          ],
          "weekly_boss_clear_count": 1,
          "weekly_boss_clear_limit_count": 12
        }
        """);
        var scheduler = Endpoint.Character(CharacterResource.Scheduler, "test").Decode(json);
        Assert.True(scheduler.Daily[0].IsComplete);
        Assert.Equal("7 / 7", scheduler.Daily[0].CountText);
        Assert.False(scheduler.Daily[1].IsComplete);
        Assert.False(scheduler.Daily[1].IsRegistered);
        Assert.True(scheduler.Weekly[0].IsComplete);
        Assert.Equal("스우", scheduler.Boss[0].Name);
        Assert.True(scheduler.Boss[0].IsComplete);
        Assert.Equal("주간", scheduler.Boss[0].CycleLabel);
        Assert.False(scheduler.Boss[1].IsComplete);
        Assert.Equal(1, scheduler.WeeklyBossClearCount);
        Assert.Equal(12, scheduler.WeeklyBossClearLimitCount);
    }

    [Fact]
    public void 이름이_없는_일정은_빼고_그것만_오면_빈_응답이다()
    {
        const string Nameless = """{"content_name":null,"type":"contents","now_count":0,"max_count":1},{"content_name":""}""";
        var scheduler = Read($$"""{"daily_contents":[{{Nameless}},{"content_name":"몬스터파크"}],"weekly_contents":[{{Nameless}}],"boss_contents":[{{Nameless}}]}""");
        Assert.Equal(("몬스터파크", 0, 0, false), (Assert.Single(scheduler.Daily).Name, scheduler.Weekly.Count, scheduler.Boss.Count, scheduler.IsEmpty));
        Assert.True(Read($$"""{"daily_contents":[{{Nameless}}]}""").IsEmpty);

        static CharacterScheduler Read(string json) => Endpoint.Character(CharacterResource.Scheduler, "test").Decode(Stub.Utf8(json));
    }

    /// <summary>무릉도장과 지하 수로처럼 점수만 오는 것은 끝냈는지 알 수 없다.</summary>
    [Fact]
    public void 완료를_알_수_없는_항목은_점수만_보이고_끝낸_수와_전체에서_뺀다()
    {
        static string Content(string name, int? now, int max, string quest = "null") => $$"""{"content_name":"{{name}}","type":"contents","now_count":{{now?.ToString() ?? "null"}},"max_count":{{max}},"quest_state":{{quest}}}""";
        var scheduler = Endpoint.Character(CharacterResource.Scheduler, "test").Decode(Stub.Utf8($$"""
            {"weekly_contents":[{{Content("점수", 12500, 0)}},{{Content("빈 점수", 0, 0, "\"\"")}},{{Content("끝낸 것", 3, 3)}},{{Content("남은 것", 0, 1)}},{{Content("끝낸 퀘스트", 0, 0, "\"2\"")}},{{Content("횟수가 없는 것", null, 3)}}]}
            """));
        var section = Assert.Single(new MapleDock.App.Hexa.SchedulerModel(scheduler, null, new MapleDock.App.Settings.AppSettings()).Sections);
        Assert.Equal("2 / 4 완료", section.Summary);
        Assert.Equal(["12,500", null, "3 / 3", "0 / 1", null, "0 / 3"], section.Entries.Select(entry => entry.CountText));
        Assert.Equal(["남은 것", "횟수가 없는 것"], section.Entries.Where(entry => entry.IsUndone).Select(entry => entry.Name));
    }

    [Theory]
    [InlineData("easy", "이지"), InlineData("normal", "노멀"), InlineData("Hard", "하드"), InlineData("chaos", "카오스"), InlineData("extreme", "익스트림")]
    [InlineData("하드", "하드"), InlineData("Story", "Story"), InlineData("", "")]
    public void 보스_난이도는_한글로_바꾸고_모르는_값은_그대로_둔다(string difficulty, string expected) =>
        Assert.Equal(expected, JsonReading.Parse(Stub.Utf8($$"""{"content_name":"시험 보스","difficulty":"{{difficulty}}"}"""), SchedulerEntry.Read).DifficultyLabel);

    /// <summary>공용 코어는 제 레벨이 0 이고 이벤트 레벨만 있을 수 있다.</summary>
    [Theory]
    [InlineData(0, 30, "이벤트 Lv. 30", 1, true), InlineData(12, 30, "Lv. 12 · 이벤트 Lv. 30", 1, true), InlineData(20, 15, "Lv. 20 · 이벤트 Lv. 15", 20 / 30.0, false)]
    [InlineData(15, 0, "Lv. 15", 0.5, false), InlineData(0, 0, "Lv. 0", 0, false), InlineData(31, 0, "Lv. 31", 1, true)]
    public void HEXA_코어의_이벤트_레벨은_더하지_않고_따로_적는다(int level, int eventLevel, string text, double progress, bool isMaxed)
    {
        var matrix = Endpoint.Character(CharacterResource.HexaMatrix, "test").Decode(Encoding.UTF8.GetBytes(
            $$"""{"character_hexa_core_equipment":[{"hexa_core_name":"시험 코어","hexa_core_level":{{level}},"hexa_core_event_level":{{eventLevel}},"hexa_core_type":"공용 코어"}]}"""));
        var core = Assert.Single(matrix.Cores);
        Assert.Equal((text, progress, isMaxed), (core.LevelText, core.Progress, core.IsMaxed));
        var card = Assert.Single(Assert.Single(new MapleDock.App.Hexa.HexaModel(matrix, null).CoreGroups).Cores);
        Assert.Equal((text, progress), (card.LevelText, card.Progress));
        Assert.Equal($"HEXA 코어 {(isMaxed ? 1 : 0)} / 1 만렙", Assert.Single(DiagnosticItem.Evaluate(null, null, null, matrix, null, null, [])).Title);
    }

    [Fact]
    public void 진단과_요약_텍스트를_만든다()
    {
        var basic = Endpoint.Character(CharacterResource.Basic, "test").Decode(Encoding.UTF8.GetBytes("""
        {
          "character_name": "시험캐릭",
          "world_name": "스카니아",
          "character_class": "비숍",
          "character_level": 270,
          "character_exp": 1000,
          "character_exp_rate": "50.0",
          "character_image": "https://example.com/c.png"
        }
        """));
        var stat = Endpoint.Character(CharacterResource.Stat, "test").Decode(Encoding.UTF8.GetBytes("""
        {
          "final_stat": [
            {"stat_name": "전투력", "stat_value": "12345678"},
            {"stat_name": "보스 몬스터 데미지", "stat_value": "300.00"}
          ]
        }
        """));
        var item = Assert.Single(DiagnosticItem.Evaluate(basic, null, null, null, null, null, DiagnosticItem.Missing(null, null, null, null, null, null)));
        Assert.Equal(("받은 자료에서는 특이 사항 없음", "아직 받지 않은 자료: 장비, 펫, 캐시, 심볼, HEXA, 오늘 일정"), (item.Title, item.Detail));
        var text = CharacterSummaryText.Make(basic, stat, null, null);
        Assert.Contains("시험캐릭", text);
        Assert.Contains("1234만 5678", text);
        Assert.Contains("보공 300.00%", text);
        Assert.DoesNotContain("포스", text);
    }

    [Theory]
    [InlineData(420, "47%"), InlineData(895, "99%"), InlineData(899, "99%"), InlineData(900, "지금 올릴 수 있음")]
    public void 다_차지_않은_심볼은_100퍼센트로_적지_않는다(int count, string expected) => Assert.Equal(expected, MapleDock.App.Hexa.SymbolCardModel.From(
        JsonReading.Parse(Stub.Utf8($$"""{"symbol_growth_count":{{count}},"symbol_require_growth_count":900}"""), EquippedSymbol.Read)).StateText);

    [Fact]
    public void 성장치를_다_채운_심볼은_지금_올릴_수_있다고_적는다()
    {
        var symbols = Grown((99, 100), (100, 100), (250, 100), (0, 0), (30, 0));
        var cards = Assert.Single(new MapleDock.App.Hexa.SymbolsModel(symbols).Sections).Items;
        Assert.Equal(["99%", "지금 올릴 수 있음", "지금 올릴 수 있음", "", ""], cards.Select(card => card.StateText));
        Assert.Equal(["성장 99 / 100", "성장 100 / 100", "성장 250 / 100", "최대 레벨", "최대 레벨"], cards.Select(card => card.ProgressText));
        Assert.Equal(["1개 남음", null, null, null, null], cards.Select(card => card.LeftText));
        Assert.Equal("성장 중인 심볼 3개 · 지금 올릴 수 있음 2개", Diagnose(symbols).Title);
        Assert.Equal("성장 중인 심볼 1개", Diagnose(Grown((99, 100), (0, 0))).Title);

        static SymbolEquipment Grown(params (int Count, int Required)[] symbols) => Endpoint.Character(CharacterResource.SymbolEquipment, "test").Decode(Encoding.UTF8.GetBytes(
            $$"""{"symbol":[{{string.Join(",", symbols.Select(symbol => $$"""{"symbol_name":"아케인심볼 : 가","symbol_growth_count":{{symbol.Count}},"symbol_require_growth_count":{{symbol.Required}}}"""))}}]}"""));
    }

    [Theory]
    [InlineData(480, "20", "약 24일"), InlineData(481, "20", "약 25일"), InlineData(1, "99999", "약 1일"), InlineData(int.MaxValue, "1", "약 2,147,483,647일")]
    [InlineData(480, "", null), InlineData(480, null, null), InlineData(480, "0", null), InlineData(480, "-5", null), InlineData(480, "스물", null), InlineData(480, "2.5", null), InlineData(480, "99999999999", null)]
    // 지금 올릴 수 있거나 최대 레벨이다.
    [InlineData(0, "20", null)]
    public void 하루에_얻는_수를_적으면_며칠인지_올려서_센다(int left, string? daily, string? expected) => Assert.Equal(expected, SymbolDaily.DaysText(left, daily));

    [Fact]
    public void 하루에_얻는_수는_구역마다_따로_적고_새로_받아도_남는다()
    {
        var saved = new List<SymbolDaily>();
        var model = new MapleDock.App.Hexa.SymbolsPageModel(Symbols(100, 420), new SymbolDaily("20", ""), saved.Add);
        var groups = model.Groups;
        Assert.Equal(["어센틱심볼 ", "아케인심볼 20 약 24일"], Shown());
        Assert.Equal([SymbolDaily.Guide, null], groups.Select(group => group.Guide));
        Assert.Equal(["어센틱심볼 하나당 하루에 얻는 수", "아케인심볼 하나당 하루에 얻는 수"], groups.Select(group => group.Section.DailyName));
        Assert.Empty(saved);

        groups[0].Daily = "10";
        Assert.Equal(["어센틱심볼 10 약 80일", "아케인심볼 20 약 24일"], Shown());
        Assert.Equal([new SymbolDaily("20", "10")], saved);
        // 적던 칸이 그대로 있어야 초점을 잃지 않는다.
        model.Update(Symbols(890, 900));
        Assert.Same(groups, model.Groups);
        Assert.Equal(["어센틱심볼 10 약 1일", "아케인심볼 20 "], Shown());
        Assert.Equal([true, false], groups.Select(group => group.Section.IsGrowing));

        IEnumerable<string> Shown() => model.Groups.Select(group => $"{group.Section.Title} {(group.Daily is { Length: > 0 } daily ? $"{daily} " : "")}{group.Cards[0].DaysText}");
        static SymbolEquipment Symbols(int authentic, int arcane) => Endpoint.Character(CharacterResource.SymbolEquipment, "test").Decode(Stub.Utf8(
            $$"""{"symbol":[{"symbol_name":"아케인심볼 : 가","symbol_growth_count":{{arcane}},"symbol_require_growth_count":900},{"symbol_name":"어센틱심볼 : 나","symbol_growth_count":{{authentic}},"symbol_require_growth_count":900}]}"""));
    }

    [Theory]
    [InlineData(10, "\"성장 레벨 11 이상: 시험 효과 +20%\"", true, false), InlineData(11, "\"성장 레벨 11 이상: 시험 효과 +20%\"", true, true)]
    [InlineData(11, "\"시험 효과 +20%\"", true, false), InlineData(11, "\"\"", false, false), InlineData(11, "null", false, false)]
    public void 심볼의_부가_효과는_글에_적힌_레벨에_닿았는지_가린다(int level, string effect, bool isShown, bool isOn)
    {
        var symbol = JsonReading.Parse(Encoding.UTF8.GetBytes($$"""{"symbol_level":{{level}},"symbol_other_effect_description":{{effect}}}"""), EquippedSymbol.Read);
        var card = MapleDock.App.Hexa.SymbolCardModel.From(symbol);
        Assert.Equal((isShown, isOn), (card.ShowsOtherEffect, card.HasOtherEffect));
    }

    /// <summary>만료 경고가 없는 것이 만료가 없어서인지 받지 않아서인지 알 수 있어야 한다.</summary>
    [Fact]
    public void 점검에_걸린_것이_있어도_받지_않은_자료를_끝에_적는다()
    {
        var symbols = Symbols(("아케인심볼 : 가", "10"));
        Assert.Equal(
            [("모든 심볼 최대 레벨", "아케인포스 +10"), ("아직 받지 않은 자료", "펫, 캐시")],
            DiagnosticItem.Evaluate(null, null, symbols, null, null, null, ["펫", "캐시"]).Select(item => (item.Title, item.Detail)));
        Assert.Equal("symbols", Assert.Single(DiagnosticItem.Evaluate(null, null, symbols, null, null, null, [])).Id);
    }

    /// <summary>웹의 character.js 와 같은 글이다.</summary>
    [Fact]
    public void 받지_못한_자료는_까닭이_같으면_모아_적는다()
    {
        Assert.Equal("받지 못한 자료: 심볼, HEXA. 넥슨 점검 중입니다.", DiagnosticItem.FailureText([("심볼", "넥슨 점검 중입니다."), ("HEXA", "넥슨 점검 중입니다.")]));
        Assert.Equal("받지 못한 자료가 있습니다. 펫, HEXA: 가. 심볼: 나.", DiagnosticItem.FailureText([("펫", "가."), ("심볼", "나."), ("HEXA", "가.")]));
    }

    /// <summary>한벌옷은 상의 자리로만 온다.</summary>
    [Theory]
    [InlineData("한벌옷", null), InlineData("상의", "하의")]
    public void 한벌옷을_입으면_하의가_비었다고_하지_않는다(string part, string? expected)
    {
        var worn = new[] { "무기", "보조무기", "엠블렘", "모자", "상의", "신발", "장갑", "망토", "어깨장식" }.Select(slot =>
            $$"""{"item_equipment_slot":"{{slot}}","item_equipment_part":"{{(slot == "상의" ? part : slot)}}","item_name":"시험 {{slot}}"}""");
        var gear = Endpoint.Character(CharacterResource.ItemEquipment, "test").Decode(Encoding.UTF8.GetBytes($$"""{"item_equipment":[{{string.Join(",", worn)}}]}"""));
        var items = DiagnosticItem.Evaluate(null, gear, null, null, null, null, []);
        Assert.Equal(expected, items.SingleOrDefault(item => item.Id == "missing-slots")?.Detail);
    }

    private static SymbolEquipment Symbols(params (string Name, string Force)[] symbols) => Endpoint.Character(CharacterResource.SymbolEquipment, "test").Decode(
        Encoding.UTF8.GetBytes($$"""{"symbol":[{{string.Join(",", symbols.Select(symbol => $$"""{"symbol_name":"{{symbol.Name}}","symbol_force":{{symbol.Force}}}"""))}}]}"""));

    [Fact]
    public void 아케인포스와_어센틱포스는_더하지_않고_나눠_적는다()
    {
        var both = Symbols(("어센틱심볼 : 가", "10"), ("아케인심볼 : 나", "220"), ("그랜드 어센틱심볼 : 다", "\"20\""), ("아케인심볼 : 라", "200"));
        Assert.Equal("아케인포스 +420 · 어센틱포스 +30", Diagnose(both).Detail);
        Assert.Equal("어센틱포스 +10", Diagnose(Symbols(("어센틱심볼 : 가", "10"))).Detail);
    }

    [Fact]
    public void 받을_수_있는_가장_큰_포스를_더해도_넘치지_않는다()
    {
        var symbols = Symbols([.. Enumerable.Repeat(("아케인심볼 : 가", "1000000000"), 6)]);
        Assert.Equal("아케인포스 +6000000000", Diagnose(symbols).Detail);
        Assert.Equal("포스 +6000000000", Assert.Single(new MapleDock.App.Hexa.SymbolsModel(symbols).Sections).ForceText);
    }

    private static DiagnosticItem Diagnose(SymbolEquipment symbols) =>
        DiagnosticItem.Evaluate(null, null, symbols, null, null, null, []).Single(item => item.Id == "symbols");

    /// <summary>심볼 밖에서 오르는 몫이 있어 심볼의 합은 스탯창보다 작다.</summary>
    [Theory]
    [InlineData("1270", "430", "\n아케인포스 1270 / 어센틱포스 430"), InlineData("1270", "0", "\n아케인포스 1270"), InlineData("0", "", null)]
    public void 요약에는_스탯창의_포스를_적는다(string arcane, string authentic, string? expected)
    {
        var stat = Endpoint.Character(CharacterResource.Stat, "test").Decode(Encoding.UTF8.GetBytes(
            $$"""{"final_stat":[{"stat_name":"아케인포스","stat_value":"{{arcane}}"},{"stat_name":"어센틱포스","stat_value":"{{authentic}}"}]}"""));
        var text = CharacterSummaryText.Make(Endpoint.Character(CharacterResource.Basic, "test").Decode(Stub.Fixture("basic")), stat, null, null);
        if (expected is null) Assert.DoesNotContain("포스", text);
        else Assert.EndsWith(expected, text);
    }

    [Theory]
    [InlineData("1000000000", 1_000_000_000), InlineData("\"-1000000000\"", -1_000_000_000), InlineData("\"\"", 0), InlineData("null", 0), InlineData("\"없음\"", 0), InlineData("\"NaN\"", 0)]
    [InlineData("1000000001", null), InlineData("\"1000000001\"", null), InlineData("9223372036854775807", null), InlineData("\"9223372036854775807\"", null)]
    [InlineData("1e30", null), InlineData("-1e30", null), InlineData("1e999", null), InlineData("\"Infinity\"", null)]
    public void 느슨하게_읽는_정수도_너무_크면_오류다(string value, int? expected)
    {
        foreach (var field in new[] { "symbol_force", "symbol_drop_rate" })
        {
            EquippedSymbol Read() => JsonReading.Parse(Encoding.UTF8.GetBytes($$"""{"{{field}}":{{value}}}"""), EquippedSymbol.Read);
            if (expected is null) Assert.ThrowsAny<System.Text.Json.JsonException>(() => Read());
            else Assert.Equal(expected, field == "symbol_force" ? Read().Force : Read().DropRate);
        }
        if (expected is null) Assert.ThrowsAny<System.Text.Json.JsonException>(() => JsonReading.Parse(Encoding.UTF8.GetBytes("""{"symbol_drop_rate":"1e10%"}"""), EquippedSymbol.Read));
    }
}
