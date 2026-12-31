// 닉네임으로 찾을 때 넥슨과 화면 조각을 부르는 차례. 화면은 무엇을 해도 되는 것으로 흉내 낸다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { beforeEach, mock, test } from "node:test";

mock.timers.enable({ apis: ["setTimeout", "Date"], now: 0 });
performance.now = () => Date.now();
const LATENCY = 100, WORLD = "스카니아";

/** 무엇을 읽고 불러도 저를 돌려주는 요소. given 만 정한 대로다. */
const stub = (given = {}) => new Proxy(() => {}, {
    get: (_, name) => name in given ? given[name] : name === "querySelectorAll" ? () => [] : name === "then" ? undefined : name === Symbol.toPrimitive ? () => "" : name === Symbol.iterator ? () => [].values() : stub(),
    set: (_, name, value) => {
        given[name] = value;
        return true;
    },
    apply: () => stub(),
});
const storage = () => {
    const saved = new Map();
    return { getItem: name => saved.get(name) ?? null, setItem: (name, value) => saved.set(name, String(value)), removeItem: name => saved.delete(name) };
};
const worlds = stub({ querySelectorAll: () => [stub({ dataset: { world: WORLD } })] });
globalThis.sessionStorage = storage();
globalThis.localStorage = storage();
globalThis.ResizeObserver = globalThis.IntersectionObserver = class { observe() { } };
globalThis.window = stub();
globalThis.document = stub({
    body: { dataset: { lookup: "ab12" } },
    getElementById: id => id === "worlds" ? worlds : stub(),
    // 목록의 조각에는 가짜 서버가 받은 캐릭터를 그대로 적는다.
    createElement: () => {
        const template = { get content() { return stub({ querySelectorAll: () => JSON.parse(template.innerHTML).map(({ ocid, character_name, world_name, character_level }) => stub({ dataset: { character: ocid, name: character_name, world: world_name, level: character_level } })) }); } };
        return template;
    },
});
// 압축하는 시간은 시계와 상관없다.
delete globalThis.CompressionStream;

const { find, watch } = await import("../MapleDock.Web/wwwroot/library.js");
const { fetchNexon } = await import("../MapleDock.Web/wwwroot/nexon.js");

/** 부른 것 [시각, 이름]. 시각은 시험을 시작한 뒤 지난 시간이다. */
let calls;
/** 이름마다 200 대신 줄 상태. */
let refusals;
/** 연 캐릭터의 이름. */
let opened;
let start;
watch({ onAdded: ({ name }) => opened.push(name) });

globalThis.fetch = (address, { body, signal }) => new Promise((resolve, reject) => {
    const url = new URL(address, "https://x"), name = url.pathname.split("/").pop();
    calls.push([Date.now() - start, name]);
    signal.addEventListener("abort", () => reject(signal.reason));
    const answers = {
        id: () => ({ ocid: `sealed.ab12.${url.searchParams.get("character_name")}` }),
        basic: () => ({ character_name: url.searchParams.get("ocid").split(".").pop(), world_name: WORLD, character_class: "비숍", character_level: 270 }),
        stat: () => ({}),
        characters: () => JSON.parse(body).account_list.flatMap(({ character_list }) => character_list),
        overview: () => ({}),
    };
    const status = refusals[name] ?? 200;
    setTimeout(() => resolve(new Response(status === 200 ? JSON.stringify(answers[name]()) : "", { status })), LATENCY);
});

async function pass(milliseconds) {
    for (let passed = 0; passed <= milliseconds; passed += 10) {
        for (let n = 0; n < 3; n++) await new Promise(setImmediate);
        mock.timers.tick(10);
    }
}

/** 폼에 닉네임을 넣고 찾는다. 돌려주는 것은 폼에 적힌 까닭이다. */
async function look(name) {
    const error = {};
    find({ elements: [{ value: name }, { textContent: "보기" }], querySelector: () => error });
    await pass(3000);
    return error.textContent;
}
const names = () => calls.map(([, name]) => name).sort().join();

beforeEach(async () => {
    await pass(5000);
    [calls, refusals, opened, start] = [[], {}, [], Date.now()];
});

test("기본 정보와 스탯을 함께, 이어서 목록과 개요를 함께 부르고 연다", async () => {
    assert.equal(await look("하나"), "");
    const at = Object.fromEntries(calls.map(([time, name]) => [name, time]));
    assert.equal(names(), "basic,characters,id,overview,stat");
    assert.equal(at.stat, at.basic);
    assert.ok(at.basic >= at.id + LATENCY && at.characters >= at.basic + LATENCY);
    assert.ok(Math.abs(at.overview - at.characters) < LATENCY);
    assert.deepEqual(opened, ["하나"]);
});

test("스탯을 받지 못해도 열고, 개요는 미리 그리지 않는다", async () => {
    refusals = { stat: 500 };
    assert.equal(await look("둘"), "");
    assert.equal(names(), "basic,characters,id,stat");
    assert.deepEqual(opened, ["둘"]);
});

test("기본 정보를 받지 못하면 열지 않고, 받아 둔 스탯은 다시 찾을 때 쓴다", async () => {
    refusals = { basic: 500 };
    assert.match(await look("셋"), /넥슨 서버 오류/);
    assert.equal(names(), "basic,id,stat");
    assert.deepEqual(opened, []);
    refusals = {};
    calls = [];
    await look("셋");
    assert.equal(names(), "basic,characters,id,overview");
    assert.deepEqual(opened, ["셋"]);
});

test("받지 못한 스탯은 다시 찾을 때 다시 부른다", async () => {
    refusals = { basic: 500, stat: 500 };
    await look("넷");
    refusals = {};
    calls = [];
    await look("넷");
    assert.equal(names(), "basic,characters,id,overview,stat");
});

test("기본 정보를 받지 못했을 때 차례를 기다리던 스탯은 부르지 않는다", async () => {
    // 앞서 부른 것이 있어 스탯은 기본 정보보다 230ms 뒤가 차례다.
    fetchNexon("id?character_name=x").catch(() => {});
    await pass(50);
    refusals = { basic: 500 };
    await look("다섯");
    assert.equal(names(), "basic,id,id");
});
