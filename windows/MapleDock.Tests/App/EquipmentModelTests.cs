using MapleDock.App.Equipment;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests.App;

public class EquipmentModelTests
{
    private const string Weapon = """
        "item_equipment_slot":"무기","item_equipment_part":"아대","item_name":"시험 무기","starforce":"22","potential_option_grade":"레전드리","potential_option_1":"공격력 +12%"
        """;

    [Fact]
    public void 프리셋을_고르면_적용_중인_것과_다른_자리를_센다()
    {
        var model = new EquipmentModel(Read($$"""
            {"preset_no":1,"item_equipment":[],
             "item_equipment_preset_1":[{ {{Weapon}} },{"item_equipment_slot":"모자","item_name":"모자"},{"item_equipment_slot":"망토","item_name":"망토"}],
             "item_equipment_preset_2":[{ {{Weapon.Replace("+12%", "+9%", StringComparison.Ordinal)}} },{"item_equipment_slot":"모자","item_name":"모자","starforce":"1"},{"item_equipment_slot":"벨트","item_name":"벨트"}],
             "item_equipment_preset_3":[{"item_equipment_slot":"망토","item_name":"망토"},{ {{Weapon}} },{"item_equipment_slot":"모자","item_name":"모자"}]}
            """));
        Assert.Equal(["프리셋 1 적용 중", "프리셋 2", "프리셋 3"], model.PresetTabs.Select(tab => tab.Title));
        Assert.Equal("지금 적용 중인 장비입니다.", model.DifferenceText);
        Assert.Empty(Differing(model));
        Assert.Equal(
            [("1 적용 중", "시험 무기", "★22", "레전드리"), ("2", "시험 무기", "★22", "레전드리"), ("3", "시험 무기", "★22", "레전드리")],
            model.Comparisons.Select(row => (row.Label, row.Name, row.StarforceText, row.Grade)));

        Assert.Equal(("맞춘 세트가 없습니다.", "이벤트 세트는 빼고 셌습니다."), (model.SetsText, model.SetsNote));

        // 잠재능력의 줄, 스타포스, 있고 없음이 다르면 다른 장비다.
        model.SelectPresetCommand.Execute(2);
        Assert.Equal("프리셋 1과 다른 자리 4곳을 점으로 표시했습니다.", model.DifferenceText);
        Assert.Equal(["모자", "무기", "벨트", "망토"], Differing(model));

        // 온 차례만 다르면 같다.
        model.SelectPresetCommand.Execute(3);
        Assert.Equal("프리셋 1과 같습니다.", model.DifferenceText);
        Assert.Empty(Differing(model));

        model.SelectSlotCommand.Execute("벨트");
        Assert.Null(model.SelectedDetail);
        Assert.Equal("벨트 자리가 비어 있습니다.", model.EmptyDetailText);
        Assert.Equal(["비어 있음", "벨트", "비어 있음"], model.Comparisons.Select(row => row.Name));
        Assert.All(model.Comparisons, row => Assert.False(row.HasStarforce || row.HasGrade));
    }

    /// <summary>합계에 드는 것이 다르면 다른 장비다. 가위 횟수나 봉인처럼 합계와 상관없는 것은 보지 않는다.</summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("\"potential_option_1\":\"공격력 +9%\"", "잠재능력")]
    [InlineData("\"additional_potential_option_grade\":\"에픽\",\"additional_potential_option_1\":\"공격력 +11\"", "에디셔널")]
    [InlineData("\"item_add_option\":{\"luk\":\"60\"}", "추가옵션")]
    [InlineData("\"item_etc_option\":{\"luk\":\"8\"}", "주문서")]
    [InlineData("\"soul_name\":\"다른 소울\"", "소울"), InlineData("\"soul_option\":\"공격력 +3%\"", "소울")]
    [InlineData("\"starforce\":\"21\",\"item_add_option\":{\"luk\":\"60\"},\"soul_option\":\"공격력 +3%\"", "스타포스, 추가옵션, 소울")]
    [InlineData("\"item_add_option\":{\"luk\":\"0\"},\"soul_name\":\"\"", "")]
    [InlineData("\"special_ring_level\":4,\"cuttable_count\":\"3\",\"potential_option_flag\":\"true\",\"soul_potential_grade\":\"유니크\",\"item_exceptional_option\":{\"str\":\"15\",\"exceptional_upgrade\":1}", "")]
    public void 이름이_같은_장비는_무엇이_다른지_적는다(string changed, string expected)
    {
        var other = System.Text.Json.Nodes.JsonNode.Parse($"{{ {Weapon} }}")!.AsObject();
        foreach (var (name, value) in System.Text.Json.Nodes.JsonNode.Parse($"{{ {changed} }}")!.AsObject()) other[name] = value?.DeepClone();
        var model = new EquipmentModel(Read($$"""{"preset_no":1,"item_equipment":[],"item_equipment_preset_1":[{ {{Weapon}} }],"item_equipment_preset_2":[{{other.ToJsonString()}}]}"""));
        Assert.Equal(["", expected.Length > 0 ? $"다른 점: {expected}" : "", ""], model.Comparisons.Select(row => row.Difference));
        model.SelectPresetCommand.Execute(2);
        Assert.Equal(expected.Length > 0 ? "프리셋 1과 다른 자리 1곳을 점으로 표시했습니다." : "프리셋 1과 같습니다.", model.DifferenceText);
        Assert.Equal(expected.Length > 0 ? ["무기"] : [], Differing(model));
    }

    [Fact]
    public void 고른_프리셋의_세트를_적는다()
    {
        var model = new EquipmentModel(Read("""
            {"preset_no":2,"item_equipment":[],
             "item_equipment_preset_1":[{"item_equipment_slot":"모자","item_name":"앱솔랩스 모자"},{"item_equipment_slot":"장갑","item_name":"앱솔랩스 장갑"}],
             "item_equipment_preset_2":[{"item_equipment_slot":"벨트","item_name":"몽환의 벨트"},{"item_equipment_slot":"펜던트","item_name":"고통의 근원"}]}
            """));
        Assert.Equal("칠흑\u00A02세트", model.SetsText);
        model.SelectPresetCommand.Execute(1);
        Assert.Equal("앱솔랩스\u00A02세트", model.SetsText);
        Assert.Equal("프리셋 2와 다른 자리 4곳을 점으로 표시했습니다.", model.DifferenceText);
        model.SelectPresetCommand.Execute(3);
        Assert.Equal(("", ""), (model.SetsText, model.SetsNote));
    }

    /// <summary>장비 프리셋은 2024-01-19 에 생겼다. 그 전의 응답에서 프리셋이 어떤 모양으로 비어 오는지는 보지 못했다.</summary>
    [Theory]
    [InlineData(""), InlineData(""","preset_no":null,"item_equipment_preset_1":null,"item_equipment_preset_2":null,"item_equipment_preset_3":null""")]
    [InlineData(""","item_equipment_preset_1":[],"item_equipment_preset_2":[],"item_equipment_preset_3":[]""")]
    public void 프리셋이_없던_때의_장비는_프리셋_1_로_본다(string presets)
    {
        var model = new EquipmentModel(Read($$"""{"item_equipment":[{ {{Weapon}} }]{{presets}}}"""));
        Assert.Equal((1, "지금 적용 중인 장비입니다."), (model.Preset, model.DifferenceText));
        Assert.Equal(["프리셋 1 적용 중", "프리셋 2", "프리셋 3"], model.PresetTabs.Select(tab => tab.Title));
        Assert.Equal(["시험 무기", "비어 있음", "비어 있음"], model.Comparisons.Select(row => row.Name));
        model.SelectPresetCommand.Execute(2);
        Assert.Equal("프리셋 1과 다른 자리 1곳을 점으로 표시했습니다.", model.DifferenceText);
    }

    /// <summary>프리셋이 하나라도 왔거나 번호가 왔으면 온 그대로 읽는다.</summary>
    [Theory]
    [InlineData("2", "[]", 2), InlineData("null", """[{"item_equipment_slot":"모자","item_name":"모자"}]""", null)]
    public void 프리셋이_온_응답은_고치지_않는다(string number, string second, int? expected)
    {
        var gear = Read($$"""{"preset_no":{{number}},"item_equipment":[{ {{Weapon}} }],"item_equipment_preset_2":{{second}}}""");
        Assert.Equal(expected, gear.ActivePreset);
        Assert.Empty(gear.Preset(1));
    }

    [Fact]
    public void 칸을_고르면_고른_표시가_달라진_칸만_바뀐다()
    {
        var model = new EquipmentModel(Read($$"""{"preset_no":1,"item_equipment":[],"item_equipment_preset_1":[{ {{Weapon}} },{"item_equipment_slot":"모자","item_name":"시험 모자"}]}"""));
        var (slots, before) = (model.Slots, model.Slots.ToList());
        model.SelectSlotCommand.Execute("모자");
        Assert.Same(slots, model.Slots);
        Assert.Equal(["모자", "무기"], model.Slots.Where((cell, index) => !ReferenceEquals(cell, before[index])).Select(cell => cell.Slot));
        Assert.Equal("모자", Assert.Single(model.Slots, cell => cell.IsSelected).Slot);
        Assert.Equal("시험 모자", model.SelectedDetail?.Name);
        Assert.Equal("시험 모자", model.Comparisons[0].Name);
    }

    /// <summary>한벌옷은 상의 자리로만 오고 하의 자리는 오지 않는다.</summary>
    [Fact]
    public void 한벌옷을_입으면_하의_자리가_비었다고_하지_않는다()
    {
        const string top = "\"item_equipment_slot\":\"상의\",\"item_name\":\"시험 옷\"";
        var model = new EquipmentModel(Read($$"""
            {"preset_no":1,"item_equipment":[],
             "item_equipment_preset_1":[{ {{top}},"item_equipment_part":"한벌옷"}],
             "item_equipment_preset_2":[{ {{top}},"item_equipment_part":"상의"}],
             "item_equipment_preset_3":[{ {{top}},"item_equipment_part":"상의"},{"item_equipment_slot":"하의","item_equipment_part":"하의","item_name":"시험 바지"}]}
            """));
        model.SelectSlotCommand.Execute("하의");
        Assert.Equal(("한벌옷", "하의: 한벌옷", "한벌옷이 하의 자리까지 차지합니다."), Shown());
        Assert.Equal(["한벌옷", "비어 있음", "시험 바지"], model.Comparisons.Select(row => row.Name));
        model.SelectPresetCommand.Execute(2);
        Assert.Equal(("하의", "하의", "하의 자리가 비어 있습니다."), Shown());

        (string?, string, string) Shown()
        {
            var cell = model.Slots.Single(cell => cell.Slot == "하의");
            return (cell.Placeholder, cell.Tooltip, model.EmptyDetailText);
        }
    }

    [Fact]
    public void 적용_중인_프리셋을_모르면_견준_결과를_말하지_않는다()
    {
        var model = new EquipmentModel(Read($$"""{"item_equipment":[],"item_equipment_preset_1":[{ {{Weapon}} }]}"""));
        Assert.Equal((1, "프리셋 1"), (model.Preset, model.PresetTabs[0].Title));
        model.SelectPresetCommand.Execute(2);
        Assert.Equal("지금 적용 중인 장비입니다.", model.DifferenceText);
        Assert.Equal(["1", "2", "3"], model.Comparisons.Select(row => row.Label));
    }

    [Fact]
    public void 옵션_합계의_방어율_무시는_곱해서_적는다()
    {
        static string Item(string slot, int ignore) => $$"""{"item_equipment_slot":"{{slot}}","item_name":"{{slot}}","item_total_option":{"ignore_monster_armor":"{{ignore}}"} }""";
        var model = new EquipmentModel(Read($$"""
            {"preset_no":1,"item_equipment":[],"item_equipment_preset_1":[{{Item("무기", 20)}},{{Item("모자", 15)}},{{Item("상의", 5)}},{{Item("하의", 5)}}],"item_equipment_preset_2":[{{Item("무기", 20)}}]}
            """));
        var total = Assert.Single(model.OptionTotalRows);
        Assert.Equal(("방어율 무시", "+38.6%", false), (total.Label, total.Value, total.HasDelta));
        model.SelectPresetCommand.Execute(2);
        total = Assert.Single(model.OptionTotalRows);
        Assert.Equal(("+20%", "(-18.6%)"), (total.Value, total.DeltaText));
        Assert.False(model.HasPotentialTotals);
    }

    [Fact]
    public void 잠재능력_합계도_고른_프리셋을_따라_바뀐다()
    {
        const string read = "\"potential_option_2\":\"스킬 재사용 대기시간 -2초\"", missed = "\"potential_option_2\":\"데미지 12% 증가\"";
        var model = new EquipmentModel(Read($$"""
            {"preset_no":1,"character_class":"나이트로드","item_equipment":[],"item_equipment_preset_1":[{ {{Weapon}} }],"item_equipment_preset_2":[{ {{Weapon}},{{read}} }],"item_equipment_preset_3":[{ {{Weapon}},{{missed}} }]}
            """));
        Assert.Equal(["공격력 +12% "], Rows());
        model.SelectPresetCommand.Execute(2);
        Assert.Equal(["공격력 +12% ", "재사용 대기시간 -2초 (-2초)"], Rows());
        // 줄어서 좋은 것도 좋아진 색으로 적는다.
        Assert.Same(ThemeBrushes.Maple, model.PotentialTotalRows[1].DeltaBrush);
        Assert.Null(model.MissedPotentialText);
        model.SelectPresetCommand.Execute(3);
        Assert.Equal((true, "읽지 못한 줄 1개는 빠졌습니다."), (model.HasPotentialTotals, model.MissedPotentialText));

        IEnumerable<string> Rows() => model.PotentialTotalRows.Select(row => $"{row.Label} {row.Value} {row.DeltaText}");
    }

    [Fact]
    public void 장비_상세의_옵션_표는_붙은_옵션만_나누어_적는다()
    {
        var detail = new EquipmentModel(Read($$"""
            {"item_equipment":[],"item_equipment_preset_1":[{ {{Weapon}},"scroll_upgrade":"8","scroll_upgradeable_count":"1","date_expire":"2030-01-02T23:59+09:00","soul_name":"시험 소울",
              "additional_potential_option_grade":"에픽","additional_potential_option_1":"LUK +4%",
              "item_total_option":{"luk":"150","all_stat":"6","boss_damage":"30","max_hp":"0"},"item_base_option":{"luk":"60","boss_damage":"30"},
              "item_add_option":{"luk":"20","all_stat":"6"},"item_etc_option":{"luk":"30"},"item_starforce_option":{"luk":"40"} }]}
            """)).SelectedDetail!;
        Assert.Equal(("시험 무기", "아대 · 주문서 8회, 남은 횟수 1", "2030년 1월 2일 23:59까지"), (detail.Name, detail.Summary, detail.ExpiryText));
        Assert.Equal(["★★★★★", "★★★★★", "★★★★★", "★★★★★", "★★"], detail.StarGroups);
        Assert.Equal(
            [new("LUK", "+150", "60", "20", "30", "40"), new("올스탯", "+6%", "", "6%", "", ""), new("보스 데미지", "+30%", "30%", "", "", "")],
            detail.Options);
        Assert.Equal(["잠재능력 레전드리: 공격력 +12%", "에디셔널 잠재능력 에픽: LUK +4%"], detail.Potentials.Select(part => $"{part.Title}: {string.Join(',', part.Lines)}"));
        Assert.Equal((true, false), (detail.HasSoul, detail.HasSoulOption));
    }

    [Theory]
    [InlineData("", "반지"), InlineData("\"special_ring_level\":0,\"cuttable_count\":\"255\"", "반지"), InlineData("\"cuttable_count\":\"\"", "반지")]
    [InlineData("\"special_ring_level\":4,\"cuttable_count\":\"255\"", "반지 · 특수 반지 레벨 4")]
    [InlineData("\"special_ring_level\":0,\"cuttable_count\":\"3\"", "반지 · 가위 3회 남음"), InlineData("\"cuttable_count\":\"0\"", "반지 · 가위 0회 남음")]
    [InlineData("\"scroll_upgrade\":\"2\",\"special_ring_level\":1,\"cuttable_count\":\"10\"", "반지 · 주문서 2회, 남은 횟수 0 · 특수 반지 레벨 1 · 가위 10회 남음")]
    public void 특수_반지_레벨과_가위_횟수는_있을_때만_적는다(string fields, string expected)
    {
        var item = $$"""{"item_equipment_slot":"반지1","item_equipment_part":"반지","item_name":"시험 반지"{{(fields.Length > 0 ? "," : "")}}{{fields}}}""";
        Assert.Equal(expected, ItemDetail.From(Read($$"""{"item_equipment":[{{item}}]}""").Equipped[0], null).Summary);
    }

    [Theory]
    [InlineData("\"item_base_option\":{\"base_equipment_level\":200},\"scroll_upgrade\":\"8\",\"scroll_upgradeable_count\":\"1\",\"scroll_resilience_count\":\"2\"", "반지 · 200제 · 주문서 8회, 남은 횟수 1 · 복구 가능 2회")]
    [InlineData("\"item_base_option\":{\"base_equipment_level\":0},\"scroll_resilience_count\":\"0\"", "반지"), InlineData("\"item_base_option\":null,\"scroll_resilience_count\":null", "반지")]
    public void 착용_레벨과_복구_횟수는_있을_때만_적는다(string fields, string expected) =>
        특수_반지_레벨과_가위_횟수는_있을_때만_적는다(fields, expected);

    /// <summary>실제 응답에서 비어 온 모양과, 명세에만 있는 모양. 값이 없으면 칸이 늘지 않는다.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("\"potential_option_flag\":\"false\",\"additional_potential_option_flag\":\"false\",\"soul_potential_grade\":null,\"soul_potential_amplified_grade\":null,\"item_exceptional_option\":{\"str\":\"0\",\"attack_power\":\"0\",\"exceptional_upgrade\":0}")]
    [InlineData("\"potential_option_flag\":null,\"soul_potential_grade\":\"\",\"soul_potential_amplified_grade\":0,\"item_exceptional_option\":null")]
    [InlineData("\"potential_option_flag\":\"모름\",\"soul_potential_amplified_grade\":\"모름\",\"item_exceptional_option\":{\"exceptional_upgrade\":\"\"}")]
    [InlineData("\"potential_option_flag\":\"true\"", "잠재능력 레전드리 · 봉인/레전드리/공격력 +12%")]
    [InlineData("\"additional_potential_option_flag\":\"true\"", "잠재능력 레전드리/레전드리/공격력 +12%", "에디셔널 잠재능력 · 봉인//")]
    [InlineData("\"soul_potential_grade\":\"유니크\",\"soul_potential_option_1\":\"공격력 +9%\",\"soul_potential_option_2\":\"STR +6%\",\"soul_potential_option_3\":null",
        "잠재능력 레전드리/레전드리/공격력 +12%", "소울 잠재능력 유니크/유니크/공격력 +9%,STR +6%")]
    [InlineData("\"soul_potential_grade\":\"에픽\",\"soul_potential_amplified_grade\":3", "잠재능력 레전드리/레전드리/공격력 +12%", "소울 잠재능력 에픽 · 증폭 3단계/에픽/")]
    public void 봉인과_소울_잠재능력은_있을_때만_적는다(string fields, params string[] expected)
    {
        var detail = ItemDetail.From(Read($$"""{"item_equipment":[{ {{Weapon}}{{(fields.Length > 0 ? "," : "")}}{{fields}} }]}""").Equipped[0], null);
        Assert.Equal(expected.Length > 0 ? expected : ["잠재능력 레전드리/레전드리/공격력 +12%"], detail.Potentials.Select(part => $"{part.Title}/{part.Grade}/{string.Join(',', part.Lines)}"));
        Assert.False(detail.HasExceptional);
    }

    [Theory]
    [InlineData("\"str\":\"15\",\"max_hp\":\"750\",\"attack_power\":\"10\",\"exceptional_upgrade\":1",
        "익셉셔널 강화 1회: STR +15, 최대 HP +750, 공격력 +10. 표에 익셉셔널 칸이 없어 총합이 나머지 칸의 합과 다를 수 있습니다.")]
    [InlineData("\"str\":\"15\"", "익셉셔널 강화: STR +15. 표에 익셉셔널 칸이 없어 총합이 나머지 칸의 합과 다를 수 있습니다.")]
    [InlineData("\"str\":\"0\",\"exceptional_upgrade\":\"2\"", "익셉셔널 강화 2회")]
    public void 익셉셔널은_표에_칸이_없는_까닭과_함께_적는다(string fields, string expected) => Assert.Equal(
        expected, ItemDetail.From(Read($$"""{"item_equipment":[{ {{Weapon}},"item_exceptional_option":{ {{fields}} } }]}""").Equipped[0], null).ExceptionalText);

    private static ItemEquipment Read(string json) => Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Utf8(json));

    private static IEnumerable<string?> Differing(EquipmentModel model) => model.Slots.Where(cell => cell.Differs).Select(cell => cell.Slot);
}
