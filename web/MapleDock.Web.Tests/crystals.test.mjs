// 주간 보스의 결정 통계를 더하고 적는 것. 자료와 기대값은 데스크톱과 함께 쓴다. node --test 로 돌린다.
import assert from "node:assert/strict";
import fs from "node:fs";
import { test } from "node:test";
import { tilesOf } from "../MapleDock.Web/wwwroot/crystals.js";

const { characters, sums } = JSON.parse(fs.readFileSync(new URL("../../windows/MapleDock.Tests/Fixtures/weekly-crystals.json", import.meta.url), "utf8"));
// 화면에 적혀 오는 글이다. Core 의 것과 같은지는 WeeklyBossTests.cs 가 본다.
const notes = { cleared: "판매 한도는 메이플ID마다 90개", meso: "혼자 잡았을 때의 값", left: "게임에 등록한 보스만", noWeekly: "등록한 주간 보스가 없습니다", missing: ", 0마리 빠짐" };

test("여러 캐릭터의 결정을 데스크톱과 같게 더하고 적는다", () => {
    for (const { of, tiles } of sums) assert.deepEqual(tilesOf(of.map(name => characters[name].row), notes), tiles, of.join(" + "));
});

test("값을 데스크톱처럼 만 단위로 끊는다", () => {
    const text = meso => tilesOf([`1 ${meso} 0`], notes)[1][0];
    assert.deepEqual([1, 10_000, 100_000_000, 100_000_001, 1_234_567_890_123, 90 * 5_387_000_000].map(text), ["1", "1만", "1억", "1억 1", "1조 2345억 6789만 123", "4848억 3000만"]);
});

test("모르는 수가 열을 넘어도 그대로 적는다", () => {
    assert.equal(tilesOf(Array(20).fill("1 0 1"), notes)[1][1], "혼자 잡았을 때의 값, 20마리 빠짐");
});
