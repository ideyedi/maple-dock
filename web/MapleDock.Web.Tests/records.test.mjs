// 날짜별 기록을 줄이고 채우는 규칙. 저장소(IndexedDB)가 없는 곳이라 받은 것은 days.js 의 메모리에 남는다. node --test 로 돌린다.
import assert from "node:assert/strict";
import fs from "node:fs";
import { beforeEach, mock, test } from "node:test";
import { gunzipSync } from "node:zlib";

const NOW = Date.parse("2026-12-24T06:00+09:00");
mock.timers.enable({ apis: ["setTimeout", "Date"], now: NOW });
performance.now = () => Date.now();

const { clearDays, isUsable, putDay, readDay, readDays } = await import("../MapleDock.Web/wwwroot/days.js");
const { labelOf } = await import("../MapleDock.Web/wwwroot/choices.js");
const { koreanDay, labelOfKey } = await import("../MapleDock.Web/wwwroot/nexon.js");
const { currentFill, fill, forget, growthOf, noticeOf, pack, readGrowth, readHistory, recordedDates, shrink, stop } = await import("../MapleDock.Web/wwwroot/records.js");

const OCID = "dummy-ocid", LABEL = await labelOf(OCID);
const { responses, row } = JSON.parse(fs.readFileSync(new URL("day.json", import.meta.url), "utf8"));
const UNSAVED = "이 브라우저에 기록을 저장하지 못했습니다. 창을 닫으면 사라집니다.";

/** 넥슨에 보낸 것 "날짜 이름" 과 우리 서버에 보낸 본문. */
let calls, posts;
/** "날짜 이름" 이나 이름마다 돌려줄 오류 코드. */
let refusals;
/** 서버가 고른, 심볼·HEXA 를 더 받을 날. */
let details;

beforeEach(async () => {
    await pass(5000);
    [calls, posts, refusals, details] = [[], [], {}, ""];
    const saved = new Map([["api-key", "test_dummy-key"], ["calls", callsToday(0)]]);
    globalThis.sessionStorage = globalThis.localStorage = { getItem: name => saved.get(name) ?? null, setItem: (name, value) => saved.set(name, value) };
    globalThis.fetch = async (url, options) => {
        if (url.startsWith("/fragments/")) {
            posts.push(gunzipSync(options.body).toString());
            return new Response("<div>");
        }
        const { pathname, searchParams } = new URL(url), name = pathname.split("/").pop(), call = `${searchParams.get("date")} ${name}`;
        calls.push(call);
        const code = refusals[call] ?? refusals[name];
        return code ? new Response(JSON.stringify({ error: { name: code } }), { status: 400 }) : new Response(JSON.stringify(responses[name]));
    };
    // 조각에서 읽는 것만 흉내 낸다.
    globalThis.document = { createElement: () => ({ content: { querySelector: () => ({ dataset: { days: "", details }, querySelector: () => ({ dataset: { dayCount: "0", detailCount: String(details.split(",").length) } }) }) } }) };
    await clearDays();
    // 이름표를 셈하는 시간은 시계와 상관없어 미리 셈해 둔다.
    await labelOfKey();
});

const callsToday = count => JSON.stringify({ date: koreanDay(new Date()), count });

async function pass(milliseconds) {
    for (let passed = 0; passed < milliseconds; passed += 10) {
        await new Promise(setImmediate);
        mock.timers.tick(10);
    }
    await new Promise(setImmediate);
}

/** 끝날 때까지 시계를 돌린다. 이름표와 압축은 시계와 상관없이 진짜로 걸려, 바쁜 기계에서는 정해 둔 시간보다 늦게 끝난다. */
async function settle(promise) {
    let isDone = false;
    const done = () => isDone = true;
    promise.then(done, done);
    while (!isDone) await pass(10);
    return promise;
}

/** 끝까지 채운다. each 는 하루가 끝날 때마다 부른다. */
async function run(days, { planned = [], each = () => {}, asked = { range: "30", plan: { days, details: planned } } } = {}) {
    const seen = [], ended = [], rejected = [];
    const filling = fill({ ocid: OCID, basic: "{}", ...asked }, {
        onProgress: () => {
            const { title, finished, total } = currentFill();
            seen.push(`${title} ${finished}/${total}`.trim());
            each(finished);
        },
        onEnd: ocid => ended.push(ocid),
        onRejectedKey: reason => rejected.push(reason),
    });
    await settle(filling);
    return { seen, ended, rejected };
}
const dates = async () => (await readDays(LABEL)).map(({ date }) => date);

test("쓰는 값만 넥슨의 이름 그대로 남긴다", () => {
    // 같은 자료를 GrowthTests.cs 가 읽어, 줄인 것과 원래 응답에서 같은 기록이 나오는지 본다.
    assert.deepEqual(Object.assign({}, ...Object.entries(responses).map(([name, body]) => shrink(name, JSON.stringify(body)))), row);
});

test("없는 값은 0 이 아니라 null 로 남아, 받은 것과 받지 않은 것이 갈린다", () => {
    assert.deepEqual(shrink("basic", "{}"), { character_level: null, character_exp_rate: null, character_exp: null });
    assert.deepEqual(shrink("symbol-equipment", '{"symbol":null}'), { symbol: null });
    assert.deepEqual(shrink("hexamatrix", '{"character_hexa_core_equipment":[{"hexa_core_name":"가"},null]}'), { character_hexa_core_equipment: [{ hexa_core_name: "가", hexa_core_level: null }] });
    assert.deepEqual(shrink("stat", '{"final_stat":["전투력"]}'), { final_stat: null, stats: null });
});

test("성장 조각에는 장비와 이름표, 전투력 밖의 스탯을 보내지 않는다", () => {
    const sent = JSON.parse(growthOf([{ label: LABEL, date: "2026-12-20", received: 1, ...row, symbol: null, character_hexa_core_equipment: undefined }, { label: LABEL, date: "2026-12-01", received: 1, absent: true }]));
    assert.deepEqual(sent, [
        { date: "2026-12-20", character_level: 271, character_exp_rate: "45.678", character_exp: 1234567, final_stat: [{ stat_name: "전투력", stat_value: "123456789" }], preset_no: 2, details: ["symbol-equipment", "hexamatrix", "hexamatrix-stat"] },
        { date: "2026-12-01", details: [], absent: true },
    ]);
    const { symbol, character_hexa_stat_core, ...partly } = row;
    assert.deepEqual(JSON.parse(growthOf([partly]))[0].details, ["hexamatrix"]);
});

/** 스탯과 추가옵션을 남기기 전의 줄. */
const outdated = change => {
    const { stats, ...kept } = row, old = items => items.map(({ item_add_option, special_ring_level, ...item }) => item);
    return { label: LABEL, received: Date.now(), ...kept, item_equipment_preset_1: old(row.item_equipment_preset_1), item_equipment_preset_2: old(row.item_equipment_preset_2), ...change };
};

test("스탯과 추가옵션이 없는 옛 줄은 두 조각에 모두 알리고 가진 값은 그대로 보낸다", () => {
    const days = [outdated({ date: "2026-12-20" }), { label: LABEL, date: "2026-12-21", received: 1, ...row }, outdated({ date: "2026-12-22", item_equipment_preset_1: null, item_equipment_preset_2: [] })];
    const { days: packed } = unpack(pack(days)), sent = JSON.parse(growthOf(days));
    assert.deepEqual(sent.map(day => day.outdated), [true, undefined, true]);
    assert.deepEqual(packed.map(day => day.outdated), [true, undefined, true]);
    assert.deepEqual([sent[0].final_stat, sent[0].character_level, packed[2].item_equipment_preset_2], [days[0].final_stat, 271, days[0].item_equipment_preset_2]);
    // 깨진 줄 하나 때문에 탭이 열리지 않는 일이 없게 한다.
    assert.equal(JSON.parse(growthOf([outdated({ item_equipment_preset_1: [null, 1] })]))[0].outdated, true);
});

test("옛 줄은 스탯과 장비만 다시 받고, 받은 때와 심볼은 그대로 둔다", async () => {
    const received = Date.now() - 1_000_000;
    await putDay(outdated({ date: "2026-12-22", received, symbol: [] }));
    await putDay({ label: LABEL, date: "2026-12-21", received, ...row });
    details = "2026-12-22 stat item-equipment symbol-equipment,2026-12-21 stat item-equipment";
    const { seen } = await run([], { planned: [["2026-12-22", "stat", "item-equipment"], ["2026-12-21", "stat", "item-equipment"]] });
    // 화면을 그린 뒤에 다시 받은 줄은 또 부르지 않는다.
    assert.deepEqual(calls, ["2026-12-22 stat", "2026-12-22 item-equipment"]);
    assert.deepEqual([seen[0], seen.at(-1)], ["스탯·추가옵션 0/2", "스탯·추가옵션 2/2"]);
    const day = await readDay(LABEL, "2026-12-22");
    assert.deepEqual([day.received, day.symbol, day.stats, day.item_equipment_preset_1], [received, [], row.stats, row.item_equipment_preset_1]);
    assert.equal(JSON.parse(await readGrowth(OCID))[1].outdated, undefined);
});

test("다시 받은 것이 비어 오면 앞의 값을 두고, 받은 날로 본다", async () => {
    const before = outdated({ date: "2026-12-22" });
    await putDay(before);
    details = "2026-12-22 stat item-equipment";
    const { stat, "item-equipment": gear } = responses;
    Object.assign(responses, { stat: { final_stat: null }, "item-equipment": { preset_no: null, item_equipment_preset_1: [], item_equipment_preset_2: null } });
    try {
        await run([], { planned: [["2026-12-22", "stat", "item-equipment"]] });
        await run([], { planned: [["2026-12-22", "stat", "item-equipment"]] });
    } finally {
        Object.assign(responses, { stat, "item-equipment": gear });
    }
    assert.deepEqual(await readDay(LABEL, "2026-12-22"), { ...before, stats: null });
    assert.deepEqual(calls, ["2026-12-22 stat", "2026-12-22 item-equipment"]);
});

/** 묶은 것을 서버처럼 되돌린다. */
function unpack(text) {
    const { items, days, isCut } = JSON.parse(text);
    return { isCut, items, days: days.map(day => Object.fromEntries(Object.entries(day).map(([name, value]) => [name, Array.isArray(value) ? value.map(at => items[at]) : value]))) };
}
const packedDay = (date, change) => ({ label: LABEL, date, received: 1, ...row, ...change });

test("기록 조각에는 같은 장비를 한 번만 적고, 되돌리면 이름표와 받은 때만 빠진다", async () => {
    const days = [packedDay("2026-12-19", { absent: true }), packedDay("2026-12-20", { symbol: null, item_equipment_preset_3: [] }), packedDay("2026-12-21", { character_level: 272 }), { label: LABEL, date: "2026-12-22", received: 1, absent: true }];
    const sent = pack(days), { isCut, items, days: back } = unpack(sent);
    assert.deepEqual(back, days.map(({ label, received, ...day }) => day).reverse());
    assert.equal(isCut, false);
    assert.equal(new Set(items.map(item => JSON.stringify(item))).size, items.length);
    assert.ok(!sent.includes(LABEL) && !sent.includes("received"));
    for (const day of days) await putDay({ ...day, received: Date.now() });
    assert.equal(await readHistory(OCID), sent);
    // 서버에 기록이 없는 날로는 옮겨 가지 않는다.
    assert.deepEqual(await recordedDates(OCID), ["2026-12-19", "2026-12-20", "2026-12-21"]);
    assert.deepEqual(unpack(pack([])), { isCut: false, items: [], days: [] });
});

test("한도를 넘으면 최근 날부터 들어가는 만큼만 보낸다", () => {
    const weapon = star => ({ item_equipment_preset_1: [{ item_name: "검", starforce: `${star}`, potential_option_1: "공격력 +12%" }] });
    const days = Array.from({ length: 9 }, (_, n) => ({ label: LABEL, date: `2026-12-1${n}`, received: 1, ...weapon(n) }));
    const sizes = text => [Buffer.byteLength(text), text.split("{").length - 1, text.split("+").length - 1];
    const whole = sizes(pack(days));
    for (const [index, name] of ["바이트", "{", "바꿔 적는 글자"].entries()) {
        const limits = [Infinity, Infinity, Infinity];
        limits[index] = whole[index] / 2;
        const text = pack(days, limits), { isCut, items, days: sent } = unpack(text);
        assert.ok(isCut && sent.length > 2 && sent.length < 6, `${name} ${sent.length}`);
        assert.deepEqual([sent[0].date, sent.length], ["2026-12-18", items.length], "뺀 날의 항목은 남지 않는다");
        // 껍데기의 몫은 기본 정보의 몫에 든다.
        assert.ok(sizes(text)[index] <= limits[index] + 40, name);
    }
});

test("최근 날부터 하루 세 건씩 받고, 전투력이 달라진 날의 심볼·HEXA 를 같은 줄에 더한다", async () => {
    details = "2026-12-22 symbol-equipment hexamatrix";
    const { seen, ended } = await run(["2026-12-23", "2026-12-22"]);
    assert.deepEqual(calls, ["2026-12-23 basic", "2026-12-23 stat", "2026-12-23 item-equipment", "2026-12-22 basic", "2026-12-22 stat", "2026-12-22 item-equipment", "2026-12-22 symbol-equipment", "2026-12-22 hexamatrix"]);
    assert.deepEqual(seen, ["0/2", "1/2", "2/2", "심볼·HEXA 0/1", "심볼·HEXA 1/1"]);
    assert.deepEqual(ended, [OCID]);
    assert.equal(currentFill(), undefined);
    const [first, second] = await readDays(LABEL);
    assert.deepEqual([first.date, first.symbol, "character_hexa_stat_core" in first, second.date, "symbol" in second], ["2026-12-22", row.symbol, false, "2026-12-23", false]);
    assert.equal(noticeOf(OCID), UNSAVED);
    assert.equal(noticeOf("other-ocid"), "");
    assert.equal(await readGrowth(OCID), growthOf([first, second]));
    assert.ok(posts.length === 1 && !posts[0].includes(OCID) && !posts[0].includes(LABEL) && !posts[0].includes("item_name"));
});

test("더한 뒤에도 처음 받은 때를 지킨다", async () => {
    const received = Date.now() - 1_000_000;
    await putDay({ label: LABEL, date: "2026-12-22", received, character_level: 271 });
    details = "2026-12-22 symbol-equipment";
    const { seen } = await run([], { planned: [["2026-12-22", "symbol-equipment"]] });
    assert.deepEqual(seen, ["심볼·HEXA 0/1", "심볼·HEXA 0/1", "심볼·HEXA 1/1"]);
    const [day] = await readDays(LABEL);
    assert.deepEqual([day.received, day.character_level, day.symbol], [received, 271, row.symbol]);
});

test("서버에 기록이 없는 날은 건너뛰고, 7일이 넘게 지났을 때만 없는 날로 적는다", async () => {
    Object.assign(refusals, { "2026-12-23 stat": "OPENAPI00009", "2026-12-17 basic": "OPENAPI00004", "2026-12-16 basic": "OPENAPI00004", "2026-12-15 hexamatrix": "OPENAPI00009" });
    details = "2026-12-15 symbol-equipment hexamatrix";
    await run(["2026-12-23", "2026-12-17", "2026-12-16", "2026-12-15"]);
    const days = await readDays(LABEL);
    assert.deepEqual(days.map(({ date, absent, character_level, symbol }) => [date, absent, character_level, symbol?.length]), [["2026-12-15", true, 271, 2], ["2026-12-16", true, undefined, undefined]]);
    assert.ok(noticeOf(OCID).startsWith("3일은 서버에 기록이 없어 건너뛰었습니다."));
});

test("없는 날로 적을 때도 온 응답의 값은 데스크톱처럼 남긴다", async () => {
    Object.assign(refusals, { "2026-12-23 stat": "OPENAPI00004", "2026-12-16 stat": "OPENAPI00004" });
    await run(["2026-12-23", "2026-12-16"]);
    const days = await readDays(LABEL);
    assert.deepEqual(days.map(({ date, absent, character_level }) => [date, absent, character_level]), [["2026-12-16", true, 271]]);
    assert.ok(!("final_stat" in days[0]));
});

test("화면을 그린 뒤에 받은 날과 심볼·HEXA 는 다시 부르지 않고 그대로 둔다", async () => {
    const received = Date.now();
    await putDay({ label: LABEL, date: "2026-12-23", received, character_level: 270, symbol: [] });
    await putDay({ label: LABEL, date: "2026-12-22", received, absent: true });
    details = "2026-12-23 symbol-equipment hexamatrix,2026-12-20 symbol-equipment";
    const { seen } = await run(["2026-12-23", "2026-12-22", "2026-12-21"]);
    assert.deepEqual(calls, ["2026-12-21 basic", "2026-12-21 stat", "2026-12-21 item-equipment", "2026-12-23 hexamatrix"]);
    assert.deepEqual(seen, ["0/3", "1/3", "2/3", "3/3", "심볼·HEXA 0/2", "심볼·HEXA 1/2", "심볼·HEXA 2/2"]);
    const day = await readDay(LABEL, "2026-12-23");
    assert.deepEqual([day.received, day.character_level, day.symbol, day.character_hexa_core_equipment], [received, 270, [], row.character_hexa_core_equipment]);
    assert.deepEqual(await dates(), ["2026-12-21", "2026-12-22", "2026-12-23"]);
});

test("멈추면 받던 하루를 버리고 남은 날부터 이어 받는다", async () => {
    await run(["2026-12-23", "2026-12-22", "2026-12-21"], { each: finished => finished === 1 && stop() });
    assert.deepEqual(await dates(), ["2026-12-23"]);
    assert.ok(noticeOf(OCID).startsWith("멈췄습니다. 다시 누르면 남은 날부터 이어집니다."));
    await run(["2026-12-22", "2026-12-21"]);
    assert.deepEqual(await dates(), ["2026-12-21", "2026-12-22", "2026-12-23"]);
});

test("풀리지 않는 오류에는 그 까닭을 알리고 멈춘다", async () => {
    refusals["2026-12-22 stat"] = "OPENAPI00010";
    const { ended } = await run(["2026-12-23", "2026-12-22", "2026-12-21"]);
    assert.deepEqual(await dates(), ["2026-12-23"]);
    assert.ok(!calls.some(call => call.startsWith("2026-12-21")));
    assert.equal(noticeOf(OCID), `넥슨 점검 중입니다. 남은 날부터 이어서 채울 수 있습니다. ${UNSAVED}`);
    assert.deepEqual(ended, [OCID]);
});

/** 기록 탭에서 가장 최근 날만 받는다. */
const runDay = (date, each) => run([], { asked: { date }, each });

test("하루만 받으면 그날과 견줄 앞 기록까지만 더 받는다", async () => {
    // 앞 기록은 하루 앞이 아닐 수 있고, 더 앞의 날도 받지 않은 것이 남아 있을 수 있다.
    for (const date of ["2026-12-18", "2026-12-20"]) await putDay({ label: LABEL, date, received: Date.now(), character_level: 270, stats: [] });
    await putDay({ label: LABEL, date: "2026-12-16", received: Date.now(), absent: true });
    details = "2026-12-23 symbol-equipment hexamatrix,2026-12-20 symbol-equipment,2026-12-18 symbol-equipment";
    const { seen, ended } = await runDay("2026-12-23");
    assert.deepEqual(calls, ["2026-12-23 basic", "2026-12-23 stat", "2026-12-23 item-equipment", "2026-12-23 symbol-equipment", "2026-12-23 hexamatrix", "2026-12-20 symbol-equipment"]);
    assert.deepEqual([seen, ended], [["0/1", "1/1", "심볼·HEXA 0/2", "심볼·HEXA 1/2", "심볼·HEXA 2/2"], [OCID]]);
});

test("받은 날의 전투력이 그대로면 앞의 날에 남은 것은 받지 않는다", async () => {
    await putDay({ label: LABEL, date: "2026-12-22", received: Date.now(), character_level: 270, stats: [] });
    details = "2026-12-22 symbol-equipment";
    await runDay("2026-12-23");
    assert.equal(calls.length, 3);
});

test("하루만 받은 결과는 그날을 물을 때 나오고 남은 날을 말하지 않는다", async () => {
    refusals.basic = "OPENAPI00009";
    await runDay("2026-12-23");
    assert.deepEqual([noticeOf(OCID, "2026-12-23"), noticeOf(OCID, "2026-12-22"), noticeOf(OCID)], ["아직 서버에 기록이 없습니다. 잠시 뒤 다시 받아 주세요.", "", "아직 서버에 기록이 없습니다. 잠시 뒤 다시 받아 주세요."]);
    refusals.basic = "OPENAPI00010";
    await runDay("2026-12-23");
    assert.equal(noticeOf(OCID, "2026-12-23"), "넥슨 점검 중입니다.");
    await runDay("2026-12-23", () => stop());
    assert.equal(noticeOf(OCID, "2026-12-23"), "멈췄습니다.");
    await run(["2026-12-23"]);
    assert.equal(noticeOf(OCID, "2026-12-23"), "");
});

test("키가 거절되거나 키를 지우면 알림을 남기지 않는다", async () => {
    refusals.basic = "OPENAPI00005";
    const { ended, rejected } = await run(["2026-12-23"]);
    assert.deepEqual([ended.length, rejected.length], [0, 1]);
    forget();
    const erased = await run(["2026-12-22"], { each: () => forget() });
    assert.deepEqual([erased.ended, erased.rejected, noticeOf(OCID), currentFill()], [[], [], "", undefined]);
    assert.deepEqual(await dates(), []);
});

test("깨졌거나 30일이 지났거나 받은 때가 앞날인 줄은 쓰지 않는다", () => {
    const day = { label: LABEL, date: "2026-12-20", received: NOW, character_level: null, final_stat: null };
    const DAY = 86_400_000;
    assert.ok(isUsable(day, NOW + 30 * DAY - 1));
    assert.ok(!isUsable(day, NOW + 30 * DAY));
    for (const broken of [{ received: NOW + 1 }, { received: undefined }, { received: "x" }, { date: "26.12.20" }, { date: undefined }, { final_stat: {} }]) assert.ok(!isUsable({ ...day, ...broken }, NOW), JSON.stringify(broken));
});

// 횟수는 모듈에도 남아 맨 뒤에 둔다. 앞에 두면 다음 시험이 부르지 못한다.
test("하루 970건을 부르면 내일 이어서 채울 수 있다고 알린다", async () => {
    localStorage.setItem("calls", callsToday(967));
    await run(["2026-12-23", "2026-12-22"]);
    assert.equal(calls.length, 3);
    assert.ok(noticeOf(OCID).startsWith("새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 채울 수 있습니다."), noticeOf(OCID));
    await runDay("2026-12-21");
    assert.equal(noticeOf(OCID, "2026-12-21"), `새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 다시 받을 수 있습니다. ${UNSAVED}`);
});
