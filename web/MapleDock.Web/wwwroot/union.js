// 세팅 탭의 유니온. 버튼을 눌러야만 받는 네 가지의 이름과, 그 응답에서 화면에 쓰는 것만 남기는 규칙.

/** 이름마다 남길 것. true 면 그대로 두고, 아니면 그 안에서 다시 고른다. 읽는 쪽은 Core 의 Union.cs 다. */
const KEPT = {
    "union": { union_level: true, union_grade: true },
    "union-raider": { use_preset_no: true, union_state_stat: true, union_raider_stat: true, union_state_stat_preset: { preset_no: true, union_state_stat: true } },
    "union-artifact": {
        use_preset_no: true, ...artifact(),
        union_artifact_preset_1: artifact(), union_artifact_preset_2: artifact(), union_artifact_preset_3: artifact(),
    },
    "union-champion": { champion_badge_total_info: { stat: true } },
};

function artifact() {
    return { union_artifact_effect: { name: true, level: true }, union_artifact_remain_ap: true };
}

/** 부르는 차례다. */
export const UNION = Object.keys(KEPT);

export const isUnion = name => UNION.includes(name);

/** 챔피언의 캐릭터 이름과 자리가 많은 공격대 블록은 받자마자 버려 우리 서버로 가지 않는다. 없는 것을 null 로 채우지 않는다. Core 는 비어 온 것과 형식이 다른 것을 가린다. */
export const trim = (name, body) => JSON.stringify(keep(JSON.parse(body), KEPT[name]));

function keep(value, kept) {
    if (kept === true || value === null || typeof value !== "object") return value;
    if (Array.isArray(value)) return value.map(item => keep(item, kept));
    return Object.fromEntries(Object.entries(value).filter(([name]) => name in kept).map(([name, item]) => [name, keep(item, kept[name])]));
}
