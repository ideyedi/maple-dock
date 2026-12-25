// 유니온의 응답에서 화면에 쓰는 것만 남기는 규칙. node --test 로 돌린다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { sampleOf } from "./e2e-samples.mjs";
import { UNION, isUnion, trim } from "../MapleDock.Web/wwwroot/union.js";

const trimmed = (name, response) => JSON.parse(trim(name, JSON.stringify(response)));
/** 안에 든 이름까지 모두. */
const keysOf = value => value && typeof value === "object" ? [...(Array.isArray(value) ? [] : Object.keys(value)), ...Object.values(value).flatMap(keysOf)] : [];

test("부르는 차례는 데스크톱과 같다", () => {
    assert.deepEqual(UNION, ["union", "union-raider", "union-artifact", "union-champion"]);
    assert.ok(isUnion("union") && !isUnion("ability"));
});

test("화면에 쓰는 것만 남는다", () => {
    const names = name => [...new Set(keysOf(trimmed(name, sampleOf(name, 3))))].sort();
    assert.deepEqual(names("union"), ["union_grade", "union_level"]);
    assert.deepEqual(names("union-raider"), ["preset_no", "union_raider_stat", "union_state_stat", "union_state_stat_preset", "use_preset_no"]);
    assert.deepEqual(names("union-artifact"), ["level", "name", "union_artifact_effect", "union_artifact_preset_1", "union_artifact_preset_2", "union_artifact_preset_3", "union_artifact_remain_ap", "use_preset_no"]);
    assert.deepEqual(names("union-champion"), ["champion_badge_total_info", "stat"]);
});

test("챔피언의 이름과 공격대의 블록은 남지 않는다", () => {
    const champion = JSON.stringify(sampleOf("union-champion", 3)), raider = JSON.stringify(sampleOf("union-raider", 3));
    assert.match(champion, /SECRET-CHAMPION/);
    assert.doesNotMatch(trim("union-champion", champion), /SECRET/);
    // 원문은 자리마다 좌표가 있어 크다. 세팅의 다른 응답과 함께 본문의 한도(1MiB)에 들게 남기는 것은 작다.
    const kept = trim("union-raider", raider);
    assert.doesNotMatch(kept, /SECRET/);
    assert.ok(raider.length > 400_000 && Buffer.byteLength(kept) < 32 * 1024, `${raider.length} ${Buffer.byteLength(kept)}`);
});

test("없는 것을 채우지 않고 null 과 모르는 모양은 그대로 둔다", () => {
    assert.deepEqual(trimmed("union-raider", {}), {});
    assert.deepEqual(trimmed("union", { union_level: null }), { union_level: null });
    assert.deepEqual(trimmed("union-artifact", { union_artifact_preset_1: null, union_artifact_effect: "글" }), { union_artifact_preset_1: null, union_artifact_effect: "글" });
    assert.deepEqual(trimmed("union-champion", { champion_badge_total_info: [null, 3, { stat: "가", champion_name: "나" }] }), { champion_badge_total_info: [null, 3, { stat: "가" }] });
});
