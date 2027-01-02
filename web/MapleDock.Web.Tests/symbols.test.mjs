import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { dailyOf, daysText, moveDaily, watchSymbols } from "../MapleDock.Web/wwwroot/symbols.js";

let saved;

beforeEach(() => {
    saved = new Map();
    globalThis.localStorage = { getItem: name => saved.get(name) ?? null, setItem: (name, value) => saved.set(name, value) };
});

test("며칠 걸리는지 올려서 센다", () => {
    for (const [left, daily, expected] of [[480, "20", "약 24일"], [481, "20", "약 25일"], [1, "99999", "약 1일"], [27766, "1", "약 27,766일"], [480, "", ""], [480, "0", ""], [480, "000", ""]]) assert.equal(daysText(left, daily), expected);
});

test("이름표가 바뀌면 따라가고, 이미 있으면 둘 다 둔다", () => {
    saved.set("symbols", JSON.stringify({ a: { arcane: "20" }, c: { arcane: "5" } }));
    moveDaily("a", "b");
    moveDaily("c", "b");
    moveDaily("x", "b");
    assert.deepEqual([dailyOf("a"), dailyOf("b"), dailyOf("c")], [undefined, { arcane: "20" }, { arcane: "5" }]);
});

/** 두 칸을 새로 그린다. 칸마다 type 으로 적는다. */
function draw(picks) {
    const inputs = ["authentic", "arcane"].map(daily => {
        const input = { dataset: { daily }, value: "", parentElement: {}, nextElementSibling: {}, closest: () => ({ querySelectorAll: () => [] }), addEventListener: (_, listen) => input.type = text => { input.value = text; listen(); } };
        return input;
    });
    watchSymbols({ querySelectorAll: () => inputs }, picks, () => "a");
    return inputs;
}

test("다른 창에서 고친 수를 옛것으로 덮지 않는다", () => {
    const picks = {}, [authentic, arcane] = draw(picks);
    arcane.type("20");
    saved.set("symbols", JSON.stringify({ a: { arcane: "30" } }));
    assert.equal(draw(picks)[1].value, "30");
    authentic.type("10");
    assert.deepEqual(dailyOf("a"), { arcane: "30", authentic: "10" });
});

test("저장하지 못해도 다시 그릴 때 이어진다", () => {
    const picks = {}, { setItem } = globalThis.localStorage;
    globalThis.localStorage.setItem = () => { throw Error("막힘"); };
    const [authentic, arcane] = draw(picks);
    authentic.type("10");
    arcane.type("20");
    assert.deepEqual(draw(picks).map(({ value }) => value), ["10", "20"]);
    globalThis.localStorage.setItem = setItem;
    draw(picks)[1].type("25");
    assert.deepEqual(dailyOf("a"), { authentic: "10", arcane: "25" });
});

test("깨진 값은 없는 것으로 친다", () => {
    for (const text of ["{", "null", "[]", "3", '{"a":null}', '{"a":"20"}', '{"a":[]}']) {
        saved.set("symbols", text);
        assert.equal(dailyOf("a"), undefined, text);
    }
});
