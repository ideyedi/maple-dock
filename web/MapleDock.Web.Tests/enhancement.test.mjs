// 강화 이력을 세는 규칙. 자료와 기대값은 데스크톱의 EnhancementTests.cs 와 같다. 한쪽을 바꾸면 다른 쪽도 고친다.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import {
    count, dayText, gearIn, guaranteesIn, keyOf, missing, namesIn, onlyText, percent, periodText, receivedDays, receiveDay, recentDays, shortDay, SOUL, starforceOdds, starGearIn, takeDay,
    usualRange, usualText,
} from "../MapleDock.Web/wwwroot/enhancement-history.js";

const DAY = "2026-12-21";
const read = path => JSON.parse(readFileSync(new URL(`../../windows/${path}`, import.meta.url)));
/** 확률과 쌓은 횟수의 자료와 기대값. 데스크톱의 시험과 함께 쓴다. */
const samples = read("MapleDock.Tests/Fixtures/enhancement-odds.json");
const odds = read("MapleDock.Core/Models/Statistics/official-odds.json");

const star = (id, before, after, { result = "성공", date = DAY, scroll = "", character = "가" } = {}) => ({
    id, item_upgrade_result: result, before_starforce_count: before, after_starforce_count: after,
    upgrade_item: scroll, character_name: character, date_create: `${date}T17:28:31.000+09:00`,
});
const cube = (id, name, before, after) => ({
    id, cube_type: name, character_name: "나", date_create: `${DAY}T01:00:00.000+09:00`,
    before_potential_option: [{ value: "a", grade: before }], after_potential_option: [{ value: "b", grade: after }],
});
const page = (kind, items, next = null) => JSON.stringify({ count: items.length, next_cursor: next, [`${kind.replace("-", "_")}_history`]: items });
const cursorOf = path => new URLSearchParams(path.split("?")[1]).get("cursor");
const stepOf = path => Number(cursorOf(path)?.slice(1) ?? 0);

const numbers = ({ star, tries, successes, destroyed }) => [star, tries, successes, destroyed];
const uses = ({ source, grade, tries, successes }) => [source, grade, tries, successes];

/** 하루를 모두 받는다. reply 는 종류와 cursor 로 응답을 만든다. */
async function load(reply, includesSoul = false) {
    const received = new Map(), calls = [];
    for (const { kind, day } of missing(received, [DAY], includesSoul)) {
        received.set(keyOf(kind, day), await receiveDay(kind, day, async path => {
            calls.push(path);
            return reply(kind, cursorOf(path));
        }));
    }
    return { received, calls };
}

test("단계와 종류별로 세고 받은 것은 계획에서 빠진다", async () => {
    const { received, calls } = await load(kind => page(kind, {
        starforce: [star("1", 17, 18), star("2", 17, 17, { result: "실패" }), star("3", 18, 12, { result: "파괴" }), star("4", 0, 17, { scroll: "17성 강화권" })],
        cube: [cube("5", "블랙 큐브", "유니크", "레전드리"), cube("6", "블랙 큐브", "유니크", "유니크")],
        potential: [],
    }[kind]));
    const all = count(received, [DAY]);
    assert.deepEqual(all.stars.map(numbers), [[18, 1, 0, 1], [17, 2, 1, 0]]);
    assert.equal(all.scrollTries, 1);
    assert.deepEqual(all.sources.map(uses), [["블랙 큐브", "유니크", 2, 1]]);
    assert.deepEqual([...all.perDay], [[DAY, { starforce: 3, potential: 2 }]]);
    assert.deepEqual(namesIn(received), ["가", "나"]);

    // 캐릭터를 골라도 캐릭터별 표는 계정 전체다.
    const one = count(received, [DAY], "나");
    assert.deepEqual(one.stars, []);
    assert.equal(one.scrollTries, 0);
    assert.deepEqual(one.characters, [{ name: "가", starforce: 3, destroyed: 1, potential: 0 }, { name: "나", starforce: 0, destroyed: 0, potential: 2 }]);
    assert.deepEqual([...one.perDay], [[DAY, { starforce: 0, potential: 2 }]]);

    assert.equal(calls.length, 3);
    assert.equal(missing(received, [DAY]).length, 0);
});

for (const crossesDays of [false, true]) {
    test(`다음 장까지 받고 다른 날은 세지 않는다(앞의 날로 이어짐: ${crossesDays})`, async () => {
        const { received, calls } = await load((kind, cursor) => {
            if (kind !== "starforce") return page(kind, []);
            if (!cursor) return page(kind, [star("1", 10, 11)], "c1");
            return crossesDays ? page(kind, [star("2", 10, 11), star("3", 10, 11, { date: "2026-12-20" })], "c2") : page(kind, [star("2", 10, 11)]);
        });
        assert.deepEqual(calls.slice(0, 2), ["history/starforce?count=1000&date=2026-12-21", "history/starforce?count=1000&cursor=c1"]);
        assert.equal(calls.length, 4);
        assert.equal(count(received, ["2026-12-20", DAY]).stars[0].tries, 2);
    });
}

test("큐브와 재설정의 번호가 같아도 따로 센다", async () => {
    const { received } = await load(kind => page(kind, kind === "starforce" ? [] : [cube("1", kind, "에픽", "에픽")]));
    assert.deepEqual(count(received, [DAY]).sources.map(row => row.source), ["cube", "potential"]);
});

test("결과 문구가 말하는 것을 먼저 따른다", async () => {
    const rose = (id, result, name = "큐브") => ({ ...cube(id, name, "에픽", "유니크"), item_upgrade_result: result });
    const { received } = await load(kind => page(kind, {
        starforce: [star("1", 17, 17, { result: "실패(파괴 방지)" }), star("2", 17, 12, { result: "실패(파괴)" })],
        cube: [rose("3", "성공"), rose("4", "실패"), rose("5", "실패"), rose("6", undefined, "")],
        potential: [],
    }[kind]));
    const all = count(received, [DAY]);
    assert.deepEqual(all.stars.map(numbers), [[17, 2, 0, 1]]);
    assert.deepEqual(all.sources.map(uses), [["큐브", "에픽", 3, 1], ["알 수 없음", "에픽", 1, 1]]);
});

/** 장비별 표의 자료. 응답처럼 나중에 쓴 것부터 적는다. */
const gear = (id, item, stack, time, { name = "큐브", grade = "에픽", character = "나", side = "", type = "", date = DAY } = {}) => ({
    id, cube_type: name, potential_type: type, target_item: item, item_upgrade_result: "실패", upgrade_guarantee_count: stack,
    character_name: character, date_create: `${date}T${time}+09:00`,
    [`before_${side}potential_option`]: [{ value: "a", grade }], [`after_${side}potential_option`]: [{ value: "b", grade: "노멀" }, { value: "c", grade }],
});
const row = (item, character, isAdditional, grade, stack, tries, lastUsed = DAY, isSoul = false) => ({ item, character, isAdditional, isSoul, grade, stack, tries, lastUsed });

test("장비마다 마지막 이력의 등급과 횟수를 낸다", async () => {
    const EVE = "2026-12-20", side = "additional_";
    const pages = {
        [`cube ${DAY}`]: [
            gear("1", "반지", 0, "10:00:00.000", { name: "이벤트 큐브", grade: "유니크" }),
            // 3회 재설정. 세 줄의 시각이 같고 먼저 적힌 줄이 나중이다.
            gear("4", "모자", 6, "09:00:00.991", { grade: "유니크", side }),
            gear("3", "모자", 5, "09:00:00.991", { side }),
            gear("2", "모자", 4, "09:00:00.991", { side }),
            gear("5", "모자", 3, "09:00:00.99", { side }),
            gear("6", "모자", 0, "08:00:00.000", { name: "이벤트 큐브", grade: "레전드리" }),
            gear("7", "반지", 9, "07:00:00.000"),
            gear("8", "", 1, "06:00:00.000"),
            gear("9", "모자", null, "05:00:00.000", { character: "가" }),
        ],
        [`potential ${DAY}`]: [
            gear("1", "모자", 7, "11:00:00.000", { name: "", side, type: "에디셔널 잠재능력" }),
            gear("2", "망토", 1, "04:00:00.000", { name: "", grade: "노멀", type: "잠재능력" }),
        ],
        [`cube ${EVE}`]: [gear("10", "망토", 2, "23:00:00.000", { date: EVE }), gear("11", "신발", 8, "22:00:00.000", { date: EVE })],
    };
    const received = new Map();
    for (const { kind, day } of missing(received, [EVE, DAY])) {
        received.set(keyOf(kind, day), await receiveDay(kind, day, async () => page(kind, pages[`${kind} ${day}`] ?? [])));
    }
    const today = [
        row("모자", "나", true, "에픽", undefined, 5),
        row("반지", "나", false, "유니크", undefined, 2),
        row("모자", "나", false, "레전드리", undefined, 1),
        row("모자", "가", false, "에픽", undefined, 1),
        row("망토", "나", false, "", undefined, 1),
    ];
    assert.deepEqual(gearIn(received, [DAY]), today);
    assert.deepEqual(gearIn(received, [DAY], "가"), [today[3]]);
    assert.deepEqual(gearIn(received, [EVE, DAY]), [...today.slice(0, 4), { ...today[4], tries: 2 }, row("신발", "나", false, "에픽", undefined, 1, EVE)]);
});

test("시각이 같은 세 줄은 응답에 먼저 적힌 것이 마지막이다", async () => {
    // 세 줄이 다음 장으로 갈려도 차례가 같다.
    const { received } = await load((kind, cursor) => kind !== "cube" ? page(kind, []) : !cursor
        ? page(kind, [gear("1", "모자", 0, "09:00:00.000", { grade: "유니크" }), gear("6", "반지", 6, "09:00:00.000")], "c1")
        : page(kind, [gear("3", "모자", 41, "09:00:00.000"), gear("2", "모자", 40, "09:00:00.000"), gear("5", "반지", 5, "09:00:00.000"), gear("4", "반지", 4, "09:00:00.000")]));
    assert.deepEqual(gearIn(received, [DAY]), [row("모자", "나", false, "유니크", undefined, 3), row("반지", "나", false, "에픽", undefined, 3)]);
});

test("재설정은 잠재능력의 종류로 이름을 짓는다", async () => {
    const { cube_type, ...reset } = cube("1", "", "에픽", "에픽");
    const [named, unknown] = await receiveDay("potential", DAY, async () => page("potential", [{ ...reset, potential_type: "잠재능력" }, { ...reset, id: "2" }]));
    assert.deepEqual([named.source, unknown.source], ["잠재능력 재설정", "알 수 없음"]);
});

/** 소울 잠재능력. 명세만 보고 지어냈다. */
const soul = (id, result, before, after, stack, time, character = "나") => ({
    id, character_name: character, date_create: `${DAY}T${time}+09:00`, item_upgrade_result: result, miracle_time_flag: "이벤트 적용되지 않음",
    soul_potential_amplified_grade: 1, target_item: "시험 무기", soul_potential_grade: after, upgrade_guarantee: false, upgrade_guarantee_count: stack,
    before_soul_potential_option: [{ value: "a", grade: before }], after_soul_potential_option: [{ value: "b", grade: after }],
});

test("소울 잠재능력은 고른 때만 맨 뒤에 받는다", async () => {
    const EVE = "2026-12-20";
    const { received, calls } = await load(kind => page(kind, []));
    assert.equal(calls.length, 3);
    // 이미 받은 날에 켜면 소울 잠재능력만, 새 날이 있으면 그날의 나머지를 먼저 받는다.
    assert.deepEqual(missing(received, [EVE, DAY], true).map(({ kind, day }) => keyOf(kind, day)),
        [`starforce ${EVE}`, `cube ${EVE}`, `potential ${EVE}`, `${SOUL} ${DAY}`, `${SOUL} ${EVE}`]);
    received.set(keyOf(SOUL, DAY), await receiveDay(SOUL, DAY, async path => {
        assert.equal(path, "history/soul-potential?count=1000&date=2026-12-21");
        return page(SOUL, []);
    }));
    assert.equal(missing(received, [DAY], true).length, 0);
});

test("하루치씩 떼어 부르고, 소울 잠재능력은 같은 날의 나머지와 묶지 않는다", () => {
    const EVE = "2026-12-20";
    const parts = plan => {
        const taken = [];
        while (plan.length > 0) taken.push(takeDay(plan).map(({ kind, day }) => keyOf(kind, day)));
        return taken;
    };
    const rest = day => ["starforce", "cube", "potential"].map(kind => keyOf(kind, day));
    assert.deepEqual(parts(missing(new Map(), [EVE, DAY])), [rest(DAY), rest(EVE)]);
    // 가장 최근 날만 남으면 그날의 나머지 바로 뒤에 그날의 소울 잠재능력이 온다.
    assert.deepEqual(parts(missing(new Map(rest(EVE).map(key => [key, []])), [EVE, DAY], true)), [rest(DAY), [keyOf(SOUL, DAY)], [keyOf(SOUL, EVE)]]);
});

test("소울 잠재능력에서 모르는 결과는 세지 않고 온 글을 적는다", async () => {
    const { received } = await load(kind => page(kind, {
        [SOUL]: [
            soul("1", "성공", "에픽", "유니크", 0, "12:00:00.000"),
            soul("2", "실패", "에픽", "에픽", 4, "11:00:00.000"),
            // 앞의 두 가지 말고는 등급이 올랐어도 세지 않고 온 글을 남긴다.
            soul("3", "모르는 결과", "레어", "에픽", 3, "10:00:00.000"),
            soul("4", "모르는 결과", "레어", "레어", 2, "09:00:00.000", "가"),
            soul("5", "성공", "레어", "레어", 1, "08:00:00.000"),
            soul("6", null, "레어", "레어", 1, "07:00:00.000"),
        ],
        cube: [gear("1", "시험 무기", 2, "13:00:00.000")],
    }[kind] ?? []), true);
    const all = count(received, [DAY]);
    assert.deepEqual(all.sources.map(uses), [["소울 잠재능력 재설정", "에픽", 2, 1], ["소울 잠재능력 재설정", "레어", 4, 0], ["큐브", "에픽", 1, 0]]);
    assert.deepEqual(all.unknownResults, [{ result: "모르는 결과", tries: 2 }, { result: "빈 글", tries: 1 }, { result: "성공", tries: 1 }]);
    assert.deepEqual(count(received, [DAY], "가").unknownResults, [{ result: "모르는 결과", tries: 1 }]);
    assert.deepEqual(count(received, ["2026-12-20"]).unknownResults, []);
    // 같은 무기의 잠재능력과 따로 묶는다.
    assert.deepEqual(gearIn(received, [DAY]), [
        row("시험 무기", "나", false, "에픽", undefined, 1), row("시험 무기", "나", false, "유니크", undefined, 5, DAY, true), row("시험 무기", "가", false, "레어", 2, 1, DAY, true),
    ]);
    // 소울은 월드가 아니라 무기에 쌓여 월드의 표에 넣지 않는다.
    assert.deepEqual(guaranteesIn(received, [DAY], undefined, () => undefined, odds).map(({ source, stack }) => [source, stack]), [["큐브", 2]]);
});

/** 공용 자료의 줄여 적은 줄을 응답의 꼴로 펴서 받는다. */
async function received(kind, tries) {
    const items = tries.flatMap(({ times = 1, date = DAY, time = "12:00:00.000", before, after, side = "", ...item }) => Array.from({ length: times }, () => ({
        character_name: "가", ...item, date_create: `${date}T${time}+09:00`,
        ...(before === undefined ? {} : { [`before_${side}potential_option`]: [{ value: "a", grade: before }], [`after_${side}potential_option`]: [{ value: "a", grade: after }] }),
    }))).map((item, id) => ({ ...item, id: `${id}` }));
    const days = [...new Set(items.map(item => item.date_create.slice(0, 10)))].sort();
    const all = new Map();
    for (const day of days) all.set(keyOf(kind, day), await receiveDay(kind, day, async () => page(kind, items.filter(item => item.date_create.startsWith(day)))));
    return [all, days];
}

test("확률이 섞여도 보통 범위를 낸다", () => {
    for (const [tries, expected] of samples.ranges) {
        const chances = tries.flatMap(([chance, times]) => Array(times).fill(chance ?? undefined));
        assert.deepEqual([usualRange(chances), usualRange(chances.toReversed())], [expected ?? undefined, expected ?? undefined], JSON.stringify(tries));
    }
    assert.deepEqual([usualText([9, 23]), usualText([0, 0]), usualText(undefined)], ["보통 9~23", "보통 0", ""]);
});

test("스타포스마다 확률을 바꾸는 것을 읽는다", () => {
    for (const { name, star, fields, cut, odds } of samples.starforceReads) assert.deepEqual(starforceOdds(fields, star), { destroyCut: cut, odds }, name);
});

test("스타포스의 단계마다 보통 범위를 낸다", async () => {
    for (const { name, tries, rows } of samples.starforce) {
        const { stars } = count(...await received("starforce", tries), undefined, odds);
        assert.deepEqual(stars.map(row => [...numbers(row), row.usualSuccesses ?? null, row.usualDestroyed ?? null]), rows, name);
    }
});

test("큐브와 재설정을 등급마다 나누고 보통 범위를 낸다", async () => {
    for (const { name, kind = "cube", tries, rows } of samples.cubes) {
        const { sources } = count(...await received(kind, tries), undefined, odds);
        assert.deepEqual(sources.map(row => [row.source, row.grade, row.isMiracle, row.canRise, row.tries, row.successes, row.usual ?? null]), rows, name);
    }
});

test("보장에 쌓은 횟수를 월드마다 낸다", async () => {
    const worldOf = name => samples.worlds[name]?.length === 1 ? samples.worlds[name][0] : undefined;
    for (const { name, tries, character, rows } of samples.stacks) {
        const guarantees = guaranteesIn(...await received("cube", tries), character, worldOf, odds);
        assert.deepEqual(guarantees.map(row => [row.place, row.source, row.grade, row.stack, row.guarantee ?? null]), rows, name);
        assert.ok(guarantees.every(row => row.lastUsed === DAY));
    }
});

test("확률표가 없으면 횟수만 세고 보통 범위와 보장을 비운다", async () => {
    const [stars, cubes] = [await received("starforce", samples.starforce[0].tries), await received("cube", samples.stacks[0].tries)];
    const [row] = count(...stars).stars;
    assert.deepEqual([row.tries, row.usualSuccesses, row.usualDestroyed], [100, undefined, undefined]);
    assert.deepEqual(count(...cubes).sources.map(row => [row.canRise, row.usual]), [[true, undefined]]);
    assert.equal(guaranteesIn(...cubes, undefined, () => undefined)[0].guarantee, undefined);
});

test("장비마다 스타포스의 횟수와 마지막 별을 낸다", async () => {
    const EVE = "2026-12-20", of = (item, star) => ({ ...star, target_item: item });
    const pages = {
        [DAY]: [
            of("모자", star("1", 17, 18)), of("모자", star("2", 17, 12, { result: "파괴" })), of("장갑", star("3", 5, 6, { character: "나" })),
            of("모자", star("4", 0, 17, { scroll: "17성 강화권" })), star("5", 1, 2),
        ],
        [EVE]: [of("장갑", star("6", 9, 9, { result: "실패(유지)", date: EVE })), of("모자", star("7", 16, 17, { date: EVE }))],
    };
    const received = new Map();
    for (const day of [EVE, DAY]) received.set(keyOf("starforce", day), await receiveDay("starforce", day, async () => page("starforce", pages[day])));
    const row = (item, character, tries, destroyed, lastStar, lastUsed, stars) => ({ item, character, tries, destroyed, lastStar, lastUsed, stars });
    const all = [row("모자", "가", 3, 1, 18, DAY), row("장갑", "나", 1, 0, 6, DAY, "5성 → 6성"), row("장갑", "가", 1, 0, 9, EVE, "9성 그대로")];
    assert.deepEqual(starGearIn(received, [EVE, DAY]), all);
    assert.deepEqual(starGearIn(received, [EVE, DAY], "나"), [all[1]]);
    assert.deepEqual(starGearIn(received, [DAY]), [{ ...all[0], tries: 2 }, all[1]]);
});

test("이어지는 시도만 처음과 마지막 별을 낸다", async () => {
    for (const { name, tries, text } of samples.starChains) {
        const rows = tries.map(([before, after, isScroll], index) => ({ ...star(`${index}`, before, after, { scroll: isScroll ? "강화권" : "" }), target_item: "모자" })).toReversed();
        const received = new Map([[keyOf("starforce", DAY), await receiveDay("starforce", DAY, async () => page("starforce", rows))]]);
        const gear = starGearIn(received, [DAY]);
        assert.equal(gear.length === 0 ? "없음" : gear[0].stars, text ?? undefined, name);
    }
});

test("읽을 수 없는 응답은 0건으로 세지 않는다", async () => {
    for (const body of [
        "{}", '{"count":null}', '{"message":"점검"}', "[]", "null", "x",
        '{"count":0,"starforce_history":{}}', '{"count":1,"starforce_history":[{}]}',
        // 물어본 날의 것이 하나도 없다.
        page("starforce", [star("1", 1, 2, { date: "2026-12-20" })]),
    ]) await assert.rejects(receiveDay("starforce", DAY, async () => body), { message: "응답을 해석하지 못했습니다." }, body);
});

for (const [period, calls] of [[1, 2], [3, 4], [1000, 50]]) {
    test(`cursor 가 끝나지 않으면 ${calls}건에서 멈춘다`, async () => {
        let called = 0;
        await assert.rejects(receiveDay("starforce", DAY, async path => {
            called++;
            return page("starforce", [star(`${stepOf(path)}`, 10, 11)], `c${stepOf(path) % period + 1}`);
        }));
        assert.equal(called, calls);
    });
}

test("장수가 많아도 끝나면 모두 센다", async () => {
    const tries = await receiveDay("starforce", DAY, async path =>
        page("starforce", [star(`${stepOf(path)}`, 10, 11)], stepOf(path) < 48 ? `c${stepOf(path) + 1}` : null));
    assert.equal(tries.length, 49);
});

test("전날 이력은 02:00 부터 부르고, 최근 날의 스타포스부터 받는다", () => {
    const at = (time, days = 1) => recentDays(days, Date.parse(`${time}+09:00`));
    assert.deepEqual(at("2026-12-24T01:59:59"), ["2026-12-22"]);
    assert.deepEqual(at("2026-12-24T02:00:00"), ["2026-12-23"]);
    assert.deepEqual(at("2027-01-01T12:00:00", 3), ["2026-12-29", "2026-12-30", "2026-12-31"]);
    const plan = missing(new Map(), at("2026-12-24T12:00:00", 7));
    assert.equal(plan.length, 21);
    assert.deepEqual(plan.slice(0, 3), ["starforce", "cube", "potential"].map(kind => ({ kind, day: "2026-12-23" })));
});

test("받지 않은 날을 강화하지 않은 날이라고 하지 않는다", () => {
    const [none, some, idle, busy] = ["2026-12-18", "2026-12-19", "2026-12-20", DAY], days = [none, some, idle, busy];
    const received = new Map([[keyOf("starforce", some), []], ...[idle, busy].flatMap(day => ["starforce", "cube", "potential"].map(kind => [keyOf(kind, day), []]))]);
    const tries = { starforce: 1234, potential: 5 }, texts = includesSoul => days.map(day => dayText(received, day, day === busy ? tries : undefined, includesSoul));
    assert.deepEqual(receivedDays(received, days), [idle, busy]);
    assert.deepEqual(texts(false), ["26.12.18 · 받지 않음", "26.12.19 · 일부만 받음", "26.12.20 · 강화 없음", "26.12.21 · 스타포스 1,234회 · 큐브·재설정 5회"]);
    assert.equal(dayText(received, some, tries, false), "26.12.19 · 스타포스 1,234회 · 큐브·재설정 5회 · 일부만 받음");
    // 하루만 볼 때도 덜 받은 날이면 적는다.
    assert.deepEqual([onlyText(received, busy, false), onlyText(received, busy, true), onlyText(received, some, false)].map(text => text.replaceAll("\u00a0", " ").replace(/^12월 \d+일/, "")), ["만 보는 중", "만 보는 중 · 소울 잠재능력은 받지 않음", "만 보는 중 · 일부만 받음"]);
    assert.equal(onlyText(received, "2026-12-07", false), "12월\u00a07일만 보는\u00a0중 · 받지 않음");
    assert.deepEqual([periodText(received, days, false), periodText(received, [idle, busy], false)], ["4일 중 2일 받음", "2일 중"]);

    // 소울 잠재능력을 나중에 고르면 받아 둔 날이 받지 않은 날로 돌아가지 않고, 그것만 받지 않았다고 적는다.
    assert.deepEqual(texts(true).slice(2), ["26.12.20 · 강화 없음 · 소울 잠재능력은 받지 않음", "26.12.21 · 스타포스 1,234회 · 큐브·재설정 5회 · 소울 잠재능력은 받지 않음"]);
    assert.equal(periodText(received, [idle, busy], true), "2일 중 · 소울 잠재능력은 0일 받음");
    received.set(keyOf(SOUL, busy), []);
    assert.equal(periodText(received, days, true), "4일 중 2일 받음 · 소울 잠재능력은 1일 받음");
    received.set(keyOf(SOUL, idle), []);
    assert.deepEqual([periodText(received, days, true), periodText(received, [idle, busy], true)], ["4일 중 2일 받음", "2일 중"]);
});

test("비율과 날짜를 데스크톱처럼 적는다", () => {
    assert.deepEqual([percent(287, 2000), percent(2, 3), percent(0, 0)], ["14.4%", "66.7%", "0.0%"]);
    assert.equal(shortDay("2026-01-05"), "26.1.5");
});
