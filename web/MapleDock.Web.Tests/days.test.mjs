// 저장소(IndexedDB)가 있는 브라우저에서 한 줄을 쓰는 규칙. 실제 브라우저에서는 e2e.mjs 가 본다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import { hasUnsaved, putDay, readDay } from "../MapleDock.Web/wwwroot/days.js";

const KEY = { label: "시험", date: "2026-12-22" };
/** 저장된 줄. 시험이 고치면 다른 창이 고친 것이 된다. */
let saved, isFull;

beforeEach(() => [saved, isFull] = [undefined, false]);

/** 줄 하나만 읽고 쓴다. 거래는 put 까지 하고 끝나고, 가득 찼으면 되돌린다. */
const store = {
    get: () => {
        const request = { result: saved };
        setImmediate(() => request.onsuccess?.({ target: request }));
        return request;
    },
    put: day => { if (!isFull) saved = day; },
};
const database = {
    transaction: () => {
        const transaction = { objectStore: () => store };
        setImmediate(() => setImmediate(() => isFull ? transaction.onabort() : transaction.oncomplete()));
        return transaction;
    },
};
globalThis.indexedDB = {
    open: () => {
        const request = { result: database };
        setImmediate(() => request.onsuccess());
        return request;
    },
};

test("더 받는 동안 다른 창이 고친 것을 앞서 읽은 값으로 덮지 않는다", async () => {
    const before = { ...KEY, received: Date.now(), character_level: 270, final_stat: [] };
    await putDay(before);
    // 심볼을 받는 동안 다른 창이 스탯을 받았다.
    saved = { ...before, final_stat: [1], stats: [2] };
    await putDay({ ...KEY, symbol: [] }, before);
    assert.deepEqual(await readDay(KEY.label, KEY.date), { ...before, final_stat: [1], stats: [2], symbol: [] });
    // 그사이 줄이 사라졌어도 더 받은 것만 있는 줄을 만들지 않는다.
    saved = undefined;
    await putDay({ ...KEY, symbol: [] }, before);
    assert.deepEqual(saved, { ...before, symbol: [] });
});

test("더 받은 것을 저장하지 못해도 앞서 받은 값과 함께 이 창에 남고, 저장이 되면 옮긴다", async () => {
    const before = { ...KEY, received: Date.now(), character_level: 270, final_stat: [1] };
    saved = before;
    isFull = true;
    await putDay({ ...KEY, final_stat: [2], stats: [] }, before);
    const whole = { ...before, final_stat: [2], stats: [] };
    assert.deepEqual([await readDay(KEY.label, KEY.date), saved, hasUnsaved()], [whole, before, true]);
    isFull = false;
    await putDay({ ...KEY, symbol: [] }, whole);
    assert.deepEqual([await readDay(KEY.label, KEY.date), hasUnsaved()], [{ ...whole, symbol: [] }, false]);
});
