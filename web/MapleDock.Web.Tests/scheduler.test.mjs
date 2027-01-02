// 일정 탭의 거르기와, 저절로 다시 받을 때. node --test 로 돌린다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { koreanDay } from "../MapleDock.Web/wwwroot/nexon.js";
import { arrange, dueResponses, fitPotions, isSameBossWeek, loosen, readFilter, readPotions, saveFilter, togglePotion, turnedOff } from "../MapleDock.Web/wwwroot/scheduler.js";

// 일정은 키가 있을 때만 받는다.
globalThis.sessionStorage = { getItem: () => "test_dummy-key" };

const entry = (name, change) => ({ name, cycle: "bossWeekly", isRegistered: true, isDone: false, isRemaining: true, isWorth: false, ...change });
const entries = [
    entry("가", { isDone: true, isRemaining: false }),
    entry("나", { isWorth: true }),
    entry("다", { cycle: "bossMonthly", isRegistered: false, isWorth: true }),
    entry("라", { cycle: "bossDaily", isDone: true, isRemaining: false, isRegistered: false }),
    entry("마", { cycle: "새 주기" }),
];
const names = (filter, registeredOnly = false) => arrange(entries, { filter, registeredOnly }).shown.map(({ name }) => name).join("");

test("버튼마다 맞는 보스만 남는다", () => {
    const shown = ["all", "remaining", "worth", "done", "bossWeekly", "bossMonthly", "bossDaily"].map(filter => names(filter));
    assert.deepEqual(shown, ["가나다라마", "나다마", "나다", "가라", "가나", "다", "라"]);
});

test("등록한 항목만 보는 것은 다른 조건과 함께 걸린다", () => {
    assert.deepEqual(["all", "worth", "done", "bossDaily"].map(filter => names(filter, true)), ["가나마", "나", "가", ""]);
});

test("목표 보스를 가리는 거르기만 푼다", () => {
    const target = entry("바", { isRegistered: false });
    assert.deepEqual(loosen({ filter: "remaining", registeredOnly: false }, target), {});
    assert.deepEqual(loosen({ filter: "bossWeekly", registeredOnly: true }, target), { registeredOnly: false });
    assert.deepEqual(loosen({ filter: "done", registeredOnly: true }, entry("바")), { filter: "all" });
    assert.deepEqual(loosen({ filter: "worth", registeredOnly: true }, target), { filter: "all", registeredOnly: false });
    // 주간 보스에서는 보스를 훑으러 온다.
    assert.deepEqual(["all", "remaining", "worth", "done", "bossWeekly"].map(filter => loosen({ filter, registeredOnly: true }).filter), [undefined, undefined, undefined, "all", undefined]);
});

test("끝낸 수는 남은 것으로 세고, 서버가 준 수가 있으면 그것을 쓴다", () => {
    const count = fixed => {
        const { done, total } = arrange(entries, { filter: "all", registeredOnly: true }, fixed);
        return [done, total];
    };
    assert.deepEqual(count(undefined), [1, 3]);
    assert.deepEqual(count({ done: 7, total: 12 }), [7, 12]);
    assert.deepEqual(count({ done: undefined, total: 12 }), [1, 12]);
    assert.deepEqual(count({ done: 0, total: undefined }), [0, 3]);
    assert.deepEqual(count({ done: 0, total: 0 }), [0, 0]);
});

test("끝냈는지 알 수 없는 항목은 보이되 세지 않는다", () => {
    const unknown = entry("바", { isUnknown: true });
    const { shown, done, total } = arrange([...entries, unknown], { filter: "all", registeredOnly: true });
    assert.deepEqual([shown.includes(unknown), done, total], [true, 1, 3]);
    assert.equal(arrange([unknown], { filter: "all", registeredOnly: false }).total, 0);
});

test("저장한 거르기가 없거나 깨졌으면 모두 보인다", () => {
    const read = value => {
        globalThis.localStorage = { getItem: () => value };
        try {
            return readFilter();
        } finally {
            delete globalThis.localStorage;
        }
    };
    const all = { filter: "all", registeredOnly: false };
    for (const broken of [null, "{", "null", "[]", "3", '{"filter":"toString","registeredOnly":"true"}', '{"filter":["done"],"registeredOnly":1}']) assert.deepEqual(read(broken), all, broken);
    assert.deepEqual(read('{"filter":"없어진 버튼","registeredOnly":true}'), { filter: "all", registeredOnly: true });
    assert.deepEqual(read('{"filter":"worth"}'), { filter: "worth", registeredOnly: false });
});

test("거르기는 바꾼 것만 바뀌고, 저장하지 못하면 창을 닫을 때까지 남는다", () => {
    let stored = null, isFull = false;
    globalThis.localStorage = { getItem: () => stored, setItem: (_, value) => {
        if (isFull) throw new Error("가득 참");
        stored = value;
    } };
    try {
        saveFilter({ filter: "worth" });
        saveFilter({ registeredOnly: true });
        assert.deepEqual(readFilter(), { filter: "worth", registeredOnly: true });
        isFull = true;
        saveFilter({ filter: "remaining" });
        assert.deepEqual(readFilter(), { filter: "remaining", registeredOnly: true });
        isFull = false;
        saveFilter({ registeredOnly: false });
        assert.deepEqual(JSON.parse(stored), { filter: "remaining", registeredOnly: false });
        stored = null;
        assert.deepEqual(readFilter(), { filter: "all", registeredOnly: false }, "키와 함께 지우면 처음 값이다");
    } finally {
        delete globalThis.localStorage;
    }
});

const at = time => new Date(`2026-12-24T${time}Z`);

test("날짜는 한국 자정에 바뀐다", () => {
    assert.equal(koreanDay(at("14:59:59.999")), "2026-12-24");
    assert.equal(koreanDay(at("15:00")), "2026-12-25");
});

test("오늘 받은 일정은 15분이 지나야 그것만 다시 받는다", () => {
    for (const isOpening of [true, false]) {
        const due = (received, tried, now) => dueResponses({ scheduler: at(received), basic: at("00:00"), stat: at("00:00") }, at(tried), at(now), { isOpening });
        assert.deepEqual(due("05:00", "05:00", "05:14:59"), []);
        assert.deepEqual(due("05:00", "05:00", "05:15"), ["scheduler"]);
        assert.deepEqual(due("05:00", "05:20", "05:30"), [], "불러 보았으면 실패했어도 기다린다");
        assert.deepEqual(due("05:00", "05:20", "05:35"), ["scheduler"]);
    }
});

test("날이 바뀌면 15분 안이어도 다시 받고, 어제 불러 본 것은 세지 않는다", () => {
    const times = { scheduler: at("14:55"), basic: at("14:55"), stat: at("14:40") };
    assert.deepEqual(dueResponses(times, at("14:55"), at("15:05"), { isOpening: true }), ["scheduler", "stat"]);
    assert.deepEqual(dueResponses(times, at("14:55"), at("15:05"), { isOpening: false }), ["scheduler", "stat"]);
});

test("오늘 받은 것이 없으면 탭을 열 때마다 부르고, 창으로 돌아올 때는 15분을 기다린다", () => {
    const now = at("05:10");
    assert.deepEqual(dueResponses({}, undefined, now, { isOpening: true }), ["scheduler", "basic", "stat"]);
    assert.deepEqual(dueResponses({}, at("05:00"), now, { isOpening: true }), ["scheduler", "basic", "stat"]);
    assert.deepEqual(dueResponses({}, at("05:00"), now, { isOpening: false }), []);
    assert.deepEqual(dueResponses({}, at("04:55"), now, { isOpening: false }), ["scheduler", "basic", "stat"]);
});

test("일정을 주간 보스에서 받았으면 탭을 열 때 보스컷에 쓰는 것만 받는다", () => {
    const due = (times, now, isOpening = true) => dueResponses({ scheduler: at("05:00"), ...times }, undefined, at(now), { isOpening });
    assert.deepEqual(due({}, "05:10"), ["basic", "stat"]);
    assert.deepEqual(due({ basic: at("01:00") }, "05:10"), ["stat"]);
    assert.deepEqual(due({}, "05:20"), ["scheduler", "basic", "stat"]);
    assert.deepEqual(due({}, "05:10", false), []);
});

test("주간 보스의 한 주는 한국 시각 목요일 0시에 바뀐다", () => {
    // 날짜는 데스크톱의 WeeklyBossTests 와 같다. 2026-12-24 가 목요일이다.
    const weekOf = day => ["2026-12-17", "2026-12-24", "2026-12-31"].filter(first => isSameBossWeek(new Date(`${day}T00:00+09:00`), new Date(`${first}T00:00+09:00`))).join();
    assert.deepEqual(["2026-12-23", "2026-12-24", "2026-12-30", "2026-12-31", "2027-01-03"].map(weekOf), ["2026-12-17", "2026-12-24", "2026-12-24", "2026-12-31", "2026-12-31"]);
    assert.equal(isSameBossWeek(new Date("2026-12-23T23:59:59.999+09:00"), new Date("2026-12-24T00:00+09:00")), false);
});

// Core 의 PotionTests 와 같은 규칙이다.
const potions = new Map(Object.entries({
    free: { kinds: [], takesSlot: false },
    red: { kinds: ["별", "보공"], takesSlot: true },
    blue: { kinds: ["별", "방무"], takesSlot: true },
    killer: { kinds: ["보공", "고급비약"], takesSlot: true },
    hero: { kinds: ["고급비약"], takesSlot: true },
    legend: { kinds: ["공마"], takesSlot: true },
    stone: { kinds: [], takesSlot: true },
}));
const toggled = (...ids) => ids.reduce((picked, id) => togglePotion(picked, id, potions), []);

test("물약을 다시 누르면 끄고, 함께 쓸 수 없는 것은 저절로 끈다", () => {
    assert.deepEqual(toggled("free", "red", "free"), ["red"]);
    assert.deepEqual(toggled("free", "red", "blue"), ["free", "blue"]);
    assert.deepEqual(toggled("red", "legend", "killer"), ["legend", "killer"]);
});

test("고급 비약은 셋 가운데 하나만 켠다", () => {
    assert.deepEqual(toggled("killer", "hero"), ["hero"]);
    assert.deepEqual(toggled("hero", "red", "killer"), ["killer"]);
});

test("앞 배포에서 저장한 것도 지금 규칙에 맞는 것만 남는다", () => {
    assert.deepEqual(fitPotions(["killer", "free", "hero"], potions), ["free", "hero"]);
    assert.deepEqual(fitPotions(["guild", "red", "legend", "stone", "free", "free"], potions), ["legend", "stone", "free"]);
    assert.deepEqual(togglePotion(["guild", "killer", "hero", "free"], "free", potions), ["hero"]);
});

test("자리는 둘이고 셋째를 켜면 먼저 켠 것이 꺼진다", () => {
    assert.deepEqual(toggled("red", "hero", "free", "stone"), ["hero", "free", "stone"]);
    assert.deepEqual(togglePotion(["없어진 물약", "free"], "red", potions), ["free", "red"]);
});

test("저절로 꺼진 물약과 까닭을 알린다", () => {
    assert.deepEqual(turnedOff(["red", "legend"], "blue", potions), { ids: ["red"], reason: "함께 먹을 수 없어 꺼졌습니다" });
    assert.deepEqual(turnedOff(["red", "hero"], "killer", potions), { ids: ["red", "hero"], reason: "함께 먹을 수 없어 꺼졌습니다" });
    assert.deepEqual(turnedOff(["red", "hero"], "stone", potions), { ids: ["red"], reason: "둘까지라 먼저 고른 것이 꺼졌습니다" });
    // 스스로 끈 것과 자리가 남은 것은 알리지 않는다.
    assert.equal(turnedOff(["red", "hero"], "red", potions), undefined);
    assert.equal(turnedOff(["red"], "hero", potions), undefined);
});

test("저장한 물약이 없거나 깨졌으면 흙도핑이다", () => {
    const cheap = ["seiram", "extreme", "red-star"];
    const read = value => {
        globalThis.localStorage = { getItem: () => value };
        try {
            return readPotions();
        } finally {
            delete globalThis.localStorage;
        }
    };
    for (const broken of [null, "{", "{}", "[1]"]) assert.deepEqual(read(broken), cheap);
    assert.deepEqual(read("[]"), []);
    assert.deepEqual(read('["honor"]'), ["honor"]);
});
