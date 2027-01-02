// 강화 이력을 읽고 세는 규칙. 데스크톱의 EnhancementPage.cs, SnapshotLoader.EnhancementPagesAsync, Storage/Enhancement.cs, Statistics/OfficialOdds.cs 와 같다.
// 데스크톱은 SQLite 로 세어 그 코드를 함께 쓸 수 없다.

import { unreadable } from "./nexon.js";

const KINDS = ["starforce", "cube", "potential"];
/** 소울 잠재능력. 고른 사람만 받는다. */
export const SOUL = "soul-potential";
const GRADES = ["레어", "에픽", "유니크", "레전드리"];
/** 확률을 바꾸는 것마다, 적용되지 않았을 때 오는 글. */
const MODIFIERS = {
    superior_item_flag: "슈페리얼 장비 미해당", chance_time: "찬스타임 미적용", event_field_flag: "파괴 방지 이벤트맵 미적용",
    protect_shield: "프로텍트 실드 미적용/소멸되지 않음",
};
/** 큐브 이력에 섞여 온다. 확률은 재설정과 같지만 보장 횟수에 쌓이지 않는다(업데이트 813). */
const PULSE_ENHANCER = "펄스 인핸서";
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

/** 뜻을 다 알지 못하는 값. 없는 것은 빈 글이나 글자 "null" 로도 온다. 꼴이 달라도 오류로 보지 않아, 횟수는 그대로 센다. */
const plain = value => value === undefined || value === null || value === "null" ? "" : typeof value === "string" ? value : JSON.stringify(value);

const starforceTry = item => {
    const before = integer(item.before_starforce_count || 0), after = integer(item.after_starforce_count || 0);
    return {
        ...common(item),
        star: before,
        after,
        isSuccess: after > before,
        isDestroyed: /파괴/.test(item.item_upgrade_result) && !/방지/.test(item.item_upgrade_result),
        // 주문서나 특수 재화로 올린 것은 확률이 달라 보통 강화와 섞지 않는다.
        isScroll: Boolean(item.upgrade_item),
        item: plain(item.target_item),
        ...starforceOdds(item, before),
    };
};

/**
 * 파괴될 확률을 줄인 몫(0~100)과, 공식 확률과 견줄 수 있는 시도인지.
 * Known 은 표의 확률, Sure 는 반드시 성공, Unknown 은 확률을 바꾸는 것이 있는데 얼마인지 모르는 것이다. 큐브의 Miracle 은 미라클 타임이다.
 */
export function starforceOdds(item, star) {
    const defence = plain(item.destroy_defence), events = item.starforce_event_list ?? [];
    let destroyCut = defence === "파괴 방지 적용" ? 100 : 0, isSure = false;
    const unknown = () => ({ destroyCut, odds: "Unknown" });
    if (!["", "파괴 방지 미적용", "파괴 방지 적용"].includes(defence)
        || Object.entries(MODIFIERS).some(([name, off]) => !["", off].includes(plain(item[name])))
        || !Array.isArray(events)) return unknown();
    for (const event of events.filter(event => event !== null)) {
        if (typeof event !== "object" || Array.isArray(event)) return unknown();
        // 비용과 복구 비용의 할인은 확률과 상관없고, 복구 할인은 범위 없이 온다(실제 응답).
        const success = plain(event.success_rate), decrease = plain(event.destroy_decrease_rate);
        if (!success && !decrease) continue;
        const position = positionIn(plain(event.starforce_event_range), star);
        if (position === undefined) return unknown();
        if (position < 0) continue;
        if (success) {
            // 성공 확률은 범위와 같은 차례로 하나씩 온다.
            if (success.split(",")[position]?.trim() !== "100") return unknown();
            isSure = true;
        }
        if (decrease) {
            const rate = whole(decrease);
            if (!(rate <= 100)) return unknown();
            destroyCut = Math.max(destroyCut, rate);
        }
    }
    return { destroyCut, odds: isSure ? "Sure" : "Known" };
}

/** "0~29" 나 "15,16,17" 에서 이 단계의 자리. 범위 밖이면 -1, 읽지 못하면 undefined. */
function positionIn(range, star) {
    const ends = range.split("~").map(whole), stars = range.split(",").map(whole);
    if (ends.length === 2) return ends.includes(undefined) ? undefined : star >= ends[0] && star <= ends[1] ? star - ends[0] : -1;
    return stars.includes(undefined) ? undefined : stars.indexOf(star);
}

const whole = text => /^\s*\d+\s*$/.test(text) ? Number(text) : undefined;

const potentialOdds = item => !["", "이벤트 적용되지 않음"].includes(plain(item.miracle_time_flag)) ? "Miracle" : plain(item.upgrade_guarantee) === "true" ? "Sure" : "Known";
const gradeOf = options => GRADES[rank(options) - 1] ?? "";

const potentialTry = item => {
    // 큐브 이력에는 잠재능력의 종류가 없고, 바꾼 쪽의 옵션만 채워 온다(실제 응답).
    const isAdditional = item.potential_type ? item.potential_type.includes("에디셔널") : item.after_additional_potential_option?.length > 0;
    const side = isAdditional ? "additional_potential_option" : "potential_option";
    return {
        ...common(item),
        source: item.cube_type || (item.potential_type ? resetName(item.potential_type) : "알 수 없음"),
        // 3회 재설정은 앞의 옵션이 같은 세 줄로 와서, 등급만 견주면 한 번 오른 것을 여러 번으로 셀 수 있다.
        // 오르지 않은 줄의 결과는 "실패"다(실제 응답). 다른 문구는 확인하지 못해 앞뒤 옵션의 등급을 견준다.
        isGradeUp: item.item_upgrade_result !== "실패"
            && (rose(item.before_potential_option, item.after_potential_option)
                || rose(item.before_additional_potential_option, item.after_additional_potential_option)),
        // 모두 한국 시각이라 글자로 견주어도 차례가 맞다.
        time: item.date_create,
        item: item.target_item ?? "",
        isAdditional,
        gradeBefore: gradeOf(item[`before_${side}`]),
        grade: gradeOf(item[`after_${side}`]),
        stack: integer(item.upgrade_guarantee_count || 0),
        odds: potentialOdds(item),
    };
};

/** 명세의 설명은 "잠재능력"이고 공개된 응답은 "잠재능력 재설정"이다. 둘을 같은 이름으로 만든다. */
const resetName = type => `${type.replace(/ 재설정$/, "")} 재설정`;

/** 실제 이력을 본 적이 없어, 결과가 "성공"이고 등급도 오른 것만 등급 상승으로 센다. */
const soulTry = item => {
    const result = item.item_upgrade_result || "빈 글";
    const after = item.after_soul_potential_option;
    const isGradeUp = result === "성공" && rose(item.before_soul_potential_option, after);
    const isUnknown = !isGradeUp && result !== "실패", odds = potentialOdds(item);
    return {
        ...common(item),
        source: "소울 잠재능력 재설정",
        isGradeUp,
        // 뜻을 모르는 결과는 온 글을 남긴다.
        unknownResult: isUnknown ? result : undefined,
        time: item.date_create,
        item: item.target_item ?? "",
        isAdditional: false,
        isSoul: true,
        gradeBefore: gradeOf(item.before_soul_potential_option),
        grade: gradeOf(after),
        stack: integer(item.upgrade_guarantee_count || 0),
        // 올랐는지 모르는 시도가 섞이면 오른 수를 견줄 수 없다.
        odds: isUnknown && odds === "Known" ? "Unknown" : odds,
    };
};

const rose = (before, after) => rank(before) > 0 && rank(after) > rank(before);
/** 가장 높은 등급의 순서. 등급이 없으면 0. */
const rank = options => Math.max(0, ...(options ?? []).map(option => GRADES.indexOf(option?.grade) + 1));

/** 받아 둔 이력에 나오는 캐릭터. 기간과 상관없다. */
export const namesIn = received => [...new Set([...received.values()].flat().map(item => item.character))].sort(inOrder);

/**
 * 같은 횟수를 했을 때 스무 번에 열아홉 번쯤 드는 성공 횟수 [낮은 끝, 높은 끝]. 데스크톱의 UsualRange.cs 와 같다.
 * chances 는 시도 하나하나의 확률이다. 모르는 것(undefined)이 있거나, 한 번도 안 된 것부터 다 된 것까지 모두 들어 가르는 것이 없으면 undefined.
 */
export function usualRange(chances) {
    if (chances.includes(undefined)) return undefined;
    const sure = chances.filter(chance => chance === 1).length;
    // 차례가 다르면 끝자리가 달라질 수 있어 작은 확률부터 셈한다. counts[k] 는 k 번 될 확률이다.
    const counts = [1];
    for (const chance of chances.filter(chance => chance > 0 && chance < 1).sort((a, b) => a - b)) {
        counts.push(0);
        for (let k = counts.length - 1; k > 0; k--) counts[k] = counts[k] * (1 - chance) + counts[k - 1] * chance;
        counts[0] *= 1 - chance;
        // 이보다 작은 확률은 끝을 바꾸지 못한다. 버리지 않으면 이력이 많을 때 셈이 횟수의 제곱으로 는다.
        while (counts.at(-1) < 1e-15) counts.pop();
    }
    let low, high = 0, sum = 0;
    for (; high < counts.length; high++) {
        sum += counts[high];
        if (low === undefined && sum > 0.025) low = high;
        if (sum >= 1 - 0.025) break;
    }
    return low + sure === 0 && high + sure === chances.length ? undefined : [low + sure, high + sure];
}

/** 큐브나 재설정의 확률표. table 은 official-odds.json 이고 아직 받지 못했으면 없다. */
function oddsOf(table, { source, isAdditional }) {
    const name = source.includes(PULSE_ENHANCER) ? isAdditional ? "에디셔널 잠재능력 재설정" : "잠재능력 재설정" : source;
    return table?.potential.find(({ names = [], contains = [], except = [] }) =>
        (names.includes(name) || contains.some(text => name.includes(text))) && !except.some(text => name.includes(text)));
}

const gradeOdds = (table, item) => oddsOf(table, item)?.grades.find(({ grade }) => grade === item.gradeBefore);
const isCovered = (table, item) => item.day >= oddsOf(table, item)?.since;

/** 시도 하나의 [성공할 확률, 파괴될 확률]. */
function starforceChances(table, { star, day, odds, destroyCut }) {
    const stage = odds !== "Unknown" && day >= table?.starforce.since && table.starforce.stages.find(stage => stage.star === star);
    return !stage ? [undefined, undefined] : odds === "Sure" ? [1, 0] : [stage.success / 100, stage.destroyed / 100 * (100 - destroyCut) / 100];
}

function riseChance(table, item) {
    const odds = !["Unknown", "Miracle"].includes(item.odds) && isCovered(table, item) && gradeOdds(table, item);
    return !odds ? undefined : item.odds === "Sure" ? 1 : odds.rise / 100;
}

/** 이 등급에서 더 오를 수 있는지. 표에 없는 종류는 레전드리만 오르지 못하는 것으로 본다. 등급을 모르면 올랐는지도 알 수 없다. */
const canRise = (table, item) => !["", GRADES.at(-1)].includes(item.gradeBefore) && (!oddsOf(table, item) || Boolean(gradeOdds(table, item)));

/** character 가 없으면 계정 전체. 캐릭터별 횟수(characters)는 캐릭터를 골라도 계정 전체다. table 이 없으면 보통 범위를 비운다. */
export function count(received, days, character, table) {
    const chances = new Map();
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
                    : entry(sources, JSON.stringify([item.source, item.gradeBefore, item.odds === "Miracle"]),
                        { source: item.source, grade: item.gradeBefore, isMiracle: item.odds === "Miracle", canRise: false, tries: 0, successes: 0 });
                row.tries++;
                if (item.isSuccess || item.isGradeUp) row.successes++;
                if (item.isDestroyed) row.destroyed++;
                if (!isStarforce) row.canRise ||= canRise(table, item);
                entry(chances, row, []).push(isStarforce ? starforceChances(table, item) : riseChance(table, item));
                if (item.unknownResult) entry(unknown, item.unknownResult, { result: item.unknownResult, tries: 0 }).tries++;
            }
        }
    }
    const total = item => item.starforce + item.potential;
    const usedOf = new Map();
    for (const { source, tries } of sources.values()) usedOf.set(source, (usedOf.get(source) ?? 0) + tries);
    return {
        stars: [...stars.values()].sort((a, b) => b.star - a.star).map(row => ({
            ...row, usualSuccesses: usualRange(chances.get(row).map(([success]) => success)), usualDestroyed: usualRange(chances.get(row).map(([, destroyed]) => destroyed)),
        })),
        /** 많이 쓴 종류부터, 같은 종류에서는 높은 등급부터. 미라클 타임은 같은 등급의 아래에 둔다. */
        sources: [...sources.values()]
            .sort((a, b) => usedOf.get(b.source) - usedOf.get(a.source) || inOrder(a.source, b.source)
                || GRADES.indexOf(b.grade) - GRADES.indexOf(a.grade) || a.isMiracle - b.isMiracle)
            .map(row => ({ ...row, usual: usualRange(chances.get(row)) })),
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
        // 소울만 무기에 쌓인다. 나머지는 월드에 쌓여 guaranteesIn 에 있다.
        entry(gear, JSON.stringify([item, character, isAdditional, isSoul]), { item, character, isAdditional, isSoul, grade, stack: isSoul && stack || undefined, tries: 0, lastUsed: day }).tries++;
    }
    return [...gear.values()];
}

/** 스타포스를 올린 장비. 캐릭터와 장비 이름마다 하나고, 마지막으로 올린 것이 가까운 장비부터다. 주문서로 올린 것은 뺀다. stars 는 처음과 마지막 별의 글이고, 앞 시도의 끝과 다음 시도의 시작이 다르면 이름이 같은 다른 장비이거나 이력에 없는 일이 있었던 것이라 비운다. */
export function starGearIn(received, days, character) {
    const gear = new Map(), histories = new Map();
    // 하루 안에서는 응답에 먼저 적힌 줄이 나중에 한 것이다.
    for (const { item, character: owner, star, isDestroyed, isScroll, after, day } of days.toReversed().flatMap(day => received.get(keyOf("starforce", day)) ?? [])) {
        if (!item || (character !== undefined && owner !== character)) continue;
        const key = JSON.stringify([item, owner]);
        // 주문서로 올린 것도 별을 잇는다.
        const history = entry(histories, key, { first: star, last: after, isConnected: true });
        if (history.seen && history.first !== after) history.isConnected = false;
        history.first = star;
        history.seen = true;
        if (isScroll) continue;
        const row = entry(gear, key, { item, character: owner, tries: 0, destroyed: 0, lastStar: after, lastUsed: day });
        row.tries++;
        if (isDestroyed) row.destroyed++;
    }
    return [...gear].map(([key, row]) => ({ ...row, stars: starsText(histories.get(key)) }));
}

/** 17성 → 22성 */
const starsText = ({ first, last, isConnected }) => !isConnected ? undefined : first === last ? `${last}성 그대로` : `${first}성 → ${last}성`;

/**
 * 등급 상승 보장에 쌓은 횟수. 월드, 종류, 등급마다 하나고, 마지막으로 쓴 것이 가까운 것부터다.
 * 이력에는 월드가 없어 worldOf 가 캐릭터 이름으로 찾는다. 찾지 못하면 캐릭터마다 따로 둔다.
 * character 를 고르면 그 캐릭터의 월드에 쌓인 것만. 같은 월드의 다른 캐릭터가 쌓은 것도 든다.
 */
export function guaranteesIn(received, days, character, worldOf, table) {
    const placeOf = name => JSON.stringify([worldOf(name) ?? name, worldOf(name) !== undefined]);
    const last = new Map();
    const uses = days.flatMap(day => ["cube", "potential"].flatMap(kind => received.get(keyOf(kind, day)) ?? []))
        .filter(use => use.gradeBefore && !use.source.includes(PULSE_ENHANCER) && (character === undefined || placeOf(use.character) === placeOf(character)))
        .sort((a, b) => inOrder(b.time, a.time));
    for (const use of uses) entry(last, JSON.stringify([placeOf(use.character), use.source, use.isAdditional, use.gradeBefore]), use);
    // 오른 뒤에 얼마나 쌓였는지는 이력에 없다. 0 은 보장이 없는 큐브에도 온다.
    return [...last.values()].filter(({ isGradeUp, stack }) => !isGradeUp && stack > 0).map(use => ({
        place: worldOf(use.character) ?? use.character, source: use.source, grade: use.gradeBefore, stack: use.stack,
        guarantee: isCovered(table, use) ? gradeOdds(table, use)?.guarantee : undefined, lastUsed: use.day,
    }));
}

function entry(map, key, first) {
    if (!map.has(key)) map.set(key, first);
    return map.get(key);
}

const inOrder = (a, b) => a < b ? -1 : a > b ? 1 : 0;

/** 12.3%. 정수로 셈해 반올림이 데스크톱과 어긋나지 않게 한다. */
export const percent = (part, total) => `${(Math.round(part * 1000 / Math.max(total, 1)) / 10).toFixed(1)}%`;

/** 보통 9~23. 견줄 수 없으면 빈 글. */
export const usualText = range => !range ? "" : `보통 ${range[0] === range[1] ? range[0] : range.join("~")}`;

/** 2026-12-07 은 26.12.7 */
export const shortDay = day => day.slice(2).split("-").map(Number).join(".");

/** "90일 중 7일 받음". 다 받았으면 "90일 중" 이다. */
export function periodText(received, days, includesSoul) {
    const [ofAll, ofSoul] = [KINDS, [SOUL]].map(kinds => receivedDays(received, days, kinds).length);
    return `${days.length}일 중${ofAll < days.length ? ` ${ofAll}일 받음` : ""}${includesSoul && ofSoul !== ofAll ? ` · 소울 잠재능력은 ${ofSoul}일 받음` : ""}`;
}

/** 그날 받지 않은 것. 다 받았으면 빈 글이다. */
function missingText(received, day, includesSoul) {
    const left = missing(received, [day], includesSoul).map(({ kind }) => kind), lacking = KINDS.filter(kind => left.includes(kind)).length;
    return lacking === KINDS.length ? "받지 않음" : lacking > 0 ? "일부만 받음" : left.includes(SOUL) ? "소울 잠재능력은 받지 않음" : "";
}

/** 막대 하나의 설명. tries 는 count 가 센 그날의 횟수이고, 강화하지 않았으면 없다. */
export function dayText(received, day, tries, includesSoul) {
    const counts = tries ? `스타포스 ${grouped(tries.starforce)}회 · 큐브·재설정 ${grouped(tries.potential)}회` : receivedDays(received, [day]).length > 0 ? "강화 없음" : "";
    return [shortDay(day), counts, missingText(received, day, includesSoul)].filter(Boolean).join(" · ");
}

/** "12월 27일만 보는 중". 그날 받지 않은 것이 있으면 뒤에 적는다. */
export function onlyText(received, day, includesSoul) {
    const [, month, date] = day.split("-").map(Number);
    return [`${month}월\u00a0${date}일만 보는\u00a0중`, missingText(received, day, includesSoul)].filter(Boolean).join(" · ");
}

export const grouped = number => number.toLocaleString("en-US");
