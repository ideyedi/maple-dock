// 스킬 탭의 고르기와 검색. 화면 없이 돈다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { arrange } from "../MapleDock.Web/wwwroot/skills.js";

const skill = (name, effect = "", summary = "") => ({ name, effect, summary });
const [slash, storm, guard, own] = [skill("Slash", "적 8명"), skill("폭풍", "", "하늘을 가른다"), skill("방어", "피해 감소"), skill("내 링크")];
const groups = [{ title: "6차 스킬", skills: [slash, storm] }, { title: "4차 스킬", skills: [guard] }, { title: "링크 스킬", skills: [own] }];
const see = choice => {
    const { chosen, shown, selected } = arrange(groups, { group: "", query: "", selected: undefined, ...choice });
    return [chosen, shown.map(({ title, skills }) => `${title}${skills.length}`).join(" "), selected?.name];
};

test("처음은 전체와 첫 스킬이다", () => {
    assert.deepEqual(see({}), ["", "6차 스킬2 4차 스킬1 링크 스킬1", "Slash"]);
    assert.deepEqual(arrange([], { group: "", query: "", selected: undefined }), { chosen: "", shown: [], selected: undefined });
});

test("묶음을 고르면 그것만 보이고 없어진 묶음이면 전체다", () => {
    assert.deepEqual(see({ group: "4차 스킬" }), ["4차 스킬", "4차 스킬1", "방어"]);
    assert.deepEqual(see({ group: "5차 스킬" })[0], "");
});

test("이름, 효과, 설명 어디에 있어도 찾고 대소문자와 앞뒤 공백은 가리지 않는다", () => {
    assert.equal(see({ query: " sLaSh " })[1], "6차 스킬1");
    assert.equal(see({ query: "감소" })[1], "4차 스킬1");
    assert.equal(see({ query: "하늘을 가" })[2], "폭풍");
    assert.equal(see({ query: "링크", group: "6차 스킬" })[1], "", "고른 묶음 안에서만 찾는다");
});

test("고른 스킬은 남아 있으면 그대로, 걸러지면 첫 스킬이다", () => {
    assert.equal(see({ selected: guard })[2], "방어");
    assert.equal(see({ selected: guard, group: "6차 스킬" })[2], "Slash");
    assert.equal(see({ selected: guard, query: "없는 말" })[2], undefined);
});
