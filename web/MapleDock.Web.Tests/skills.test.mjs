// 스킬 탭의 고르기, 검색, 받는 차례. 화면 없이 돈다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { arrange, receiveEach } from "../MapleDock.Web/wwwroot/skills.js";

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

/** 이름마다 걸리는 시간(ms)과 오류. 온 차례와 그린 차례를 적는다. */
async function receive(plan) {
    const log = [];
    const call = async (name, stopping) => {
        const { wait = 0, error, isUnsent } = plan[name];
        await new Promise(resolve => setTimeout(resolve, wait));
        // 아직 보내지 않은 호출은 멈추면 끝난다.
        if (isUnsent) stopping.throwIfAborted();
        log.push(`${name} 옴`);
        if (error) throw error;
        return name;
    };
    const { failure } = await receiveEach(Object.keys(plan), call, async (name, body) => {
        if (plan[name].undrawn) throw plan[name].undrawn;
        log.push(body);
    });
    return { log, failure };
}
const limited = Object.assign(new Error("그 자료만"), { isLimited: true });
const fatal = new Error("점검");

test("온 것부터 그리되 앞의 것을 앞지르지 않는다", async () => {
    assert.deepEqual((await receive({ a: { wait: 20 }, b: {}, c: { wait: 40 } })).log, ["b 옴", "a 옴", "a", "b", "c 옴", "c"]);
});

test("그 자료만의 오류면 나머지를 마저 받고 알린다", async () => {
    const { log, failure } = await receive({ a: { undrawn: limited }, b: { error: limited }, c: { wait: 20, isUnsent: true } });
    assert.deepEqual(log, ["a 옴", "b 옴", "c 옴", "c"]);
    assert.equal(failure, limited);
});

test("계속해도 소용없는 오류면 보내지 않은 것을 그만두고, 보낸 것은 그린다", async () => {
    const { log, failure } = await receive({ a: { error: limited }, b: { wait: 30 }, c: { wait: 10, error: fatal }, d: { wait: 20, isUnsent: true } });
    assert.deepEqual(log, ["a 옴", "c 옴", "b 옴", "b"]);
    assert.equal(failure, fatal);
});
