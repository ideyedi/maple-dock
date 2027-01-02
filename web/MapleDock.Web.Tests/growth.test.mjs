// 추이의 기간 고르기. 화면 대신 showUnfilled 가 쓰는 만큼만 흉내 낸다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { nearest, showUnfilled } from "../MapleDock.Web/wwwroot/growth.js";

/** counts 는 30일, 90일, 1년, 전체의 [빈 날, 더 받을 날]. 고른 뒤의 기간을 돌려준다. */
function chosen(selected, counts) {
    const ranges = ["30", "90", "365", "0"].map((range, at) => ({ dataset: { range, dayCount: `${counts[at][0]}`, detailCount: `${counts[at][1]}` }, ariaPressed: `${range === selected}` }));
    showUnfilled({
        querySelector: selector => selector === "[data-range][aria-pressed=true]" ? ranges.find(({ ariaPressed }) => String(ariaPressed) === "true") : undefined,
        querySelectorAll: selector => selector === "[data-range]" ? ranges : [],
    });
    return ranges.filter(({ ariaPressed }) => String(ariaPressed) === "true").map(({ dataset }) => dataset.range).join();
}

test("채울 것이 있는 가장 짧은 기간을 고르고, 고른 기간에 있으면 그대로 둔다", () => {
    assert.equal(chosen("90", [[0, 0], [0, 0], [0, 2], [0, 5]]), "365");
    assert.equal(chosen("0", [[0, 0], [0, 0], [0, 2], [0, 5]]), "0");
    // 기록이 가리킨 것은 빈 날이 아니라 더 받을 날이다.
    assert.equal(chosen("90", [[0, 0], [5, 0], [200, 2], [900, 2]]), "365");
    assert.equal(chosen("90", [[0, 0], [0, 0], [200, 0], [900, 0]]), "365");
    assert.equal(chosen("90", [[0, 0], [0, 0], [0, 0], [0, 0]]), "90");
});

// 앱의 GrowthChartTests 도 같은 자료로 본다.
test("가리킨 자리에서 가장 가까운 날을 고른다", () => {
    const days = [1, 2, 6, 11].map(day => ({ date: `2026-12-${String(day).padStart(2, "0")}`, day }));
    assert.deepEqual([0, 0.04, 0.05, 0.1, 0.29, 0.3, 0.74, 0.75, 1].map(at => nearest(days, at).day), [1, 1, 2, 2, 2, 6, 6, 11, 11]);
    // 안내선의 바깥 여백을 가리키면 끝의 날이고, 하루뿐이면 그날이다.
    assert.deepEqual([nearest(days, -0.1).day, nearest(days, 1.2).day, nearest(days.slice(0, 1), 0.7).day], [1, 11, 1]);
});
