// 고르기 카드의 캐릭터 그림을 채우는 규칙. 화면은 흉내 낸다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { beforeEach, mock, test } from "node:test";

mock.timers.enable({ apis: ["setTimeout", "Date"], now: Date.parse("2026-12-25T09:00+09:00") });
performance.now = () => Date.now();
const LOOK = "https://open.api.nexon.com/static/maplestory/character/look/";
const LATENCY = 100;

const { koreanDay } = await import("../MapleDock.Web/wwwroot/nexon.js");
const { forget, remember, start, stop } = await import("../MapleDock.Web/wwwroot/looks.js");

/** 부른 캐릭터와 받은 그림의 주소. */
let calls, images, session;
/** 캐릭터마다 돌려줄 오류 코드나 주소, 빈 그림이 오는 주소. */
let refusals, addresses, blanks;
let shown, hidden, looks;

const picker = {
    placed: () => ({ shown, hidden }),
    lookOf: ({ label }) => looks.get(label),
    setLook: ({ label }, { src }) => looks.set(label, src),
};
/** top 은 화면에서 카드가 놓인 높이다. */
const characterOf = (name, top = 0) => ({ label: `label-${name}`, ocid: name, card: { getBoundingClientRect: () => ({ top, bottom: top + 180 }) } });
const saved = () => JSON.parse(session.get("looks") ?? "null");
const drawn = () => [...looks.keys()].map(label => label.slice("label-".length)).join("");

globalThis.window = { innerHeight: 800 };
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
    [calls, images, refusals, addresses, blanks, looks] = [[], [], {}, {}, new Map(), new Map()];
    session = new Map([["api-key", "test_dummy-key"]]);
    globalThis.sessionStorage = { getItem: name => session.get(name) ?? null, setItem: (name, value) => session.set(name, value) };
    globalThis.localStorage = { getItem: () => null, setItem() {} };
    [shown, hidden] = [[..."abc"].map(name => characterOf(name)), []];
    globalThis.fetch = (url, { signal }) => new Promise((resolve, reject) => {
        const { pathname, searchParams } = new URL(url), ocid = searchParams.get("ocid");
        assert.ok(pathname.endsWith("/character/basic"));
        calls.push(ocid);
        signal.addEventListener("abort", () => reject(signal.reason));
        const [status, body] = refusals[ocid] ? [400, { error: { name: refusals[ocid] } }] : [200, { character_image: ocid in addresses ? addresses[ocid] : LOOK + ocid }];
        setTimeout(() => resolve(new Response(JSON.stringify(body), { status })), LATENCY);
    });
});

async function pass(milliseconds) {
    for (let passed = 0; passed < milliseconds; passed += 10) {
        await new Promise(setImmediate);
        mock.timers.tick(10);
    }
    await new Promise(setImmediate);
}

test("카드마다 기본 정보 한 건으로 그림을 채우고 다시 열면 부르지 않는다", async () => {
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "abc");
    assert.equal(drawn(), "abc");
    assert.deepEqual(saved(), { date: koreanDay(new Date()), addresses: { "label-a": `${LOOK}a`, "label-b": `${LOOK}b`, "label-c": `${LOOK}c` } });
    stop();
    start(picker);
    await pass(3000);
    assert.equal(calls.length, 3);
    assert.equal(images.length, 3, "보이는 그림은 다시 받지 않는다");
});

test("새로고침한 뒤에는 적어 둔 주소로 바로 보인다", async () => {
    session.set("looks", JSON.stringify({ date: koreanDay(new Date()), addresses: { "label-a": `${LOOK}a`, "label-b": "" } }));
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "c", "받지 못한 것으로 적은 b 도 다시 부르지 않는다");
    assert.equal(drawn(), "ac");
});

test("어제 받은 것과 깨진 것은 버리고 새로 받는다", async () => {
    for (const text of [JSON.stringify({ date: "2026-12-24", addresses: { "label-a": `${LOOK}old` } }), "{", "null", "[]", "3"]) {
        forget();
        [calls, looks] = [[], new Map()];
        session.set("looks", text);
        start(picker);
        await pass(3000);
        assert.equal(calls.join(""), "abc", text);
        assert.equal(looks.get("label-a"), `${LOOK}a`, text);
    }
});

test("화면에 보이는 카드부터 받고, 받는 사이 달라진 자리를 따른다", async () => {
    shown = [characterOf("a", -500), characterOf("b", 900), characterOf("c", 100), characterOf("d", 1200)];
    start(picker);
    await pass(50);
    shown = [characterOf("a", -900), characterOf("b", 1500), characterOf("c", -300), characterOf("d", 700)];
    await pass(3000);
    assert.equal(calls.join(""), "cdab");
});

test("화면을 떠나면 보낸 것까지만 받고, 돌아오면 남은 것부터 받는다", async () => {
    start(picker);
    await pass(50);
    stop();
    start(picker);
    stop();
    await pass(3000);
    assert.equal(calls.join(""), "a");
    assert.ok("label-a" in saved().addresses, "보낸 것은 버리지 않는다");
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "abc");
});

test("떠났다 바로 돌아와도 보낸 것을 또 부르지 않는다", async () => {
    start(picker);
    await pass(50);
    stop();
    start(picker);
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "abc");
    assert.equal(drawn(), "abc");
});

test("숨긴 캐릭터는 받지 않고, 이미 아는 그림만 보인다", async () => {
    hidden = [characterOf("x"), characterOf("y")];
    remember(hidden[0], `${LOOK}x`);
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "abc");
    assert.ok(looks.has("label-x") && !looks.has("label-y"));
});

test("조회되지 않는 캐릭터는 건너뛰고, 다른 곳의 그림은 쓰지 않는다", async () => {
    shown = [..."abcdefg"].map(name => characterOf(name));
    refusals = { a: "OPENAPI00003", b: "OPENAPI00004" };
    addresses = { c: null, d: "https://example.com/look", e: "javascript:alert(1)", f: 3 };
    start(picker);
    await pass(5000);
    assert.equal(calls.join(""), "abcdefg");
    assert.equal(drawn(), "g");
    stop();
    start(picker);
    await pass(3000);
    assert.equal(calls.length, 7, "받지 못한 것을 열 때마다 다시 부르지 않는다");
});

test("키, 점검, 끊김처럼 나머지도 안 될 오류면 조용히 멈추고 다음에 다시 받는다", async () => {
    refusals = { b: "OPENAPI00010" };
    start(picker);
    await pass(5000);
    assert.equal(calls.join(""), "ab");
    refusals = {};
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "abbc");
    assert.equal(drawn(), "abc");
});

test("하루 몫을 다 썼으면 부르지 않는다", async () => {
    globalThis.localStorage.getItem = () => JSON.stringify({ date: koreanDay(new Date()), count: 970 });
    start(picker);
    await pass(3000);
    assert.equal(calls.length, 0);
});

test("빈 그림이 오면 다음 프레임을 쓰고, 그것도 비었으면 직업 그림을 둔다", async () => {
    blanks = new Map([[`${LOOK}a`, "blank"], [`${LOOK}b`, "blank"], [`${LOOK}b?action=A00.1`, "blank"], [`${LOOK}c`, "error"]]);
    start(picker);
    await pass(3000);
    assert.deepEqual([...looks], [["label-a", `${LOOK}a?action=A00.1`]]);
    assert.equal(saved().addresses["label-a"], `${LOOK}a?action=A00.1`, "다음에는 되는 주소부터 부른다");
    images.length = 0;
    blanks.clear();
    stop();
    start(picker);
    await pass(3000);
    assert.equal(calls.length, 3);
    assert.equal(drawn(), "abc", "그림만 다시 받아 본다");
    assert.equal(images.length, 2);
});

test("열어 본 캐릭터는 카드 때문에 부르지 않고, 새 그림을 옛 그림으로 되돌리지 않는다", async () => {
    remember(shown[0], `${LOOK}a`);
    start(picker);
    remember(shown[0], `${LOOK}a-new`);
    looks.set("label-a", `${LOOK}a-new`);
    await pass(3000);
    assert.equal(calls.join(""), "bc");
    assert.equal(looks.get("label-a"), `${LOOK}a-new`);
});

test("키를 지우면 보낸 것까지 끊고 아무것도 적거나 보이지 않는다", async () => {
    start(picker);
    await pass(50);
    session.clear();
    forget();
    await pass(3000);
    assert.equal(calls.join(""), "a");
    assert.equal(session.has("looks"), false);
    assert.equal(looks.size, 0);
});

test("키를 지우고 바로 다른 키를 넣어도 앞의 받기가 되살아나지 않는다", async () => {
    start(picker);
    forget();
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "abc");
});

test("날이 바뀌면 새로 받는다", async () => {
    start(picker);
    await pass(3000);
    mock.timers.tick(24 * 60 * 60 * 1000);
    stop();
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "abcabc");
    assert.equal(saved().date, koreanDay(new Date()));
});

test("저장소에 적지 못해도 이 창에서는 한 번만 받는다", async () => {
    globalThis.sessionStorage.setItem = () => { throw new Error("가득 참"); };
    start(picker);
    await pass(3000);
    stop();
    start(picker);
    await pass(3000);
    assert.equal(calls.join(""), "abc");
    assert.equal(drawn(), "abc");
});

test("적는 것에 키, ocid, 이름이 없다", async () => {
    start(picker);
    await pass(3000);
    const { addresses } = saved();
    assert.ok(Object.keys(addresses).every(label => label.startsWith("label-")));
    assert.ok(!session.get("looks").includes("dummy-key"));
});
