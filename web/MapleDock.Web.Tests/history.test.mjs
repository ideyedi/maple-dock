// 기록 탭의 고르기와 줄 수. 화면 대신 watchHistory 가 쓰는 만큼만 흉내 낸다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { watchHistory } from "../MapleDock.Web/wwwroot/history.js";

/** 전체와 프리셋 1 에 200일씩 있다. 프리셋 1 은 90일 안에 기록이 없고, 1년은 어느 것이나 전체와 같아 따로 그리지 않았다. comparison 은 두 날 비교의 칸이고, previous 는 다시 그리기 전의 화면이다. */
function open(comparison, previous) {
    const button = (name, value) => ({ dataset: { [name]: value }, closest: () => null });
    const list = view => ({ dataset: { view }, hidden: false, matches: () => true, children: Array.from({ length: 200 }, (_, at) => ({
        dataset: {}, at, focus() { focused = at; }, scrollIntoView() {}, querySelector: selector => selector === `[data-day="${at}일 전"]` || [".day-date", "[data-day]"].includes(selector) && { dataset: { day: `${at}일 전` } },
    })) });
    const count = (view, rows, within) => ({ dataset: within ? { viewOf: view, within, rows } : { view, rows }, matches: () => false });
    const buttons = ["", "1"].map(value => button("preset", value)), ranges = ["30", "90", "365", "0"].map(value => button("range", value)), lists = ["", "1"].map(list);
    const counts = [count("", "200"), count("", "30", "30"), count("", "90", "90"), count("1", "200"), count("1", "0", "30"), count("1", "0", "90")];
    const changedOnly = { addEventListener() {} }, more = { dataset: {}, closest: () => null }, noChange = {}, noDays = {};
    let click, focused;
    const content = {
        dataset: {}, contains: () => false,
        querySelector: selector => ({ ".check input": changedOnly, ".more-days": more, ".no-change": noChange, ".no-days": noDays, "[data-part=ranges]": {}, ".day-compare": comparison })[selector],
        querySelectorAll: selector => ({ "[data-view], [data-view-of]": [...counts, ...lists], "[data-preset]": buttons, "[data-range]": ranges })[selector] ?? [],
        addEventListener: (_, listener) => click = listener,
    };
    watchHistory(content, previous, {});
    return {
        content, buttons, ranges, more, noChange, noDays, click: target => click({ target }), focused: () => focused,
        seen: () => lists.filter(({ hidden }) => !hidden).map(({ dataset, children }) => `${dataset.view || "전체"} ${children.filter(({ hidden }) => !hidden).length}`).join(),
        counted: () => counts.filter(({ hidden }) => !hidden).map(({ dataset }) => `${dataset.within ?? "전체"} ${dataset.rows}`).join(),
    };
}

test("다른 프리셋을 고르면 처음 줄 수로 돌아가고, 이미 고른 것을 다시 누르면 그대로다", () => {
    const { buttons, more, seen, click: press } = open(), click = ({ target }) => press(target);

    assert.equal(seen(), "전체 60");
    click({ target: more });
    assert.equal(seen(), "전체 180");
    click({ target: buttons[0] });
    assert.equal(seen(), "전체 180");
    click({ target: buttons[1] });
    assert.equal(seen(), "1 60");
});

test("기간을 고르면 그 안의 줄과 날수만 보이고, 기간에 기록이 없으면 알린다", () => {
    const { buttons, ranges: [month, quarter, year, all], noChange, noDays, more, click, seen, counted } = open();
    click(month);
    assert.deepEqual([seen(), counted(), more.hidden], ["전체 30", "30 30", true]);
    click(quarter);
    assert.deepEqual([seen(), counted(), more.textContent], ["전체 60", "90 90", "이전 기록 더 보기 (30일 남음)"]);
    click(buttons[1]);
    assert.deepEqual([seen(), counted(), noDays.hidden, noChange.hidden], ["", "90 0", false, true]);
    click(year);
    assert.deepEqual([seen(), counted(), noDays.hidden, year.ariaPressed], ["1 60", "전체 200", true, true]);
    click(all);
    assert.equal(counted(), "전체 200");
});

test("가장 크게 오른 날을 누르면 그 줄까지 펼치고 초점을 옮긴다", () => {
    const { click, seen, focused } = open();
    const gain = at => ({ dataset: {}, closest: () => ({ dataset: { gain: `${at}일 전` } }) });
    click(gain(3));
    assert.deepEqual([seen(), focused()], ["전체 60", 3]);
    click(gain(150));
    assert.deepEqual([seen(), focused()], ["전체 151", 150]);
});

test("두 날 비교에서 고르지 않은 날은 기록이 늘면 새 처음 값이 되고, 고른 날은 남는다", t => {
    Object.assign(globalThis, { document: {}, Option: class { constructor(text, value) { this.value = value; } } });
    t.after(() => { delete globalThis.document; delete globalThis.Option; });
    const comparing = (start, end) => {
        const selects = [1, 2].map(() => ({ options: [], value: "", append(...options) { this.options.push(...options); } }));
        return { dataset: { start: `${start}일 전`, end: `${end}일 전` }, selects, querySelectorAll: () => selects, querySelector: () => ({}), addEventListener() {} };
    };
    let shown, { content } = open(comparing(2, 1));
    const redraw = (start, end) => {
        ({ content } = open(shown = comparing(start, end), content));
        return shown.selects.map(({ value }) => value).join();
    };
    assert.equal(redraw(2, 1), "2일 전,1일 전");
    assert.equal(redraw(30, 0), "30일 전,0일 전");
    shown.selects[0].value = "20일 전";
    assert.equal(redraw(31, 1), "20일 전,1일 전");
});
