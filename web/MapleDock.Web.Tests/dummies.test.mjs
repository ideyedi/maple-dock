import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { beforeOf, dummyOf, moveDummy, saveDummy, STORED } from "../MapleDock.Web/wwwroot/dummies.js";

const RECORD = { damage: "12조", time: "2분", date: "2026-12-28", state: { power: 1 } };
let saved;

beforeEach(() => {
    saved = new Map();
    globalThis.localStorage = { getItem: name => saved.get(name) ?? null, setItem: (name, value) => saved.set(name, value) };
});

test("이름표마다 하나를 두고 지운다", () => {
    assert.equal(dummyOf("a"), undefined);
    assert.equal(saveDummy("a", RECORD) && saveDummy("b", { ...RECORD, time: "3분", state: undefined }), true);
    assert.deepEqual(dummyOf("a"), RECORD);
    assert.equal(dummyOf("b").time, "3분");
    saveDummy("a", undefined);
    assert.equal(dummyOf("a"), undefined);
    assert.equal(dummyOf("b").time, "3분");
});

test("이름표가 바뀌면 기록이 따라가고, 이미 있으면 둘 다 둔다", () => {
    saveDummy("a", RECORD);
    moveDummy("a", "b");
    assert.deepEqual([dummyOf("a"), dummyOf("b")], [undefined, RECORD]);
    const other = { ...RECORD, time: "3분" };
    saveDummy("c", other);
    moveDummy("c", "b");
    moveDummy("x", "b");
    assert.deepEqual([dummyOf("c"), dummyOf("b")], [other, RECORD]);
});

test("바로 앞의 것은 기록과 함께 지우고 옮긴다", () => {
    const before = { ...RECORD, damage: "11조" };
    saveDummy("a", RECORD, before);
    assert.deepEqual([dummyOf("a"), beforeOf("a")], [RECORD, before]);
    moveDummy("a", "b");
    assert.deepEqual([beforeOf("a"), beforeOf("b")], [undefined, before]);
    // 이 이름을 모르는 옛 창은 기록만 바꾸거나 지운다.
    saved.set(STORED, JSON.stringify({ ...JSON.parse(saved.get(STORED)), b: undefined }));
    assert.equal(beforeOf("b"), undefined);
    saveDummy("b", RECORD);
    assert.equal(beforeOf("b"), undefined);
    saveDummy("b", RECORD, before);
    saveDummy("b", undefined);
    assert.deepEqual(JSON.parse(saved.get(STORED)), {});
});

test("깨진 기록은 없는 것으로 친다", () => {
    for (const text of ["{", "null", "[]", "3", '{"a":null}', '{"a":[]}', '{"a":{}}', '{"a":{"damage":"12조","time":"2분"}}', '{"a":{"damage":12,"time":"2분","date":"2026-12-28"}}']) {
        saved.set(STORED, text);
        assert.equal(dummyOf("a"), undefined, text);
        assert.equal(saveDummy("a", RECORD), true, text);
        assert.deepEqual(dummyOf("a"), RECORD, text);
    }
});

test("저장소가 막히면 저장하지 못했다고 알린다", () => {
    globalThis.localStorage = { getItem() { throw new Error("막힘"); }, setItem() { throw new Error("막힘"); } };
    assert.equal(dummyOf("a"), undefined);
    assert.equal(saveDummy("a", RECORD), false);
});
