// 강화 이력을 세는 규칙. 자료와 기대값은 데스크톱의 EnhancementTests.cs 와 같다. 한쪽을 바꾸면 다른 쪽도 고친다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { count, keyOf, missing, namesIn, percent, receiveDay, recentDays, shortDay } from "../MapleDock.Web/wwwroot/enhancement-history.js";

const DAY = "2026-12-21";

const star = (id, before, after, { result = "성공", date = DAY, scroll = "", character = "가" } = {}) => ({
    id, item_upgrade_result: result, before_starforce_count: before, after_starforce_count: after,
    upgrade_item: scroll, character_name: character, date_create: `${date}T17:28:31.000+09:00`,
});
const cube = (id, name, before, after) => ({
    id, cube_type: name, character_name: "나", date_create: `${DAY}T01:00:00.000+09:00`,
    before_potential_option: [{ value: "a", grade: before }], after_potential_option: [{ value: "b", grade: after }],
});
const page = (kind, items, next = null) => JSON.stringify({ count: items.length, next_cursor: next, [`${kind}_history`]: items });
const cursorOf = path => new URLSearchParams(path.split("?")[1]).get("cursor");
const stepOf = path => Number(cursorOf(path)?.slice(1) ?? 0);

/** 하루를 모두 받는다. reply 는 종류와 cursor 로 응답을 만든다. */
async function load(reply) {
    const received = new Map(), calls = [];
    for (const { kind, day } of missing(received, [DAY])) {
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
    assert.deepEqual(all.stars, [{ star: 18, tries: 1, successes: 0, destroyed: 1 }, { star: 17, tries: 2, successes: 1, destroyed: 0 }]);
    assert.equal(all.scrollTries, 1);
    assert.deepEqual(all.sources, [{ source: "블랙 큐브", tries: 2, successes: 1 }]);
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
    assert.deepEqual(all.stars, [{ star: 17, tries: 2, successes: 0, destroyed: 1 }]);
    assert.deepEqual(all.sources, [{ source: "큐브", tries: 3, successes: 1 }, { source: "알 수 없음", tries: 1, successes: 1 }]);
});

test("재설정은 잠재능력의 종류로 이름을 짓는다", async () => {
    const { cube_type, ...reset } = cube("1", "", "에픽", "에픽");
    const [named, unknown] = await receiveDay("potential", DAY, async () => page("potential", [{ ...reset, potential_type: "잠재능력" }, { ...reset, id: "2" }]));
    assert.deepEqual([named.source, unknown.source], ["잠재능력 재설정", "알 수 없음"]);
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

test("비율과 날짜를 데스크톱처럼 적는다", () => {
    assert.deepEqual([percent(287, 2000), percent(2, 3), percent(0, 0)], ["14.4%", "66.7%", "0.0%"]);
    assert.equal(shortDay("2026-01-05"), "26.1.5");
});
