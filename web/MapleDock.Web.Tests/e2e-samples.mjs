// e2e.mjs 의 가짜 넥슨이 시험 자료(Fixtures)에 없는 응답으로 주는 것. 모두 지어낸 것이다.
// 0번 캐릭터는 비어 있고, 3번은 길고 많고, 나머지는 보통이다.
const ICON = "https://open.api.nexon.com/static/maplestory/item/icon/A";
const each = (count, item) => Array.from({ length: count }, (_, n) => item(n));
const day = days => new Date(Date.now() + days * 86_400_000 + 9 * 3_600_000).toISOString().slice(0, 10) + "T23:59+09:00";

const symbol = (name, isMaxed, fields) => ({ symbol_name: name, symbol_icon: ICON, symbol_force: "220", symbol_level: 11, symbol_int: "2200", symbol_growth_count: isMaxed ? 0 : 420, symbol_require_growth_count: isMaxed ? 0 : 900, ...fields });
const CORES = ["스킬 코어", "마스터리 코어", "강화 코어", "공용 코어", "새로운 코어"];
const core = (name, level, type) => ({ hexa_core_name: name, hexa_core_level: level, hexa_core_type: CORES[type] });
const hexaStat = (slot, main) => ({ slot_id: slot, main_stat_name: main, main_stat_level: 8, sub_stat_name_1: "보스 데미지 증가", sub_stat_level_1: 6, sub_stat_name_2: "주력 스탯 증가", sub_stat_level_2: 7, stat_grade: 20 });
/** 데스크톱 그림과 견주려고 ScreenCaptures.cs 의 것과 같은 모양으로 둔다. 0 이면 상승량이 비어 온다. */
const hyperStats = (preset, isLong) => ["STR", "INT", "크리티컬 데미지", "방어율 무시", "보스 몬스터 공격 시 데미지 증가", "일반 몬스터 공격 시 데미지 증가", "획득 경험치", "아케인포스"].map((name, n) => {
    const level = n === 0 || (n + preset) % 3 === 0 ? 0 : (n * 4 + preset * 3) % 15 + 1;
    return { stat_type: name, stat_level: level, stat_increase: level === 0 ? null : `${isLong ? `${LONG} 스탯과 ` : ""}${name} ${level * 3}% 증가` };
});
const ability = (grade, ...values) => ({ ability_preset_grade: grade, ability_info: values.map((value, n) => ({ ability_no: String(n + 1), ability_grade: [grade, "유니크", "에픽"][n], ability_value: value })) });
const stage = count => ({ set_count: count, set_option: `공격력 +${count * 10}, 마력 +${count * 10}, 보스 몬스터 공격 시 데미지 +10%` });
const set = (name, count, full) => ({ set_name: name, total_set_count: count, set_effect_info: each(count - 1, n => stage(n + 2)), set_option_full: each(full, n => stage(n + 2)) });
const pet = (n, name, days) => ({ [`pet_${n}_name`]: name, [`pet_${n}_nickname`]: name, [`pet_${n}_icon`]: ICON, [`pet_${n}_date_expire`]: day(days) });
const unionStats = (preset, isLong) => [n => `STR ${n} 증가`, n => `INT ${n} 증가`, n => `마력 ${n} 증가`, n => `크리티컬 데미지 ${n}.00% 증가`, n => `보스 몬스터 공격 시 데미지 ${n}% 증가`, n => `방어율 무시 ${n}% 증가`, n => `버프 지속시간 ${n}% 증가`, n => `획득 경험치 ${n}.00% 증가`]
    .filter((_, n) => (n + preset) % 4 !== 0).map((text, n) => `${isLong && n === 1 ? `${LONG} 스탯과 ` : ""}${text(10 + n * 3 + preset)}`);
const artifact = (preset, isLong) => [n => `올스탯 ${n} 증가`, n => `공격력, 마력 ${n} 증가`, n => `보스 몬스터 공격 시 데미지 ${n}.00% 증가`, n => `아이템 드롭률 ${n}% 증가, 메소 획득량 ${n}% 증가`]
    .filter((_, n) => n !== preset).map((text, n) => ({ name: `${isLong ? `${LONG} ` : ""}${text(15 * (n + preset))}`, level: n + preset }));
const cash = (slot, name, days) => ({ cash_item_equipment_slot: slot, cash_item_name: name, cash_item_icon: ICON, date_expire: day(days), date_option_expire: null });
const content = (name, now, max, isRegistered = true) => ({ content_name: name, type: "contents", registration_flag: String(isRegistered), now_count: now, max_count: max });
const boss = (name, difficulty, cycle, isComplete = false, isRegistered = true) => ({ content_name: name, difficulty, cycle, registration_flag: String(isRegistered), complete_flag: String(isComplete) });
const skill = (name, level, fields) => ({ skill_name: name, skill_level: level, skill_icon: ICON, skill_description: "[마스터 레벨 : 30]\n앞에 있는 적을 여러 번 공격한다.", skill_effect: "MP 120 소비, 최대 8명의 적을 450%의 데미지로 6번 공격", skill_effect_next: level < 30 ? "MP 125 소비, 최대 8명의 적을 465%의 데미지로 6번 공격" : null, ...fields });

/** 차수마다 스킬 수. 없으면 다섯이고, 1.5차와 2.5차는 비어 묶음이 열이 된다. */
const SKILLS = { 6: 6, 5: 14, 4: 11, hyperpassive: 9, 1.5: 0, 2.5: 0 };
/** 3번 캐릭터의 스킬 설명. */
const LONG_SKILL = {
    skill_description: `[마스터 레벨 : 30]\n${"앞에 있는 적을 여러 번 공격하고 잠시 동안 자신과 가까이 있는 파티원의 능력을 올린다. ".repeat(4)}`,
    skill_effect: "MP 1200 소비, 최대 15명의 적을 1450%의 데미지로 12번 공격\n60초 동안 보스 몬스터 공격 시 데미지 30%, 방어율 무시 20% 증가\n재사용 대기시간 120초, 재사용 대기시간 초기화의 효과를 받지 않음",
    skill_effect_next: "MP 1250 소비, 최대 15명의 적을 1500%의 데미지로 12번 공격\n60초 동안 보스 몬스터 공격 시 데미지 31%, 방어율 무시 20% 증가\n재사용 대기시간 120초, 재사용 대기시간 초기화의 효과를 받지 않음",
};
const LONG = "이름이 아주아주 길게 지어진 시험용";

const SAMPLES = {
    "symbol-equipment": (isEmpty, isLong) => ({ symbol: isEmpty ? [] : isLong
        ? each(16, n => symbol(`${n < 6 ? "아케인심볼" : n < 14 ? "어센틱심볼" : "그랜드 어센틱심볼"} : ${n % 5 === 2 ? `${LONG} 지역` : `지역 ${n}`}`, false, { symbol_str: "12200", symbol_hp: "95200", symbol_drop_rate: "5%", symbol_meso_rate: "5%", symbol_exp_rate: "10%", symbol_growth_count: 1234, symbol_require_growth_count: 29000 }))
        : each(9, n => symbol(`${n < 6 ? "아케인심볼" : "어센틱심볼"} : 시험 지역 ${n + 1}`, n < 6)) }),
    "hexamatrix": (isEmpty, isLong) => ({ character_hexa_core_equipment: isEmpty ? null : isLong
        ? each(30, n => core(n % 3 ? `코어 ${n}` : `${LONG} 스킬 VI/${LONG} 스킬 VI 강화`, n + 2, n % 5))
        : each(9, n => core(`시험 코어 ${n + 1}`, n * 3 + 6, n < 2 ? 0 : n < 5 ? 1 : n < 8 ? 2 : 3)) }),
    "hexamatrix-stat": (isEmpty, isLong) => isEmpty ? {} : { character_hexa_stat_core: [hexaStat("0", isLong ? `${LONG} 스탯의 데미지 증가` : "크리티컬 데미지 증가")], preset_hexa_stat_core: [hexaStat("0", "공격력 증가")] },
    "hyper-stat": (isEmpty, isLong) => ({ use_preset_no: isEmpty ? null : "2", ...Object.fromEntries(each(3, n => [`hyper_stat_preset_${n + 1}`, isEmpty ? [] : hyperStats(n, isLong)])),
        ...isEmpty ? {} : { hyper_stat_preset_1_remain_point: 1234, hyper_stat_preset_2_remain_point: 15, hyper_stat_preset_3_remain_point: 0 } }),
    "ability": isEmpty => isEmpty ? { ability_info: [], ability_preset_1: null, ability_preset_2: null, ability_preset_3: null } : {
        preset_no: 1, ability_info: [], remain_fame: 1234567, ability_preset_1: ability("레전드리", "메소 획득량 20% 증가", "아이템 드롭률 15% 증가", "버프 스킬의 지속 시간 30% 증가"),
        ability_preset_2: ability("유니크", "보스 몬스터 공격 시 데미지 10% 증가", "크리티컬 확률 20% 증가", "모든 능력치 10 증가, 최대 HP 300 증가"), ability_preset_3: null },
    "set-effect": (isEmpty, isLong) => ({ set_effect: isEmpty ? [] : [set("시험 주화 세트", 1, 0), set("시험 방어구 세트(마법사)", 4, 4), set(`${LONG} 장신구 세트`, 7, 6), set("시험 무기 세트", 2, 3), ...isLong ? each(12, n => set(`${LONG} 세트 ${n}`, 5, 8)) : []] }),
    // 유니온. 적용 중인 것과 비어 온 프리셋은 ScreenCaptures.cs 의 것과 같다. 3번은 열 벌이 모두 차고 블록이 많다.
    "union": isEmpty => isEmpty ? { union_level: null, union_grade: null } : { union_level: 8512, union_grade: "시험 그랜드 마스터 유니온 3", union_artifact_level: 60 },
    "union-raider": (isEmpty, isLong) => isEmpty ? { union_state_stat: null, union_raider_stat: [], union_state_stat_preset: [] } : {
        use_preset_no: 2, union_state_stat: unionStats(2, isLong), union_state_stat_preset: each(10, n => ({ preset_no: n + 1, union_state_stat: n < 5 || isLong ? unionStats(n + 1, isLong) : [] })),
        union_raider_stat: ["STR, DEX, LUK 310 증가", "INT 420 증가", "크리티컬 확률 5% 증가", "보스 몬스터 공격 시 데미지 6% 증가", "공격 시 20%의 확률로 데미지 20% 증가", "적 공격마다 70%의 확률로 순수 HP의 8% 회복", ...isLong ? each(12, n => `${LONG} 공격대원 효과 ${n}% 증가`) : []],
        ...Object.fromEntries(["union_block", ...each(isLong ? 5 : 1, n => `union_raider_preset_${n + 1}`)].map(name => [name, each(isLong ? 45 : 2, n => ({ block_type: "전사", block_class: "SECRET-CLASS", block_level: "250", block_position: each(isLong ? 100 : 5, x => ({ x, y: n })) }))])),
    },
    "union-artifact": (isEmpty, isLong) => isEmpty ? { union_artifact_effect: [], union_artifact_remain_ap: null } : {
        use_preset_no: 1, union_artifact_effect: artifact(1, isLong), union_artifact_remain_ap: 3, union_artifact_crystal: [{ name: "크리스탈 : 시험", level: 5 }],
        ...Object.fromEntries([1, 2, 3].map(n => [`union_artifact_preset_${n}`, { union_artifact_effect: n < 3 ? artifact(n, isLong) : [], union_artifact_remain_ap: [3, 0, null][n - 1] }])),
    },
    "union-champion": (isEmpty, isLong) => ({ union_champion: [{ champion_name: "SECRET-CHAMPION", champion_slot: 1, champion_grade: "SSS", champion_class: "비숍", champion_badge_info: [{ stat: "올스탯 20" }] }],
        champion_badge_total_info: isEmpty ? [] : [{ stat: "올스탯 40, 최대 HP/MP 2000 증가" }, { stat: "공격력/마력 20 증가" }, { stat: `${isLong ? `${LONG} ` : ""}보스 몬스터 공격 시 데미지 10% 증가` }] }),
    "pet-equipment": (isEmpty, isLong) => isEmpty ? {} : { ...pet(1, isLong ? `${LONG} 펫` : "시험 펫 1", 3), ...pet(2, "시험 펫 2", 20) },
    "cashitem-equipment": (isEmpty, isLong) => ({ cash_item_equipment_base: isEmpty ? [] : isLong
        ? each(40, n => cash(`자리 ${n}`, `${LONG} 캐시 ${n}`, n + 1)) : [cash("모자", "시험 캐시 모자", -2), cash("신발", "시험 캐시 신발", 100)] }),
    "scheduler": (isEmpty, isLong) => isEmpty ? { daily_contents: [], weekly_contents: [], boss_contents: [] } : {
        daily_contents: each(isLong ? 30 : 4, n => content(isLong && n % 3 === 0 ? `[일일 퀘스트] ${LONG} 지역 ${n}` : `[일일 퀘스트] 시험 지역 ${n}`, n % 2, 1, n % 4 !== 3)),
        // 무릉도장처럼 점수만 오는 것은 끝냈는지 알 수 없다.
        weekly_contents: [...each(3, n => content(`시험 주간 ${n}`, n, 3)), content("시험 점수", 12500, 0)],
        boss_contents: [boss("자쿰", "chaos", "bossWeekly", true), boss("윌", "normal", "bossWeekly"), boss("윌", "hard", "bossWeekly", false, false), boss("검은 마법사", "hard", "bossMonthly"), ...isLong ? each(24, n => boss(`${LONG} 보스 ${n}`, "extreme", "bossWeekly")) : []],
        weekly_boss_clear_count: 1, weekly_boss_clear_limit_count: 12,
    },
    "link-skill": () => ({ character_link_skill: each(12, n => skill(`시험 링크 ${n + 1}`, n % 3 + 1)), character_owned_link_skill: skill("시험 내 링크", 2) }),
};

const star = (before, result, character) => ({ target_item: "시험 모자", item_upgrade_result: result, before_starforce_count: before, after_starforce_count: result === "성공" ? before + 1 : result === "파괴" ? 12 : before, upgrade_item: "", character_name: character });
const cube = (name, before, after, character, item, stack, side = "") => ({ cube_type: name, target_item: item, upgrade_guarantee_count: stack, character_name: character, [`before_${side}potential_option`]: [{ value: "a", grade: before }], [`after_${side}potential_option`]: [{ value: "b", grade: after }] });
const soul = (result, before, after, stack) => ({ item_upgrade_result: result, target_item: "시험 무기", upgrade_guarantee_count: stack, character_name: "시험하나", before_soul_potential_option: [{ value: "a", grade: before }], after_soul_potential_option: [{ value: "b", grade: after }] });
/** 강화 이력. 이름 뒤의 수는 마지막 날에서 며칠 앞인지다. 데스크톱 그림과 견주려고 ScreenCaptures.cs 의 SeedEnhancements 와 같게 두고, 30일부터 보이는 하루만 더했다. */
const HISTORY = {
    "starforce 0": [...each(14, n => star(17, n % 3 === 0 ? "성공" : "실패", "시험하나")), star(18, "성공", "시험하나"), star(18, "파괴", "시험하나")],
    "starforce 2": each(9, n => star(15 + n % 3, n % 2 === 0 ? "성공" : "실패", "시험둘")),
    "starforce 5": each(22, n => star(12 + n % 6, n % 4 !== 0 ? "성공" : "실패", "시험하나")),
    "starforce 20": [{ ...star(11, "성공", "시험셋"), after_starforce_count: 17, upgrade_item: "17성 강화권" }, star(10, "성공", "시험셋")],
    "cube 1": each(18, n => cube("블랙 큐브", "유니크", n === 17 ? "레전드리" : "유니크", "시험하나", n < 12 ? "시험 모자" : "이름이 조금 긴 시험 장갑", n < 12 ? 12 - n : 0)),
    "cube 3": each(7, n => cube("화이트 에디셔널 큐브", "에픽", n === 3 ? "유니크" : "에픽", "시험둘", "시험 무기", 7 - n, "additional_")),
    "soul-potential 1": [soul("성공", "에픽", "유니크", 0), soul("실패", "에픽", "에픽", 2), ...each(2, () => soul("모르는 결과", "에픽", "에픽", 1))],
};
/** date 의 이력 한 장. */
export function historyOf(kind, date, daysAgo) {
    const items = (HISTORY[`${kind} ${daysAgo}`] ?? []).map((item, n) => ({ id: `${date} ${n}`, date_create: `${date}T01:00:00.000+09:00`, ...item }));
    return { count: items.length, next_cursor: null, [`${kind.replace("-", "_")}_history`]: items };
}

const RECORDED = 30;
/** 날짜별 기록. 마지막 날부터 30일치만 있고 그 앞은 undefined 다. 데스크톱 그림과 견주려고 ScreenCaptures.cs 의 SeedPresets 와 같게 둔다. presets 는 쓴 프리셋의 수다. */
export function recordOf(name, daysAgo, presets) {
    const at = RECORDED - 1 - daysAgo, step = size => Math.floor(at / size);
    if (at < 0) return undefined;
    const preset = [4, 5].includes(at % 7) ? step(7) % presets + 1 : 1;
    const weapon = (name, star) => [{ item_equipment_slot: "무기", item_name: name, starforce: String(star), item_icon: ICON }];
    return {
        "basic": { character_level: 250 + step(12), character_exp_rate: `${at % 12 * 8}.500` },
        "stat": { final_stat: [{ stat_name: "최소 스탯공격력", stat_value: "1" }, { stat_name: "전투력", stat_value: String([98_000_000, 61_000_000, 84_000_000][preset - 1] + step(3) * 1_234_567) }] },
        "item-equipment": { item_equipment: weapon("시험 지팡이", 12 + step(6)), preset_no: presets > 1 && at === 16 ? null : preset, item_equipment_preset_1: weapon("시험 지팡이", 12 + step(6)), item_equipment_preset_2: weapon("사냥 지팡이", 5 + step(9)), item_equipment_preset_3: weapon("보조 지팡이", 10) },
        "symbol-equipment": { symbol: [{ symbol_name: "아케인심볼 : 시험", symbol_level: 1 + step(3), symbol_icon: ICON }] },
    }[name];
}

const CHANGES = [
    [250, 98_000_000, 17, "유니크", "낡은 모자", 1], [250, 98_000_000, 17, "유니크", "낡은 모자", 1], [250, 104_500_000, 18, "유니크", "낡은 모자", 1], [251, 105_100_000, 18, "유니크", "낡은 모자", 1], [251, 105_100_000, 18, "유니크", "낡은 모자", 1],
    [251, 112_800_000, 18, "레전드리", "새 모자", 1], [251, 61_000_000, 18, "레전드리", "새 모자", 2], [251, 112_800_000, 18, "레전드리", "새 모자", 1], [251, 113_400_000, 18, "레전드리", "새 모자", 1], [252, 123_456_780, 19, "레전드리", "새 모자", 1],
];
/** 스탯과 추가옵션이 바뀌는 열흘. 그 앞은 undefined 다. 데스크톱 그림과 견주려고 ScreenCaptures.cs 의 SeedHistory 와 같게 둔다. */
export function changeOf(name, daysAgo) {
    const at = CHANGES.length - 1 - daysAgo;
    if (at < 0) return undefined;
    const [level, power, star, grade, hat, preset] = CHANGES[at], isLate = at >= 8;
    const item = (slot, name, star, grade) => ({ item_equipment_slot: slot, item_name: name, starforce: String(star), item_add_option: { str: "0", int: isLate ? "45" : "30", magic_power: "5", all_stat: "3" }, special_ring_level: slot !== "반지1" ? 0 : isLate ? 4 : 3, potential_option_grade: grade, potential_option_1: "INT +12%", potential_option_2: "INT +9%" });
    const stats = { "전투력": power, "INT": Math.floor(power / 2500), "LUK": 4000 + at * 12, "HP": 1_050_000 + at * 2400, "마력": 4200 + star * 10, "보스 몬스터 데미지": `${300 + star}.00`, "크리티컬 데미지": at === 9 ? "82.50" : "85.00", "방어율 무시": 90 + star / 10, "메소 획득량": at };
    return {
        "basic": { character_level: level, character_exp_rate: `${40 + at}.500` },
        "stat": { final_stat: Object.entries(stats).map(([name, value]) => ({ stat_name: name, stat_value: String(value) })) },
        "item-equipment": { preset_no: preset, item_equipment_preset_1: [item("무기", "시험 지팡이", star, grade), item("모자", hat, 17, "유니크"), item("반지1", "시험 특수 반지", 0, "유니크")], item_equipment_preset_2: [item("무기", "사냥 지팡이", 12, "에픽")], item_equipment_preset_3: null },
        "symbol-equipment": { symbol: [{ symbol_name: "아케인심볼 : 시험 지역", symbol_level: at >= 8 ? 13 : 12 }] },
    }[name];
}

/** 자료의 이름은 character.js 가 쓰는 것이다. 여기에 없으면 undefined. */
export function sampleOf(name, index) {
    if (name in SAMPLES) return SAMPLES[name](index === 0, index === 3);
    if (!name.startsWith("skill-")) return undefined;
    const grade = name.slice("skill-".length);
    const isLong = index === 3, count = SKILLS[grade] ?? 5;
    return { character_skill: each(isLong ? Math.max(count, 1) : count, n => skill(`${grade}차 ${n % 4 === 1 ? "아주 긴 이름의 " : ""}시험 스킬 ${n + 1}`, n * 7 % 30 + 1, isLong ? LONG_SKILL : {})) };
}

const NEWS = "https://maplestory.nexon.com/News/";
/** 소식의 응답. 넥슨의 자료 이름이 아니면 undefined 다. 남은 날은 서버가 제 시계로 세므로 그 날짜는 진짜 시각에서 센다. */
export function newsOf(name) {
    const day = (days, time = "23:59") => `${new Date(Date.now() + (days * 24 + 9) * 3600000).toISOString().slice(0, 10)}T${time}+09:00`;
    const post = (number, title) => ({ title, url: `${NEWS}${number}`, notice_id: number, date: day(-number, "10:00") });
    const event = (number, title, start, end) => ({ ...post(number, title), date_event_start: day(start, "10:00"), date_event_end: end === null ? null : day(end) });
    return {
        "notice-event": () => ({ event_notice: [
            event(1, "시험 상시 이벤트", -30, null), event(2, "시험 가을 이벤트", -60, -2), event(3, "시험 새해 이벤트", 3, 30), event(4, "시험 겨울 이벤트", -7, 40),
            event(5, `이름이 아주 긴 시험 이벤트의 안내와 보상 교환 기한, 참여할 수 있는 캐릭터의 조건을 모두 적은 제목 <b>굵게</b>`, -10, 5),
            { ...event(6, "시험 출석 이벤트", -20, 1), url: "https://example.com/" },
        ] }),
        "notice-update": () => ({ update_notice: each(12, n => post(n + 1, n === 2 ? "이름이 아주 긴 시험 업데이트의 안내와 바뀐 점을 모두 적은 제목" : `시험 업데이트 ${n + 1}`)) }),
        "notice": () => ({ notice: each(4, n => post(n + 1, `시험 점검 안내 ${n + 1}`)) }),
    }[name]?.();
}
