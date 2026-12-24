// 넥슨 호출의 차례와 간격과 재시도, 키와 식별자가 나가는 곳. 화면 없이 되는 데까지만 본다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { beforeEach, mock, test } from "node:test";

const KEY = "test_dummy-key";
const OCID = "dummy-ocid";
const NEXON = "https://open.api.nexon.com/";
const LATENCY = 100;

// 시계는 시험 전체에서 하나다. nexon.js 가 보낸 시각을 모듈에 기억하므로 되돌리지 않는다.
mock.timers.enable({ apis: ["setTimeout", "Date"], now: 0 });
performance.now = () => Date.now();

const storage = () => {
    const saved = new Map();
    return {
        getItem: name => saved.get(name) ?? null,
        setItem: (name, value) => saved.set(name, String(value)),
        removeItem: name => saved.delete(name),
        text: () => JSON.stringify([...saved]),
    };
};

const { callNexon, hasKey, messageOf, removeKey, saveKey } = await import("../MapleDock.Web/wwwroot/nexon.js");
const { render } = await import("../MapleDock.Web/wwwroot/fragments.js");
const { labelOf, saveChoices } = await import("../MapleDock.Web/wwwroot/choices.js");

/** 보낸 요청. at 은 시험을 시작한 뒤 지난 시간이다. */
let requests;
/** 차례로 돌려줄 응답. 다 쓰면 200 이다. */
let replies;

const refusal = (status, code) => ({ status, body: code ? JSON.stringify({ error: { name: code, message: "" } }) : "" });
const OVER_LIMIT = refusal(429, "OPENAPI00007");

beforeEach(async () => {
    await pass(5000);
    const start = Date.now();
    requests = [];
    replies = [];
    globalThis.sessionStorage = storage();
    globalThis.localStorage = storage();
    saveKey(KEY);
    globalThis.fetch = (url, options) => new Promise((resolve, reject) => {
        options.signal?.throwIfAborted();
        requests.push({ at: Date.now() - start, url, ...options });
        options.signal?.addEventListener("abort", () => reject(options.signal.reason));
        const reply = replies.shift() ?? { status: 200, body: "{}" };
        setTimeout(() => reply instanceof Error ? reject(reply) : resolve(new Response(reply.body, { status: reply.status })), LATENCY);
    });
});

/** 시계를 조금씩 돌리며 그 사이에 이어지는 일을 끝낸다. */
async function pass(milliseconds) {
    // 방금 부른 것이 나간 뒤에 돌린다.
    await new Promise(setImmediate);
    for (let passed = 0; passed < milliseconds; passed += 10) {
        mock.timers.tick(10);
        await new Promise(setImmediate);
    }
}

/** name 은 어느 호출인지 가리려고 주소에 붙인다. */
const call = (signal = new AbortController().signal, { name = "", stopping, nexon = callNexon } = {}) => {
    const result = nexon(`character/basic?ocid=${OCID}&name=${name}`, signal, { stopping });
    // 시계를 돌리는 동안 실패해도 뒤에서 assert 로 본다.
    result.catch(() => {});
    return result;
};
const callEach = (...names) => names.map(name => call(undefined, { name }));

const times = () => requests.map(({ at }) => at);
const names = () => requests.map(({ url }) => new URL(url).searchParams.get("name")).join("");

/** 새로고침한 것처럼 메모리를 잃은 모듈. 저장소는 남는다. */
let loads = 0;
const reload = async () => (await import(`../MapleDock.Web/wwwroot/nexon.js?load=${++loads}`)).callNexon;

test("한동안 부르지 않았으면 세 건까지 바로 보내고 그 뒤는 띄운다", async () => {
    const calls = callEach(..."abcdefgh");
    await pass(3000);
    await Promise.all(calls);
    // 여섯째는 첫째로부터 1150ms 뒤다. 그다음부터는 230ms 씩이라, 처음부터 고르게 보낸 것보다 늦는 호출이 없다.
    assert.deepEqual(times(), [0, 0, 0, 230, 460, 1150, 1380, 1610]);
    assert.equal(names(), "abcdefgh");
});

test("목록이 온 뒤에 부르는 두 건도 바로 보낸다", async () => {
    call();
    await pass(150);
    callEach(..."abc");
    await pass(1000);
    assert.deepEqual(times(), [0, 150, 150, 380]);
});

test("호출량 초과로 거절되면 기다리던 호출까지 1초 미루고 그 호출만 먼저 한 번 다시 부른다", async () => {
    replies = [OVER_LIMIT];
    const calls = callEach(..."abcde");
    await pass(3000);
    await Promise.all(calls);
    // 거절은 100ms 에 왔다. 차례가 230ms, 460ms 였던 호출도 그 1초 뒤부터 간격을 지켜 나간다.
    assert.deepEqual(times(), [0, 0, 0, 1100, 1330, 1560]);
    assert.equal(names(), "abcade");
});

test("거절된 뒤 5초 동안은 몰아 보내지 않는다", async () => {
    replies = [OVER_LIMIT];
    call();
    await pass(4000);
    callEach(..."abc");
    await pass(4000);
    callEach(..."abc");
    await pass(1000);
    assert.deepEqual(times(), [0, 1100, 4000, 4230, 4460, 8000, 8000, 8000]);
});

test("기다리다 버려진 호출은 자리를 쓰지 않는다", async () => {
    const view = new AbortController();
    callEach(..."abc");
    const dropped = [call(view.signal, { name: "x" }), call(view.signal, { name: "y" })];
    const kept = call(undefined, { name: "d" });
    await pass(100);
    view.abort();
    await pass(500);
    for (const left of dropped) await assert.rejects(left, { name: "AbortError" });
    await kept;
    assert.deepEqual(times(), [0, 0, 0, 230]);
    assert.equal(names(), "abcd");
});

test("stopping 은 아직 보내지 않은 것만 그만둔다", async () => {
    const stopping = new AbortController();
    const calls = [..."abcd"].map(name => call(undefined, { name, stopping: stopping.signal }));
    await pass(50);
    stopping.abort();
    await pass(500);
    await Promise.all(calls.slice(0, 3));
    await assert.rejects(calls[3], { name: "AbortError" });
    assert.equal(names(), "abc");
});

test("새로고침해도 앞서 보낸 것을 센다", async () => {
    callEach(..."abcde");
    await pass(500);
    const calls = ["f", "g"].map(async name => call(undefined, { name, nexon: await reload() }));
    await pass(1500);
    await Promise.all(calls);
    assert.deepEqual(times().slice(0, 6), [0, 0, 0, 230, 460, 1150]);
    assert.match(sessionStorage.getItem("sent"), /^\[\d+(,\d+)*\]$/, "보낸 시각 말고는 적지 않는다");
});

test("보낸 시각을 읽거나 쓰지 못해도 부른다", async () => {
    for (const broken of ["{", "null", "{}", '["a",null]', "[9e99]"]) {
        await pass(2000);
        requests = [];
        sessionStorage.setItem("sent", broken);
        const called = call(undefined, { nexon: await reload() });
        await pass(1500);
        await called;
        assert.equal(requests.length, 1, broken);
    }
    const { getItem, setItem } = sessionStorage;
    sessionStorage.setItem = () => { throw new Error("막힘"); };
    sessionStorage.getItem = name => { if (name === "sent") throw new Error("막힘"); return getItem(name); };
    const called = call(undefined, { nexon: await reload() });
    await pass(1500);
    await called;
    Object.assign(sessionStorage, { getItem, setItem });
});

/** 언제나 같은 차례로 나오는 0 이상 1 미만의 수(mulberry32). */
function randomFrom(seed) {
    return () => {
        seed = seed + 0x6D2B79F5 | 0;
        let mixed = Math.imul(seed ^ seed >>> 15, 1 | seed);
        mixed = mixed + Math.imul(mixed ^ mixed >>> 7, 61 | mixed) ^ mixed;
        return ((mixed ^ mixed >>> 14) >>> 0) / 4294967296;
    };
}

test("어떻게 부르고 버리고 거절되고 새로고침해도 1150ms 에 다섯 건을 넘지 않는다", async () => {
    for (let seed = 1; seed <= 15; seed++) {
        const random = randomFrom(seed);
        const upTo = limit => Math.floor(random() * limit);
        await pass(6000);
        const start = Date.now();
        const before = requests.length;
        let nexon = await reload();
        let page = new AbortController();
        let kept = [];
        for (let step = 0; step < 25; step++) {
            if (random() < 0.1) replies.push(OVER_LIMIT);
            const view = random() < 0.2 ? new AbortController() : page;
            const calls = Array.from({ length: upTo(5) }, () => call(view.signal, { nexon }));
            await pass(upTo(random() < 0.3 ? 200 : 60) * 10);
            if (view !== page) view.abort();
            else kept.push(...calls);
            if (random() < 0.08) {
                page.abort();
                page = new AbortController();
                kept = [];
                nexon = await reload();
            }
        }
        await pass(30_000);
        // 남은 호출은 모두 끝난다. 두 번 거절된 것만 실패한다.
        for (const { status, reason } of await Promise.allSettled(kept)) assert.ok(status === "fulfilled" || reason.isOverLimit, `${seed}: ${reason}`);
        const sentAt = requests.slice(before).map(({ at }) => at);
        assert.ok(sentAt.length > 5, `${seed}`);
        for (const [index, at] of sentAt.entries()) {
            const sixth = sentAt[index + 5] ?? Infinity;
            assert.ok(sixth - at >= 1150, `${seed}: ${at}ms 부터 ${sixth - at}ms 안에 여섯 건 (${Date.now() - start}ms)`);
        }
    }
});

test("다시 불러도 거절되면 그대로 알리고 더 부르지 않는다", async () => {
    replies = [OVER_LIMIT, OVER_LIMIT];
    const refused = call();
    await pass(1300);
    await assert.rejects(refused, error => messageOf(error) === "넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요." && !error.isOffline && !error.isKeyRejected);
    // 두 번째 거절(1200ms)도 다음 호출을 미룬다.
    const next = call();
    await pass(3000);
    await next;
    assert.deepEqual(times(), [0, 1100, 2200]);
});

test("다시 부르는 것은 데스크톱이 호출량 초과로 보는 오류뿐이다", async () => {
    for (const [reply, count] of [
        [refusal(429), 2],
        [refusal(429, "OPENAPI99999"), 2],
        [refusal(400, "OPENAPI00007"), 2],
        [refusal(429, "OPENAPI00005"), 1],
        [refusal(400, "OPENAPI00004"), 1],
        [refusal(503, "OPENAPI00011"), 1],
        [refusal(500), 1],
        [new TypeError("끊김"), 1],
    ]) {
        requests = [];
        replies = [reply, reply];
        const failed = call();
        await pass(3000);
        await assert.rejects(failed, { name: "Error" });
        assert.equal(requests.length, count, reply.body ?? "끊김");
    }
});

test("다시 부르기를 기다리는 사이에 키를 지우면 보내지 않는다", async () => {
    replies = [OVER_LIMIT];
    const view = new AbortController();
    const calls = [..."abcd"].map(name => call(view.signal, { name }));
    await pass(500);
    // app.js 의 forgetKey 가 하는 순서다.
    view.abort();
    removeKey();
    await pass(3000);
    // 거절돼 다시 부르려던 것과 아직 보내지 않은 것이다.
    for (const dropped of [calls[0], calls[3]]) await assert.rejects(dropped, { name: "AbortError" });
    assert.equal(hasKey(), false);
    assert.equal(names(), "abc");
    assert.equal(sessionStorage.text(), "[]");
});

test("키를 저장하지 못하면 까닭을 알린다", () => {
    assert.throws(() => saveKey("키 키"), error => messageOf(error).startsWith("키 형식이 아닙니다."));
    Object.defineProperty(globalThis, "sessionStorage", { configurable: true, get() { throw new Error("막힘"); } });
    assert.equal(hasKey(), false);
    assert.throws(() => saveKey(KEY), error => messageOf(error).startsWith("브라우저가 저장을 막아"));
    Object.defineProperty(globalThis, "sessionStorage", { configurable: true, writable: true, value: storage() });
});

test("키는 넥슨으로 가는 요청의 머리글에만 있다", async () => {
    replies = [OVER_LIMIT];
    const called = call();
    await pass(2000);
    await called;
    const json = '{"basic":{},"stat":{}}';
    // 응답을 화면 조각으로 바꾸는 데는 DOM 이 필요하다. 보내는 것까지만 본다.
    const drawn = render("overview", json, new AbortController().signal).catch(() => {});
    await pass(500);
    await drawn;

    const toNexon = requests.filter(({ url }) => url.startsWith(NEXON));
    const toServer = requests.filter(({ url }) => !url.startsWith(NEXON));
    assert.equal(toNexon.length, 2);
    for (const { url, headers, redirect } of toNexon) {
        assert.deepEqual(headers, { "x-nxopen-api-key": KEY });
        assert.equal(redirect, "error");
        assert.ok(!url.includes(KEY));
    }
    // 받은 본문 말고는 아무것도 덧붙이지 않는다. 본문에서 식별자를 빼는 일은 app.js 가 한다.
    const [{ at, signal, ...sent }] = toServer;
    assert.equal(toServer.length, 1);
    assert.deepEqual(sent, { url: "/fragments/overview", method: "POST", headers: { "Content-Type": "application/json" }, body: json });
});

test("localStorage 에 키와 ocid 가 남지 않는다", async () => {
    const label = await labelOf(OCID);
    saveChoices({ world: "루나", main: label, hidden: new Set([label]) });
    const called = call();
    await pass(500);
    await called;
    assert.ok(localStorage.text().includes(label), "고른 것은 저장된다");
    assert.ok(!localStorage.text().includes(KEY));
    assert.ok(!localStorage.text().includes(OCID));
    assert.ok(sessionStorage.text().includes(KEY));
    assert.ok(!sessionStorage.text().includes(OCID));
});
