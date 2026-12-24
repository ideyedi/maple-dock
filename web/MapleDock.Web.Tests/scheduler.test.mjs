// 일정 탭의 거르기와, 저절로 다시 받을 때. node --test 로 돌린다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { koreanDay } from "../MapleDock.Web/wwwroot/nexon.js";
import { arrange, dueResponses } from "../MapleDock.Web/wwwroot/scheduler.js";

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
