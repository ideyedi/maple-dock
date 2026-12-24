// 넥슨 호출의 간격과 재시도, 키와 식별자가 나가는 곳. 화면 없이 되는 데까지만 본다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { beforeEach, mock, test } from "node:test";

const KEY = "test_dummy-key";
const OCID = "dummy-ocid";
const NEXON = "https://open.api.nexon.com/";
const LATENCY = 100;

// 시계는 시험 전체에서 하나다. nexon.js 가 다음 차례를 모듈에 기억하므로 되돌리지 않는다.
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
    for (let passed = 0; passed < milliseconds; passed += 10) {
        mock.timers.tick(10);
        await new Promise(setImmediate);
    }
}

const call = (signal = new AbortController().signal) => {
    const result = callNexon(`character/basic?ocid=${OCID}`, signal);
    // 시계를 돌리는 동안 실패해도 뒤에서 assert 로 본다.
    result.catch(() => {});
    return result;
};

const times = () => requests.map(({ at }) => at);

test("호출은 230ms 씩 띄운다", async () => {
    const calls = [call(), call(), call()];
    await pass(1000);
    await Promise.all(calls);
    assert.deepEqual(times(), [0, 230, 460]);
});

test("호출량 초과로 거절되면 기다리던 호출까지 1초 미루고 그 호출만 한 번 다시 부른다", async () => {
    replies = [OVER_LIMIT, { status: 200, body: "1" }, { status: 200, body: "2" }, { status: 200, body: "3" }];
    const calls = [call(), call(), call()];
    await pass(3000);
    assert.deepEqual((await Promise.all(calls)).toSorted(), ["1", "2", "3"]);
    // 거절은 100ms 에 왔다. 차례가 230ms, 460ms 였던 호출도 그 1초 뒤부터 간격을 지켜 나간다.
    assert.deepEqual(times(), [0, 1100, 1330, 1560]);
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
    const calls = [call(view.signal), call(view.signal)];
    await pass(500);
    // app.js 의 forgetKey 가 하는 순서다.
    view.abort();
    removeKey();
    await pass(3000);
    for (const dropped of calls) await assert.rejects(dropped, { name: "AbortError" });
    assert.equal(hasKey(), false);
    assert.equal(requests.length, 1);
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
});
