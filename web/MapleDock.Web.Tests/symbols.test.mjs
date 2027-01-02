import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { dailyOf, daysText, moveDaily } from "../MapleDock.Web/wwwroot/symbols.js";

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

test("깨진 값은 없는 것으로 친다", () => {
    for (const text of ["{", "null", "[]", "3", '{"a":null}', '{"a":"20"}', '{"a":[]}']) {
        saved.set("symbols", text);
        assert.equal(dailyOf("a"), undefined, text);
    }
});
