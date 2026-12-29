// 만료 탭의 종류 고르기. 화면 대신 watchKinds 가 쓰는 만큼만 흉내 낸다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { watchKinds } from "../MapleDock.Web/wwwroot/expiration.js";

test("고른 종류의 줄만 보이고, 없으면 없다고 알린다", () => {
    const kinds = ["", "Equipment", "Pet", "Cash"].map(filter => ({ dataset: { filter } }));
    const rows = ["Cash", "Pet", "Cash"].map(category => ({ dataset: { category }, hidden: false }));
    const scroll = { hidden: false }, noMatch = { hidden: true };
    const picks = {};
    let click;
    const watch = () => watchKinds({
        querySelectorAll: selector => ({ "[data-filter]": kinds, "[data-category]": rows })[selector],
        querySelector: selector => ({ ".scroll": scroll, ".no-match": noMatch })[selector],
        addEventListener: (_, listener) => click = listener,
    }, picks);
    watch();
    const press = target => click({ target: { closest: () => target } });
    const seen = () => [rows.map(row => row.hidden ? "-" : row.dataset.category[0]).join(""), scroll.hidden, noMatch.hidden];

    press(kinds[3]);
    assert.deepEqual(seen(), ["C-C", false, true]);
    assert.deepEqual(kinds.map(kind => kind.ariaPressed), [false, false, false, true]);
    press(null);
    assert.deepEqual(seen(), ["C-C", false, true], "버튼 밖을 누르면 그대로다");
    press(kinds[1]);
    assert.deepEqual(seen(), ["---", true, false]);
    press(kinds[0]);
    assert.deepEqual(seen(), ["CPC", false, true]);
    press(kinds[2]);
    for (const row of rows) row.hidden = false;
    watch();
    assert.deepEqual(seen(), ["-P-", false, true], "새로 그려도 고른 종류가 남는다");
    assert.doesNotThrow(() => watchKinds({ querySelectorAll: () => [], querySelector: () => null, addEventListener() {} }, picks), "새로 받은 것이 0개여도 그린다");
});
