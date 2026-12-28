// 강화 이력을 읽고 세는 규칙. 데스크톱의 EnhancementPage.cs, SnapshotLoader.EnhancementPagesAsync, Storage/Enhancement.cs 와 같다.
// 데스크톱은 SQLite 로 세어 그 코드를 함께 쓸 수 없다.

import { unreadable } from "./nexon.js";

const KINDS = ["starforce", "cube", "potential"];
/** 소울 잠재능력. 고른 사람만 받는다. */
export const SOUL = "soul-potential";
const GRADES = ["레어", "에픽", "유니크", "레전드리"];
/** 한 장이 1,000건이라 하루에 이만큼 쓸 수 없다. 넘으면 cursor 가 끝나지 않는 것이다. */
const MAX_PAGES = 50;
const HOUR = 3_600_000;

/** 지금 조회할 수 있는 가장 최근 날(한국 날짜)까지 count 일. 전날 기록은 다음 날 02:00 부터 나온다. */
export function recentDays(count, now = Date.now()) {
    const last = now + (9 - 2 - 24) * HOUR;
    return Array.from({ length: count }, (_, index) => new Date(last - (count - 1 - index) * 24 * HOUR).toISOString().slice(0, 10));
}

export const keyOf = (kind, day) => `${kind} ${day}`;

/**
 * 아직 받지 않은 것. 최근 날부터, 하루 안에서는 스타포스, 큐브, 재설정 순서다.
 * 소울 잠재능력은 본 적이 없는 응답이라, 거기서 멈춰도 나머지는 다 받도록 맨 뒤에 둔다.
 */
export const missing = (received, days, includesSoul = false) => [KINDS, includesSoul ? [SOUL] : []]
    .flatMap(kinds => days.toReversed().flatMap(day => kinds.map(kind => ({ kind, day }))))
    .filter(({ kind, day }) => !received.has(keyOf(kind, day)));

/** 세 종류를 모두 받은 날. 소울 잠재능력은 고른 사람만 받아 kinds 로 따로 센다. */
export const receivedDays = (received, days, kinds = KINDS) => days.filter(day => kinds.every(kind => received.has(keyOf(kind, day))));

/** 계획의 앞에서 함께 부를 하루치를 떼어 낸다. 소울 잠재능력은 같은 날이어도 나머지와 함께 부르지 않는다. */
export function takeDay(plan) {
    const [first] = plan;
    const next = plan.findIndex(({ kind, day }) => day !== first.day || (kind === SOUL) !== (first.kind === SOUL));
    return plan.splice(0, next < 0 ? plan.length : next);
}

/** 하루의 한 종류를 끝까지 받는다. call 은 주소를 받아 응답 글자를 돌려준다. */
export async function receiveDay(kind, day, call) {
    const tries = new Map();
    const seen = new Set();
    let cursor;
    do {
        // 다음 장은 cursor 로만 부른다.
        const query = new URLSearchParams({ count: 1000, ...(cursor ? { cursor } : { date: day }) });
        const page = readPage(kind, await call(`history/${kind}?${query}`));
        const ofDay = page.tries.filter(item => item.day === day);
        // 건수는 있는데 그날의 것이 하나도 없으면 날짜 형식이 예상과 다른 것이다. 0건으로 세면 안 된다.
        if (!cursor && page.count > 0 && ofDay.length === 0) throw unreadable();
        for (const item of ofDay) tries.set(item.id, item);
        // 다음 장이 앞의 날로 이어지는지 문서에 없어, 다른 날이 나오면 거기서 멈춘다.
        if (page.tries.length === 0 || ofDay.length < page.tries.length) break;
        cursor = page.cursor;
        if (cursor && (seen.has(cursor) || seen.size === MAX_PAGES - 1)) throw unreadable();
        seen.add(cursor);
    } while (cursor);
    return [...tries.values()];
}

function readPage(kind, text) {
    try {
        const page = JSON.parse(text);
        const read = { starforce: starforceTry, [SOUL]: soulTry }[kind] ?? potentialTry;
        return {
            // 이력이 없는 날도 건수는 0 으로 온다. 없으면 강화 이력이 아닌 응답이다.
            count: integer(page.count),
            cursor: page.next_cursor,
            tries: (page[`${kind.replace("-", "_")}_history`] ?? []).filter(item => item !== null).map(read),
        };
    } catch {
        throw unreadable();
    }
}

/** 같은 뜻의 수가 숫자로도, 숫자 글자로도 온다. */
function integer(value) {
    const number = typeof value === "string" && value !== "" ? Number(value) : value;
    if (!Number.isInteger(number)) throw new TypeError();
    return number;
}

const common = item => ({ id: item.id.toString(), day: item.date_create.slice(0, 10), character: item.character_name ?? "" });

const starforceTry = item => {
    const before = integer(item.before_starforce_count || 0);
    return {
        ...common(item),
        star: before,
        isSuccess: integer(item.after_starforce_count || 0) > before,
        isDestroyed: /파괴/.test(item.item_upgrade_result) && !/방지/.test(item.item_upgrade_result),
        // 주문서나 특수 재화로 올린 것은 확률이 달라 보통 강화와 섞지 않는다.
        isScroll: Boolean(item.upgrade_item),
    };
};

const potentialTry = item => {
    // 큐브 이력에는 잠재능력의 종류가 없고, 바꾼 쪽의 옵션만 채워 온다(실제 응답).
    const isAdditional = item.potential_type ? item.potential_type.includes("에디셔널") : item.after_additional_potential_option?.length > 0;
    return {
        ...common(item),
        source: item.cube_type || (item.potential_type ? `${item.potential_type} 재설정` : "알 수 없음"),
        // 3회 재설정은 앞의 옵션이 같은 세 줄로 와서, 등급만 견주면 한 번 오른 것을 여러 번으로 셀 수 있다.
        // 오르지 않은 줄의 결과는 "실패"다(실제 응답). 다른 문구는 확인하지 못해 앞뒤 옵션의 등급을 견준다.
        isGradeUp: item.item_upgrade_result !== "실패"
            && (rose(item.before_potential_option, item.after_potential_option)
                || rose(item.before_additional_potential_option, item.after_additional_potential_option)),
        // 모두 한국 시각이라 글자로 견주어도 차례가 맞다.
        time: item.date_create,
        item: item.target_item ?? "",
        isAdditional,
        grade: GRADES[rank(isAdditional ? item.after_additional_potential_option : item.after_potential_option) - 1] ?? "",
        stack: integer(item.upgrade_guarantee_count || 0),
    };
};

/** 실제 이력을 본 적이 없어, 결과가 "성공"이고 등급도 오른 것만 등급 상승으로 센다. */
const soulTry = item => {
    const result = item.item_upgrade_result || "빈 글";
    const after = item.after_soul_potential_option;
    const isGradeUp = result === "성공" && rose(item.before_soul_potential_option, after);
    return {
        ...common(item),
        source: "소울 잠재능력 재설정",
        isGradeUp,
        // 뜻을 모르는 결과는 온 글을 남긴다.
        unknownResult: isGradeUp || result === "실패" ? undefined : result,
        time: item.date_create,
        item: item.target_item ?? "",
        isAdditional: false,
        isSoul: true,
        grade: GRADES[rank(after) - 1] ?? "",
        stack: integer(item.upgrade_guarantee_count || 0),
    };
};

const rose = (before, after) => rank(before) > 0 && rank(after) > rank(before);
/** 가장 높은 등급의 순서. 등급이 없으면 0. */
const rank = options => Math.max(0, ...(options ?? []).map(option => GRADES.indexOf(option?.grade) + 1));

/** 받아 둔 이력에 나오는 캐릭터. 기간과 상관없다. */
export const namesIn = received => [...new Set([...received.values()].flat().map(item => item.character))].sort(inOrder);

/** character 가 없으면 계정 전체. 캐릭터별 횟수(characters)는 캐릭터를 골라도 계정 전체다. */
export function count(received, days, character) {
    const stars = new Map(), sources = new Map(), characters = new Map(), perDay = new Map(), unknown = new Map();
    let scrollTries = 0;
    for (const day of days) {
        for (const kind of [...KINDS, SOUL]) {
            for (const item of received.get(keyOf(kind, day)) ?? []) {
                const isStarforce = kind === "starforce";
                const isChosen = character === undefined || item.character === character;
                if (item.isScroll) {
                    if (isChosen) scrollTries++;
                    continue;
                }
                const owner = entry(characters, item.character, { name: item.character, starforce: 0, destroyed: 0, potential: 0 });
                owner[isStarforce ? "starforce" : "potential"]++;
                if (item.isDestroyed) owner.destroyed++;
                if (!isChosen) continue;

                entry(perDay, day, { starforce: 0, potential: 0 })[isStarforce ? "starforce" : "potential"]++;
                const row = isStarforce
                    ? entry(stars, item.star, { star: item.star, tries: 0, successes: 0, destroyed: 0 })
                    : entry(sources, item.source, { source: item.source, tries: 0, successes: 0 });
                row.tries++;
                if (item.isSuccess || item.isGradeUp) row.successes++;
                if (item.isDestroyed) row.destroyed++;
                if (item.unknownResult) entry(unknown, item.unknownResult, { result: item.unknownResult, tries: 0 }).tries++;
            }
        }
    }
    const total = item => item.starforce + item.potential;
    return {
        stars: [...stars.values()].sort((a, b) => b.star - a.star),
        sources: [...sources.values()].sort((a, b) => b.tries - a.tries || inOrder(a.source, b.source)),
        characters: [...characters.values()].sort((a, b) => total(b) - total(a) || inOrder(a.name, b.name)),
        perDay,
        scrollTries,
        /** 소울 잠재능력에서 뜻을 몰라 등급 상승으로 세지 않은 결과. */
        unknownResults: [...unknown.values()].sort((a, b) => b.tries - a.tries || inOrder(a.result, b.result)),
    };
}

/** 큐브나 재설정을 쓴 장비. 캐릭터, 장비 이름, 잠재능력의 종류마다 하나고, 마지막으로 쓴 것이 가까운 장비부터다. */
export function gearIn(received, days, character) {
    const tries = days.flatMap(day => ["cube", "potential", SOUL].flatMap(kind => received.get(keyOf(kind, day)) ?? []))
        .filter(({ item, character: owner }) => item && (character === undefined || owner === character))
        // 3회 재설정은 시각이 같은 세 줄로 오고, 응답에 먼저 적힌 줄이 나중에 쓴 것이다. 정렬해도 그 차례는 남는다.
        .sort((a, b) => inOrder(b.time, a.time));
    const gear = new Map();
    for (const { item, character, isAdditional, isSoul = false, grade, stack, day } of tries) {
        // 스택이 0 이면 스택이 없는 큐브인지 비워진 것인지 가를 수 없어 비워 둔다.
        entry(gear, JSON.stringify([item, character, isAdditional, isSoul]), { item, character, isAdditional, isSoul, grade, stack: stack || undefined, tries: 0, lastUsed: day }).tries++;
    }
    return [...gear.values()];
}

function entry(map, key, first) {
    if (!map.has(key)) map.set(key, first);
    return map.get(key);
}

const inOrder = (a, b) => a < b ? -1 : a > b ? 1 : 0;

/** 12.3%. 정수로 셈해 반올림이 데스크톱과 어긋나지 않게 한다. */
export const percent = (part, total) => `${(Math.round(part * 1000 / Math.max(total, 1)) / 10).toFixed(1)}%`;

/** 2026-12-07 은 26.12.7 */
export const shortDay = day => day.slice(2).split("-").map(Number).join(".");

/** "90일 중 7일 받음". 다 받았으면 "90일 중" 이다. */
export function periodText(received, days, includesSoul) {
    const [ofAll, ofSoul] = [KINDS, [SOUL]].map(kinds => receivedDays(received, days, kinds).length);
    return `${days.length}일 중${ofAll < days.length ? ` ${ofAll}일 받음` : ""}${includesSoul && ofSoul !== ofAll ? ` · 소울 잠재능력은 ${ofSoul}일 받음` : ""}`;
}

/** 막대 하나의 설명. tries 는 count 가 센 그날의 횟수이고, 강화하지 않았으면 없다. */
export function dayText(received, day, tries, includesSoul) {
    const left = missing(received, [day], includesSoul).map(({ kind }) => kind), lacking = KINDS.filter(kind => left.includes(kind)).length;
    const counts = tries && `스타포스 ${grouped(tries.starforce)}회 · 큐브·재설정 ${grouped(tries.potential)}회`;
    const state = lacking === KINDS.length ? "받지 않음" : lacking > 0 ? "일부만 받음" : counts ? "" : "강화 없음";
    const soul = lacking === 0 && left.includes(SOUL) ? "소울 잠재능력은 받지 않음" : "";
    return [shortDay(day), counts, state, soul].filter(Boolean).join(" · ");
}

export const grouped = number => number.toLocaleString("en-US");
