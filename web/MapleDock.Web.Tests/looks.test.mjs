// 고르기 카드의 캐릭터 그림을 받는 규칙. 화면은 흉내 낸다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { beforeEach, mock, test } from "node:test";

mock.timers.enable({ apis: ["setTimeout", "Date"], now: Date.parse("2026-12-25T09:00+09:00") });
performance.now = () => Date.now();
const LOOK = "https://open.api.nexon.com/static/maplestory/character/look/";
const LATENCY = 100;

const { labelOfKey } = await import("../MapleDock.Web/wwwroot/nexon.js");
const { basicOf, fill, forget, isFilling, keep, move, remember, show, stop } = await import("../MapleDock.Web/wwwroot/looks.js");

/** 부른 캐릭터와 받은 그림의 주소. */
let calls, images, session;
/** 캐릭터마다 돌려줄 오류 코드나 주소, 빈 그림이 오는 주소. */
let refusals, addresses, blanks;
let shown, hidden, looks;
/** 카드에 맞춘 이름과 레벨. */
let basics;
/** 그림을 받는 버튼과, 그 버튼에 보인 { left, isFilling }. */
const fillButton = {};
const button = () => ({ left: fillButton.hidden ? 0 : Number(fillButton.textContent.match(/\d+/)[0]), isFilling: fillButton.textContent.startsWith("멈추기") });

const picker = {
    placed: () => ({ shown, hidden }),
    lookOf: ({ label }) => looks.get(label),
    setLook: ({ label }, address) => looks.set(label, address),
    setBasic: ({ ocid }, { character_level }) => basics.push(`${ocid}${character_level}`),
};
/** top 은 화면에서 카드가 놓인 높이다. */
const characterOf = (name, top = 0) => ({ label: `label-${name}`, ocid: name, card: { getBoundingClientRect: () => ({ top, bottom: top + 180 }) } });
const saved = () => JSON.parse(session.get("looks") ?? "null");
const drawn = () => [...looks.keys()].map(label => label.slice("label-".length)).join("");

globalThis.window = { innerHeight: 800 };
globalThis.document = { querySelector: () => fillButton };
globalThis.Image = class extends EventTarget {
    set src(address) {
        images.push(address);
        const size = blanks.has(address) ? 256 : 300;
        Object.assign(this, { naturalWidth: size, naturalHeight: size });
        queueMicrotask(() => this.dispatchEvent(new Event(blanks.get(address) === "error" ? "error" : "load")));
    }
};

beforeEach(async () => {
    forget();
    await pass(20_000);
    [calls, images, basics, refusals, addresses, blanks, looks] = [[], [], [], {}, {}, new Map(), new Map()];
    session = new Map([["api-key", "test_dummy-key"]]);
    globalThis.sessionStorage = { getItem: name => session.get(name) ?? null, setItem: (name, value) => session.set(name, value) };
    globalThis.localStorage = { getItem: () => null, setItem() {} };
    [shown, hidden] = [[..."abc"].map(name => characterOf(name)), []];
    globalThis.fetch = (url, { signal }) => new Promise((resolve, reject) => {
        const { pathname, searchParams } = new URL(url), ocid = searchParams.get("ocid");
        assert.ok(pathname.endsWith("/character/basic"));
        calls.push(ocid);
        signal.addEventListener("abort", () => reject(signal.reason));
        const [status, body] = refusals[ocid] ? [400, { error: { name: refusals[ocid] } }] : [200, { character_level: 200, character_image: ocid in addresses ? addresses[ocid] : LOOK + ocid }];
        setTimeout(() => resolve(new Response(JSON.stringify(body), { status })), LATENCY);
    });
    // 이름표를 셈하는 시간은 시계와 상관없어 미리 셈해 둔다.
    await labelOfKey();
});

async function pass(milliseconds) {
    for (let passed = 0; passed < milliseconds; passed += 10) {
        await new Promise(setImmediate);
        mock.timers.tick(10);
    }
    await new Promise(setImmediate);
}

/** 버튼을 누르고 끝까지 기다린다. 알릴 오류가 있으면 돌려준다. */
async function press(milliseconds = 3000) {
    const filling = fill(picker).then(() => undefined, error => error);
    await pass(milliseconds);
    return filling;
}

test("화면을 여는 것만으로는 부르지 않고 받을 수만 보인다", async () => {
    show(picker);
    await pass(3000);
    assert.equal(calls.length, 0);
    assert.deepEqual(button(), { left: 3, isFilling: false });
});

test("누르면 카드마다 기본 정보 한 건으로 채우고, 다시 눌러도 부르지 않는다", async () => {
    assert.equal(await press(), undefined);
    assert.equal(calls.join(""), "abc");
    assert.equal(drawn(), "abc");
    assert.deepEqual(basics, ["a200", "b200", "c200"], "이름과 레벨도 카드에 맞춘다");
    assert.deepEqual(saved(), { "label-a": `${LOOK}a`, "label-b": `${LOOK}b`, "label-c": `${LOOK}c` });
    assert.deepEqual(button(), { left: 0, isFilling: false });
    show(picker);
    await press();
    assert.equal(calls.length, 3);
    assert.equal(images.length, 3, "보이는 그림은 다시 받지 않는다");
});

test("받는 동안 남은 수를 보인다", async () => {
    const filling = fill(picker);
    assert.deepEqual([button(), isFilling()], [{ left: 3, isFilling: true }, true]);
    await pass(150);
    assert.deepEqual(button(), { left: 2, isFilling: true });
    await pass(3000);
    await filling;
    assert.equal(isFilling(), false);
});

test("새로고침한 뒤에는 적어 둔 주소로 바로 보인다", async () => {
    session.set("looks", JSON.stringify({ "label-a": `${LOOK}a`, "label-b": "" }));
    show(picker);
    await pass(100);
    assert.equal(drawn(), "a");
    assert.deepEqual(button(), { left: 1, isFilling: false }, "받지 못한 것으로 적은 b 는 세지 않는다");
    await press();
    assert.equal(calls.join(""), "c");
});

test("적어 둔 것이 깨졌으면 처음부터 받는다", async () => {
    for (const text of ["{", "null", "[]", "3"]) {
        forget();
        [calls, looks] = [[], new Map()];
        session.set("looks", text);
        await press();
        assert.equal(calls.join(""), "abc", text);
    }
});

test("화면에 보이는 카드부터 받고, 받는 사이 달라진 자리를 따른다", async () => {
    shown = [characterOf("a", -500), characterOf("b", 900), characterOf("c", 100), characterOf("d", 1200)];
    const filling = fill(picker);
    await pass(50);
    shown = [characterOf("a", -900), characterOf("b", 1500), characterOf("c", -300), characterOf("d", 700)];
    await pass(3000);
    await filling;
    assert.equal(calls.join(""), "cdab");
});

test("멈추면 보낸 것까지만 받고, 다시 누르면 남은 것부터 받는다", async () => {
    fill(picker);
    await pass(50);
    stop();
    assert.equal(isFilling(), false);
    await pass(3000);
    assert.equal(calls.join(""), "a");
    assert.ok("label-a" in saved(), "보낸 것은 버리지 않는다");
    assert.deepEqual(button(), { left: 2, isFilling: false });
    await press();
    assert.equal(calls.join(""), "abc");
});

test("멈췄다 바로 다시 눌러도 보낸 것을 또 부르지 않는다", async () => {
    fill(picker);
    await pass(50);
    fill(picker);
    stop();
    await press();
    assert.equal(calls.join(""), "abc");
    assert.equal(drawn(), "abc");
});

test("숨긴 캐릭터는 받지 않고, 이미 아는 그림만 보인다", async () => {
    hidden = [characterOf("x"), characterOf("y")];
    remember(hidden[0], { character_image: `${LOOK}x` });
    show(picker);
    await press();
    assert.equal(calls.join(""), "abc");
    assert.ok(looks.has("label-x") && !looks.has("label-y"));
});

test("조회되지 않는 캐릭터는 건너뛰고, 다른 곳의 그림은 쓰지 않는다", async () => {
    shown = [..."abcdefg"].map(name => characterOf(name));
    refusals = { a: "OPENAPI00003", b: "OPENAPI00004" };
    addresses = { c: null, d: "https://example.com/look", e: "javascript:alert(1)", f: 3 };
    assert.equal(await press(5000), undefined);
    assert.equal(calls.join(""), "abcdefg");
    assert.equal(drawn(), "g");
    await press();
    assert.equal(calls.length, 7, "받지 못한 것을 누를 때마다 다시 부르지 않는다");
});

test("나머지도 안 될 오류면 멈추고 까닭을 알리며, 다시 누르면 이어서 받는다", async () => {
    refusals = { b: "OPENAPI00010" };
    assert.equal((await press()).message, "넥슨 점검 중입니다.");
    assert.equal(calls.join(""), "ab");
    assert.deepEqual(button(), { left: 2, isFilling: false });
    refusals = { b: "OPENAPI00005" };
    assert.equal((await press()).isKeyRejected, true);
    refusals = {};
    assert.equal(await press(), undefined);
    assert.equal(drawn(), "abc");
});

test("하루 몫을 다 썼으면 부르지 않고 알린다", async () => {
    globalThis.localStorage.getItem = () => JSON.stringify({ date: "2026-12-25", count: 970 });
    assert.equal((await press()).isDailyLimit, true);
    assert.equal(calls.length, 0);
});

test("빈 그림이 오면 다음 프레임을 쓰고, 그것도 비었으면 직업 그림을 둔다", async () => {
    blanks = new Map([[`${LOOK}a`, "blank"], [`${LOOK}b`, "blank"], [`${LOOK}b?action=A00.1`, "blank"], [`${LOOK}c`, "error"]]);
    await press();
    assert.deepEqual([...looks], [["label-a", `${LOOK}a?action=A00.1`]]);
    assert.equal(saved()["label-a"], `${LOOK}a?action=A00.1`, "다음에는 되는 주소부터 부른다");
    images.length = 0;
    blanks.clear();
    show(picker);
    await pass(100);
    assert.equal(calls.length, 3);
    assert.equal(drawn(), "abc", "그림만 다시 받아 본다");
    assert.equal(images.length, 2);
});

test("열어 본 캐릭터는 부르지 않고, 새 그림을 옛 그림으로 되돌리지 않는다", async () => {
    remember(shown[0], { character_image: `${LOOK}a` });
    show(picker);
    remember(shown[0], { character_image: `${LOOK}a-new` });
    await press();
    assert.equal(calls.join(""), "bc");
    assert.ok(!looks.has("label-a"), "늦게 온 옛 그림은 버린다");
    show(picker);
    await pass(100);
    assert.equal(looks.get("label-a"), `${LOOK}a-new`);
});

test("키를 지우면 보낸 것까지 끊고 아무것도 적거나 보이지 않는다", async () => {
    const filling = fill(picker);
    await pass(50);
    session.clear();
    forget();
    await pass(3000);
    await filling;
    assert.equal(calls.join(""), "a");
    assert.equal(session.has("looks"), false);
    assert.equal(looks.size, 0);
});

test("저장소에 적지 못해도 이 창에서는 한 번만 받는다", async () => {
    globalThis.sessionStorage.setItem = () => { throw new Error("가득 참"); };
    await press();
    await press();
    assert.equal(calls.join(""), "abc");
    assert.equal(drawn(), "abc");
});

test("닉네임으로 다시 찾아야 하는 캐릭터의 그림은 받지 않는다", async () => {
    shown[1] = characterOf("sealed.ab12.b");
    show(picker);
    assert.deepEqual(button(), { left: 2, isFilling: false });
    await press();
    assert.equal(calls.join(""), "ac");
    assert.deepEqual(button(), { left: 0, isFilling: false });
});

test("이름표가 바뀌면 그림의 주소가 따라간다", async () => {
    remember(shown[0], { character_image: `${LOOK}a` });
    move(shown[0].label, shown[1].label);
    assert.equal(saved()[shown[1].label], `${LOOK}a`);
    move(shown[2].label, shown[0].label);
    assert.equal(saved()[shown[0].label], `${LOOK}a`);
});

test("열기 전에 받은 기본 정보는 오래되기 전까지 열 때 쓴다", async () => {
    const [character] = shown, given = { body: JSON.stringify({ character_image: `${LOOK}found` }), time: new Date() };
    keep(character, given);
    assert.equal(basicOf(character), given);
    assert.equal(saved()[character.label], `${LOOK}found`);
    await press();
    assert.equal(calls.join(""), "bc");
    assert.equal(JSON.parse(basicOf(shown[1]).body).character_level, 200);
    mock.timers.setTime(Date.now() + 15 * 60_000);
    assert.equal(basicOf(character), undefined);
    forget();
    assert.equal(basicOf(shown[1]), undefined);
});
