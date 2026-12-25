// 기록 탭의 고르기와 줄 수. 화면 대신 watchHistory 가 쓰는 만큼만 흉내 낸다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { watchHistory } from "../MapleDock.Web/wwwroot/history.js";

test("다른 프리셋을 고르면 처음 줄 수로 돌아가고, 이미 고른 것을 다시 누르면 그대로다", () => {
    const button = preset => ({ dataset: { preset } });
    const list = view => ({ dataset: { view }, children: Array.from({ length: 200 }, () => ({ dataset: {}, focus() {} })), matches: () => true });
    const buttons = ["", "1"].map(button), lists = ["", "1"].map(list);
    const changedOnly = { addEventListener() {} }, more = { dataset: {} }, noChange = {};
    let click;
    watchHistory({
        dataset: {},
        querySelector: selector => ({ ".check input": changedOnly, ".more-days": more, ".no-change": noChange })[selector],
        querySelectorAll: selector => ({ "[data-view]": lists, "[data-preset]": buttons })[selector],
        addEventListener: (_, listener) => click = listener,
    });
    const seen = () => lists.filter(({ hidden }) => !hidden).map(({ dataset, children }) => `${dataset.view || "전체"} ${children.filter(({ hidden }) => !hidden).length}`).join();

    assert.equal(seen(), "전체 60");
    click({ target: more });
    assert.equal(seen(), "전체 180");
    click({ target: buttons[0] });
    assert.equal(seen(), "전체 180");
    click({ target: buttons[1] });
    assert.equal(seen(), "1 60");
});
