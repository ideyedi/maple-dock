// 날짜별 기록 채우기. 데스크톱의 Growth/BackfillRunner.cs, SnapshotLoader.BackfillAsync 와 같은 규칙이다.
// 한 번에 한 캐릭터만 채우고, 다른 탭이나 캐릭터로 옮겨 가도 이어진다. 화면은 growth.js 가 맡고, 시험이 화면 없이 부른다.
import { labelOf } from "./choices.js";
import { hasUnsaved, putDay, readDay, readDays } from "./days.js";
import { render } from "./fragments.js";
import { callNexon, koreanDay, messageOf, receiveEach } from "./nexon.js";

const WEEK = 7 * 24 * 60 * 60 * 1000;
const DAILY = ["basic", "stat", "item-equipment"];
const DETAILS = ["symbol-equipment", "hexamatrix", "hexamatrix-stat"];
const numbered = (name, count) => Array.from({ length: count }, (_, index) => `${name}_${index + 1}`);
const each = (fields, items) => Object.fromEntries(fields.map(field => [field, items]));
const GEAR = ["item_equipment_slot", "item_name", "starforce", "item_add_option", "special_ring_level", ...["potential_option", "additional_potential_option"].flatMap(name => [`${name}_grade`, ...numbered(name, 3)])];
const HEXA_STAT = ["main_stat_name", "main_stat_level", "sub_stat_name_1", "sub_stat_level_1", "sub_stat_name_2", "sub_stat_level_2"];
const POWER = "전투력";
/** 견줄 스탯. Core 의 StatText.Kept 와 같다. */
const STATS = ["STR", "DEX", "INT", "LUK", "HP", "공격력", "마력", "데미지", "보스 몬스터 데미지", "최종 데미지", "크리티컬 데미지", "방어율 무시", "크리티컬 확률", "속성 내성 무시", "상태이상 추가 데미지", "재사용 대기시간 감소 (초)", "재사용 대기시간 감소 (%)"];
/** 응답마다 남기는 필드. 목록이면 그 항목에서 남기는 필드도 적는다. */
const KEPT = {
    "basic": each(["character_level", "character_exp_rate", "character_exp"]),
    "stat": { final_stat: ["stat_name", "stat_value"] },
    "item-equipment": { ...each(["preset_no"]), ...each(numbered("item_equipment_preset", 3), GEAR) },
    "symbol-equipment": { symbol: ["symbol_name", "symbol_level", "symbol_authentic_spectrum"] },
    "hexamatrix": { character_hexa_core_equipment: ["hexa_core_name", "hexa_core_level"] },
    "hexamatrix-stat": each(["character_hexa_stat_core", ...[2, 3, 4].map(number => `character_hexa_stat_core_${number}`)], HEXA_STAT),
};

/** 응답에서 기록에 남길 것만 뽑는다. 이름은 Core 가 그대로 읽게 넥슨의 것을 쓴다. 없는 값도 null 로 적어, 이름이 있으면 받은 것이다. */
export function shrink(name, body) {
    const response = JSON.parse(body);
    const kept = Object.fromEntries(Object.entries(KEPT[name]).map(([field, parts]) => [field, parts ? pick(response[field], parts) : response[field] ?? null]));
    if (name !== "stat") return kept;
    // 견줄 스탯은 stats 에 따로 둔다. 이것을 모르는 옛 코드는 final_stat 을 통째로 성장 조각에 보내, 함께 두면 300일쯤에서 한도를 넘는다.
    const only = names => kept.final_stat?.filter(stat => names.includes(stat.stat_name)) ?? null;
    return { final_stat: only([POWER]), stats: only(STATS) };
}

function pick(items, fields) {
    if (!Array.isArray(items) || items.some(item => typeof item !== "object")) return null;
    return items.filter(Boolean).map(item => Object.fromEntries(fields.map(field => [field, field === "item_add_option" ? withoutZeros(item[field]) : item[field] ?? null])));
}

/** 추가옵션은 거의 모두 0 이라 붙은 것만 남긴다. Core 는 없는 것을 0 으로 읽는다. 빈 묶음은 붙은 것이 없다는 뜻이고, 받지 않은 것은 null 이다. */
const withoutZeros = options => options ? Object.fromEntries(Object.entries(options).filter(([, value]) => Number(value) !== 0)) : null;

/** 스탯과 추가옵션을 남기기 전에 받은 줄인가. 둘은 늘 함께 받으므로 스탯만 본다. 없는 날은 다시 받지 않는다. */
const isOutdated = day => !day.absent && !("stats" in day);

const hasReceived = (day, name) => (DAILY.includes(name) ? "stats" : Object.keys(KEPT[name])[0]) in day;

/** 다시 받은 것이 비어 오면 뺀다. 앞서 받은 값을 지우지 않는다. */
const withoutBlanks = (parts, day) => Object.fromEntries(Object.entries(parts).filter(([name, value]) => !(name in day) || (value !== null && value.length !== 0)));

/** 성장 조각에 보내는 기록. 장비와 견줄 스탯은 싣지 않고 이름표도 뺀다. 받은 심볼·HEXA 는 이름만 적는다. */
export const growthOf = days => JSON.stringify(days.map(day => ({
    date: day.date,
    character_level: day.character_level,
    character_exp_rate: day.character_exp_rate,
    character_exp: day.character_exp,
    final_stat: day.final_stat,
    preset_no: day.preset_no,
    details: DETAILS.filter(name => hasReceived(day, name)),
    absent: day.absent,
    outdated: isOutdated(day) || undefined,
})));

export const readGrowth = async ocid => growthOf(await readDays(await labelOf(ocid)));

/** 기록 조각의 한도. 서버(Fragments.cs 의 MaxRecords…)의 것에서 기본 정보의 몫을 남겼다. 차례로 바이트, "{", HTML 에서 바꿔 적는 글자의 수다. */
const LIMITS = [2 * 1024 * 1024 - 64 * 1024, 20_000 - 100, 60_000 - 1000];
const encoder = new TextEncoder();
const sizeOf = text => [encoder.encode(text).length + 1, text.split("{").length - 1, text.match(/[+&<>'\\]/g)?.length ?? 0];

/** 기록 조각에 보내는 기록. 날마다 되풀이되는 장비 같은 항목은 items 에 한 번만 두고 번호로 가리킨다. 이름표와 받은 때는 뺀다. 최근 날부터 담고, 한도를 넘으면 남은 날을 뺀 것을 isCut 으로 알린다. */
export function pack(days, limits = LIMITS) {
    const items = [], rows = [], numbers = new Map();
    const left = [...limits];
    for (const { label, received, ...day } of [...days].reverse()) {
        const added = [];
        const row = JSON.stringify({ ...day, outdated: isOutdated(day) || undefined }, (name, value) => Array.isArray(value) ? value.map(item => {
            const text = JSON.stringify(item);
            if (!numbers.has(text)) numbers.set(text, items.length + added.push(text) - 1);
            return numbers.get(text);
        }) : value);
        for (const text of [row, ...added]) sizeOf(text).forEach((size, index) => left[index] -= size);
        if (left.some(size => size < 0)) break;
        items.push(...added);
        rows.push(row);
    }
    return `{"isCut":${rows.length < days.length},"items":[${items}],"days":[${rows}]}`;
}

/** 두 날 비교에 보내는 기록. 고른 두 날뿐이다. */
export async function readBetween(ocid, dates) {
    const label = await labelOf(ocid);
    return pack((await Promise.all(dates.map(date => readDay(label, date)))).filter(Boolean));
}

export const readHistory = async ocid => pack(await readDays(await labelOf(ocid)));

const isRecorded = day => "character_level" in day;

/** 기록이 있는 날. 이른 날부터다. 이날 보기에서 앞뒤로 옮겨 다닌다. */
export const recordedDates = async ocid => (await readDays(await labelOf(ocid))).filter(isRecorded).map(day => day.date);

/** 서버가 조각에 적은 것: "2026-12-20 symbol-equipment hexamatrix,2026-12-19 …". 빈 글자면 없다. */
const listOf = text => text ? text.split(",") : [];
const detailsOf = text => listOf(text).map(line => line.split(" "));

/** 조각에서 고른 기간에 채울 것을 읽는다. 어느 기간이든 전체 목록의 앞부분이다. */
export function planOf(content, range) {
    const { dayCount, detailCount } = content.querySelector(`[data-range="${range}"]`).dataset;
    const { days, details } = content.dataset;
    return { days: listOf(days).slice(0, dayCount), details: detailsOf(details).slice(0, detailCount) };
}

/** 하루의 전투력을 앞 기록과 견주는 데 더 받을 것. 그날과 앞 기록의 것뿐이다. saved 는 날짜순이다. */
function detailsFor(content, date, saved) {
    const details = detailsOf(content.dataset.details), pair = saved.filter(isRecorded).slice(-2).map(day => day.date);
    return details[0]?.[0] === date ? details.filter(([other]) => pair.includes(other)) : [];
}

/** 채우는 중인 것 { ocid, date, stopping, title, finished, total }. title 은 빈 날을 다 채운 뒤에 더 받는 것의 이름이고, 그 전에는 비어 있다. */
let filling;
/** 마지막으로 끝난 채우기의 결과 { ocid, date, text }. */
let notice;

export const currentFill = () => filling;
/** date 를 주면 그 하루만 받은 결과다. */
export const noticeOf = (ocid, date = notice?.date) => notice?.ocid === ocid && notice.date === date ? notice.text : "";

export const stop = () => filling?.stopping.abort();

/** 키를 지웠다. 받던 것을 버리고 알리지도 않는다. */
export function forget() {
    stop();
    filling = notice = undefined;
}

const titleOf = details => details.some(([, ...names]) => names.includes("stat")) ? "스탯·추가옵션" : "심볼·HEXA";

/** plan 은 planOf 가 준 것이다. 하루만 받으려면 range 와 plan 대신 가장 최근 날(date)을 준다. onProgress 는 하루가 끝날 때마다, onEnd 는 끝나거나 멈춘 뒤에 ocid 로 부른다. */
export async function fill({ ocid, basic, range, date, plan = { days: [date], details: [] } }, { onProgress, onEnd, onRejectedKey }) {
    const mine = filling = { ocid, date, stopping: new AbortController(), title: plan.days.length === 0 ? titleOf(plan.details) : "", finished: 0, total: plan.days.length || plan.details.length };
    notice = undefined;
    onProgress(ocid);
    let text;
    try {
        const skipped = await fillDays(mine, { ocid, basic, range, date, plan }, onProgress);
        text = skipped === 0 ? "" : date ? "아직 서버에 기록이 없습니다. 잠시 뒤 다시 받아 주세요." : `${skipped}일은 서버에 기록이 없어 건너뛰었습니다.`;
    } catch (error) {
        // 그사이 키를 지웠다.
        if (filling !== mine) return;
        if (error.isKeyRejected) {
            onRejectedKey(error.message);
            return;
        }
        const isStopped = mine.stopping.signal.aborted;
        if (date) text = isStopped ? "멈췄습니다." : error.isDailyLimit ? `${messageOf(error)} 내일 다시 받을 수 있습니다.` : messageOf(error);
        else text = isStopped ? "멈췄습니다. 다시 누르면 남은 날부터 이어집니다."
            : error.isDailyLimit ? `${messageOf(error)} 내일 남은 날부터 이어서 채울 수 있습니다.`
            : `${messageOf(error)} ${hasUnsaved() ? "" : "받은 기록은 저장했고, "}남은 날부터 이어서 채울 수 있습니다.`;
    }
    if (filling !== mine) return;
    if (hasUnsaved()) text = `${text} 이 브라우저에 기록을 저장하지 못했습니다. 창을 닫으면 사라집니다.`.trim();
    filling = undefined;
    notice = { ocid, date, text };
    onEnd(ocid);
}

/**
 * 빈 날을 최근 날부터 채우고, 전투력이 달라진 날의 심볼·HEXA 와 앞서 남기지 않은 스탯·추가옵션을 받는다. 서버에 기록이 없던 날의 수를 돌려준다.
 * plan 은 조각을 그린 때의 것이라 그 뒤에 이 창이나 다른 창이 받은 날이 들어 있을 수 있다. 부르기 직전에 저장된 것을 보고 건너뛴다.
 */
async function fillDays(mine, { ocid, basic, range, date: only, plan }, onProgress) {
    const { signal } = mine.stopping;
    const label = await labelOf(ocid);
    // 하루치씩 부른다. 한꺼번에 부르면 그동안 연 스킬이 끝까지 기다린다.
    const receiveDay = async (date, names) => {
        const { received, failure } = await receiveEach(names,
            (name, stopping) => callNexon(`character/${name}?${new URLSearchParams({ ocid, date })}`, signal, { stopping, isBackground: true }), shrink);
        signal.throwIfAborted();
        if (failure && !failure.isAbsent) throw failure;
        // 갓 지난 날은 곧 준비될 수 있다. 일주일이 지나도 없으면 없는 날로 본다.
        const absent = failure && date < koreanDay(new Date(Date.now() - WEEK)) ? { absent: true } : undefined;
        return { parts: Object.assign({}, ...Object.values(received), absent), isAbsent: Boolean(failure) };
    };
    const finishDay = () => {
        mine.finished++;
        onProgress(ocid);
    };

    let skipped = 0;
    for (const date of plan.days) {
        if (!await readDay(label, date)) {
            const { parts, isAbsent } = await receiveDay(date, DAILY);
            // 셋이 모두 와야 하루의 기록이다. 다시 부르지 않을 없는 날에는 온 것만이라도 남긴다.
            if (!isAbsent || parts.absent) await putDay({ label, date, received: Date.now(), ...parts });
            if (isAbsent) skipped++;
        }
        finishDay();
    }

    // 어느 날의 전투력이 달라졌는지는 빈 날을 다 채워야 안다. 고르는 규칙은 서버의 Core 에 있다.
    const saved = await readDays(label);
    const drawn = (await render("growth", `{"basic":${basic},"days":${growthOf(saved)}}`, signal)).querySelector("[data-page]");
    const details = only ? detailsFor(drawn, only, saved) : planOf(drawn, range).details;
    if (details.length > 0) {
        Object.assign(mine, { title: titleOf(details), finished: 0, total: details.length });
        onProgress(ocid);
    }
    for (const [date, ...names] of details) {
        const day = await readDay(label, date);
        const missing = day ? names.filter(name => !hasReceived(day, name)) : [];
        if (missing.length > 0) {
            const { parts } = await receiveDay(date, missing);
            await putDay({ label, date, ...withoutBlanks(parts, day) }, day);
        }
        finishDay();
    }
    return skipped;
}
