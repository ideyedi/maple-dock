// 넥슨 호출의 차례와 간격과 재시도, 키와 식별자가 나가는 곳. 화면 없이 되는 데까지만 본다. node --test 로 돌린다.
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { beforeEach, mock, test } from "node:test";
import { gunzipSync } from "node:zlib";

const KEY = "test_dummy-key";
const OCID = "dummy-ocid";
/** 우리 서버가 봉해 준 것. */
const SEALED = "sealed.ab12.dummy";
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
        clear: () => saved.clear(),
        text: () => JSON.stringify([...saved]),
    };
};

const { callNexon, dropKey, fetchNexon, hasKey, isNewer, isRecent, isUsable, labelOfKey, limitText, messageOf, receiveEach, rememberKey, removeKey, saveKey, updateMinutes } = await import("../MapleDock.Web/wwwroot/nexon.js");
const { render } = await import("../MapleDock.Web/wwwroot/fragments.js");
const { labelOf, saveChoices } = await import("../MapleDock.Web/wwwroot/choices.js");

// 우리 서버에 기본 키가 있다.
globalThis.document = { body: { dataset: { lookup: "ab12" } } };

/** 보낸 요청. at 은 시험을 시작한 뒤 지난 시간이다. */
let requests;
/** 차례로 돌려줄 응답. 다 쓰면 200 이다. */
let replies;

const refusal = (status, code, message = "") => ({ status, body: code ? JSON.stringify({ error: { name: code, message } }) : "" });
const OVER_LIMIT = refusal(429, "OPENAPI00007");

/** 이름표를 셈하는 시간은 시계와 상관없어 미리 셈해 둔다. */
const useKey = key => {
    saveKey(key);
    rememberKey();
    return labelOfKey();
};

beforeEach(async () => {
    await pass(5000);
    const start = Date.now();
    requests = [];
    replies = [];
    globalThis.sessionStorage = storage();
    globalThis.localStorage = storage();
    await useKey(KEY);
    globalThis.fetch = (url, options) => new Promise((resolve, reject) => {
        options.signal?.throwIfAborted();
        requests.push({ at: Date.now() - start, url, ...options });
        options.signal?.addEventListener("abort", () => reject(options.signal.reason));
        const reply = replies.shift() ?? { status: 200, body: "{}" };
        setTimeout(() => reply instanceof Error ? reject(reply) : resolve(new Response(reply.body, { status: reply.status, headers: reply.headers })), LATENCY);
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

/** 우리 서버에 보내고 끝날 때까지 시계를 돌린다. 본문을 압축하는 시간은 시계와 상관없다. 돌려주는 것은 실패한 까닭이다. */
async function renderFailure(json) {
    let failure;
    // 응답을 화면 조각으로 바꾸는 데는 DOM 이 필요해 200 이어도 실패한다.
    render("overview", json, new AbortController().signal).catch(error => failure = error);
    while (!failure) await pass(10);
    return failure;
}

/** name 은 어느 호출인지 가리려고 주소에 붙인다. */
const call = (signal = new AbortController().signal, { name = "", nexon = callNexon, ...options } = {}) => {
    const result = nexon(`character/basic?ocid=${OCID}&name=${name}`, signal, options);
    // 시계를 돌리는 동안 실패해도 뒤에서 assert 로 본다.
    result.catch(() => {});
    return result;
};
const callEach = (...names) => names.map(name => call(undefined, { name }));

const times = () => requests.map(({ at }) => at);
const names = () => requests.map(({ url }) => new URL(url).searchParams.get("name")).join("");

/** 새로고침한 것처럼 메모리를 잃은 모듈. 저장소는 남는다. */
let loads = 0;
const reload = async () => {
    const reloaded = await import(`../MapleDock.Web/wwwroot/nexon.js?load=${++loads}`);
    await reloaded.labelOfKey();
    return reloaded.callNexon;
};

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

test("양보하는 호출은 뒤에 부른 다른 호출을 먼저 보내고, 다시 부를 때도 그렇다", async () => {
    replies = [OVER_LIMIT];
    const calls = [..."abcde"].map(name => call(undefined, { name, isYielding: true }));
    await pass(150);
    // 다시 부를 a 와 기다리던 d, e 가 줄을 서 있다.
    calls.push(...callEach("x", "y"));
    await pass(4000);
    await Promise.all(calls);
    assert.equal(names(), "abcxyade");
});

test("스킬과 채우기처럼 양보하는 것끼리는 부른 차례로 나가 서로를 끝없이 미루지 않는다", async () => {
    let isFilling = true;
    const fill = async () => {
        while (isFilling) await Promise.all([..."fff"].map(name => call(undefined, { name, isBackground: true })));
    };
    const filling = fill();
    await pass(1000);
    const from = requests.length;
    const skills = Array.from({ length: 12 }, () => call(undefined, { name: "s", isYielding: true }));
    await pass(6000);
    isFilling = false;
    await Promise.all(skills);
    await pass(2000);
    await filling;
    // 기다리던 하루치(세 건까지) 뒤에 열둘이 이어 나가고, 그 뒤에 채우기가 이어진다.
    assert.match(names().slice(from), /^f{0,3}s{12}f{3,}$/);
});

test("앞에 선 것이 많아도 그만둔 호출은 다음 차례에 끝난다", async () => {
    callEach(..."abcdefgh");
    const view = new AbortController();
    let failure;
    call(view.signal, { isBackground: true }).catch(error => failure = error);
    await pass(300);
    view.abort();
    await pass(250);
    assert.equal(failure?.name, "AbortError");
    assert.equal(names(), "abcde");
    await pass(2000);
});

test("새로고침해도 앞서 보낸 것을 센다", async () => {
    callEach(..."abcde");
    await pass(500);
    const reloaded = [await reload(), await reload()];
    const calls = ["f", "g"].map((name, i) => call(undefined, { name, nexon: reloaded[i] }));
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

test("뒤에서 하는 호출은 잠깐의 오류에 2초, 10초를 기다려 두 번까지 다시 부른다", async () => {
    for (const [reply, sentAt] of [
        [OVER_LIMIT, [0, 2100, 12_200]],
        [refusal(400, "OPENAPI00007"), [0, 2100, 12_200]],
        [refusal(500), [0, 2100, 12_200]],
        [refusal(500, "OPENAPI00001"), [0, 2100, 12_200]],
        [new TypeError("끊김"), [0, 2100, 12_200]],
        // 기다려도 풀리지 않는 것.
        [refusal(503, "OPENAPI00011"), [0]],
        [refusal(400, "OPENAPI00009"), [0]],
        [refusal(429, "OPENAPI00005"), [0]],
    ]) {
        await pass(6000);
        requests = [];
        replies = [reply, reply, reply];
        const failed = call(undefined, { isBackground: true });
        await pass(15_000);
        await assert.rejects(failed, { name: "Error" });
        assert.deepEqual(requests.map(({ at }) => at - requests[0].at), sentAt, reply.body || String(reply.status));
        replies = [];
    }
    replies = [refusal(500)];
    const called = call(undefined, { isBackground: true });
    await pass(3000);
    assert.equal(await called, "{}");
});

test("뒤에서 하는 호출을 그만두면 기다리던 다시 부르기도 끝난다", async () => {
    for (const elapsed of [50, 1000]) {
        requests = [];
        replies = [refusal(500)];
        const view = new AbortController();
        const dropped = call(view.signal, { isBackground: true });
        await pass(elapsed);
        view.abort();
        await pass(20);
        await assert.rejects(dropped, { name: "AbortError" }, `${elapsed}ms`);
        await pass(15_000);
        assert.equal(requests.length, 1);
        replies = [];
    }
});

/** 한국 시각으로 날이 바뀌기까지 남은 시간. */
const untilMidnight = () => DAY - (Date.now() + 9 * 3_600_000) % DAY;
const DAY = 86_400_000;
const dailyCounts = () => JSON.parse(localStorage.getItem("calls")).counts;
const dailyCount = async () => dailyCounts()[await labelOfKey()];
/** 오늘 이만큼 부른 것으로 적는다. */
const setDailyCount = async count => {
    call();
    await pass(10);
    localStorage.setItem("calls", JSON.stringify({ ...JSON.parse(localStorage.getItem("calls")), counts: { [await labelOfKey()]: count } }));
};

test("하루 970건부터는 뒤에서 하는 호출만 막는다", async () => {
    await setDailyCount(968);
    await pass(2000);
    // 다시 부른 것까지 센다.
    replies = [OVER_LIMIT];
    const retried = call(undefined, { name: "a", isBackground: true });
    await pass(4000);
    await retried;
    assert.equal(await dailyCount(), 970);
    const blocked = call(undefined, { name: "b", isBackground: true });
    await assert.rejects(blocked, error => error.isDailyLimit && !error.isTransient && messageOf(error) === "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다.");
    const open = call(undefined, { name: "c" });
    await pass(1000);
    await open;
    assert.deepEqual([names(), await dailyCount()], ["aac", 971]);
    // 새로고침해도 남는다.
    await assert.rejects(call(undefined, { isBackground: true, nexon: await reload() }), error => error.isDailyLimit);
});

test("하루 횟수는 한국 자정에 처음으로 돌아간다", async () => {
    await setDailyCount(970);
    mock.timers.tick(untilMidnight() - 1000);
    await assert.rejects(call(undefined, { isBackground: true }), error => error.isDailyLimit);
    mock.timers.tick(1000);
    const next = call(undefined, { isBackground: true });
    await pass(1000);
    await next;
    assert.equal(await dailyCount(), 1);
});

test("하루 횟수를 저장하지 못하거나 값이 깨졌어도 이 창에서 부른 것은 센다", async () => {
    await setDailyCount(0);
    for (const broken of ["{", "null", '{"date":1}', '{"count":"1"}']) {
        localStorage.setItem("calls", broken);
        const next = call(undefined, { isBackground: true });
        await pass(2000);
        await next;
    }
    assert.ok(await dailyCount() >= 4);
});

test("앞서 센 수가 저장소에 남은 채 더 적지 못해도 970건에서 멈춘다", async () => {
    await setDailyCount(968);
    const nexon = await reload();
    localStorage.setItem = () => { throw new DOMException("가득 참", "QuotaExceededError"); };
    await pass(2000);
    requests = [];
    const calls = [..."abc"].map(name => call(undefined, { name, isBackground: true, nexon }));
    await pass(3000);
    await assert.rejects(calls[2], error => error.isDailyLimit);
    assert.equal(names(), "ab");
});

test("하루 횟수는 키마다 세고, 같은 키를 다시 넣으면 이어서 센다", async () => {
    // 앞의 시험이 KEY 로 부른 것은 모듈이 기억한다.
    await useKey("first-key");
    await setDailyCount(970);
    removeKey();
    await useKey("another-key");
    const other = call(undefined, { isBackground: true });
    await pass(1000);
    await other;
    assert.equal(await dailyCount(), 1);
    removeKey();
    await useKey("first-key");
    await assert.rejects(call(undefined, { isBackground: true }), error => error.isDailyLimit);
    assert.equal(await dailyCount(), 970);
    assert.ok(!/first|another/.test(localStorage.getItem("calls")));
});

test("이름표 없이 저장된 옛 횟수는 지금 키의 것으로 본다", async () => {
    await setDailyCount(0);
    const { date } = JSON.parse(localStorage.getItem("calls"));
    localStorage.setItem("calls", JSON.stringify({ date, count: 969 }));
    const last = call(undefined, { isBackground: true, nexon: await reload() });
    await pass(1000);
    await last;
    assert.deepEqual(dailyCounts(), { [await labelOfKey()]: 970 });
    await assert.rejects(call(undefined, { isBackground: true }), error => error.isDailyLimit);
});

test("채울 것이 오늘의 몫을 넘으면 며칠까지 되는지 알린다", async () => {
    await useKey("limited-key");
    await setDailyCount(0);
    assert.equal(limitText(323, 969), "");
    assert.equal(limitText(365, 1095), " · 오늘은 약 323일까지");
    // 심볼·HEXA 는 빈 날을 다 채운 뒤에 받아, 빈 날의 수를 줄이지 않는다.
    assert.equal(limitText(733, 2199, 600), " · 오늘은 약 323일까지");
    assert.equal(limitText(300, 900, 70), " · 오늘은 약 300일까지");
    assert.equal(limitText(300, 900, 69), "");
    await setDailyCount(900);
    assert.equal(limitText(23, 69), "");
    // 이틀 치를 받아 둔 90일의 강화 이력.
    assert.equal(limitText(88, 264), " · 오늘은 약 23일까지");
    await setDailyCount(999);
    assert.equal(limitText(30, 90), " · 오늘 몫은 다 썼습니다");
    assert.equal(limitText(0, 0), "");
});

test("창의 타이머가 늦어도 Worker 가 알리면 제때 보내고 간격을 지킨다", async () => {
    const { setTimeout } = globalThis;
    let alarms = 0;
    globalThis.Worker = class extends EventTarget {
        constructor(address) {
            super();
            alarms++;
            assert.match(address.pathname, /\/wwwroot\/alarm[.]js$/);
        }
        postMessage(milliseconds) {
            clearTimeout(this.timer);
            this.timer = setTimeout(() => this.dispatchEvent(new Event("message")), milliseconds);
        }
    };
    // 가린 창처럼 1초보다 자주 울리지 않는다.
    const nexon = await reload();
    globalThis.setTimeout = (act, milliseconds) => setTimeout(act, Math.max(milliseconds, 1000));
    try {
        const view = new AbortController();
        const calls = [..."abcdefgh"].map(name => call(view.signal, { name, nexon, isBackground: true }));
        await pass(1200);
        assert.deepEqual(times(), [0, 0, 0, 230, 460, 1150]);
        view.abort();
        await pass(3000);
        for (const left of calls.slice(6)) await assert.rejects(left, { name: "AbortError" });
        assert.deepEqual([names(), alarms], ["abcdef", 1]);
    } finally {
        globalThis.setTimeout = setTimeout;
        delete globalThis.Worker;
    }
});

test("Worker 가 뜨지 않거나 알리지 않으면 창의 타이머로 보낸다", async () => {
    for (const broken of [class { constructor() { throw new Error("막힘"); } }, class extends EventTarget { postMessage() {} }]) {
        await pass(5000);
        globalThis.Worker = broken;
        const nexon = await reload();
        requests = [];
        const calls = [..."abcd"].map(name => call(undefined, { name, nexon }));
        await pass(500);
        await Promise.all(calls);
        delete globalThis.Worker;
        assert.deepEqual(times().map(at => at - times()[0]), [0, 0, 0, 230]);
    }
});

test("한 건이 거절되면 다시 부르기를 기다리던 다른 건도 바로 끝난다", async () => {
    // a 가 2초를 기다리는 사이와, 또 실패해 10초를 기다리는 사이에 b 가 거절된다.
    for (const [failures, later] of [[1, 500], [2, 2500]]) {
        await pass(6000);
        requests = [];
        replies = [...Array(failures).fill(refusal(500)), refusal(400, "OPENAPI00005")];
        const { signal } = new AbortController();
        let ended;
        receiveEach(["a", "b"], async (name, stopping) => {
            if (name === "b") await new Promise(resolve => setTimeout(resolve, later));
            return call(signal, { name, stopping, isBackground: true });
        }).then(result => ended = result);
        await pass(later + LATENCY + 50);
        assert.ok(ended?.failure.isKeyRejected, `${failures}번 실패한 뒤`);
        await pass(15_000);
        assert.equal(names(), "a".repeat(failures) + "b");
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
    assert.equal(localStorage.getItem("api-key"), null);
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
    const receiving = receiveEach(Object.keys(plan), call, async (name, body) => {
        if (plan[name].undrawn) throw plan[name].undrawn;
        log.push(body);
        return `${body} 그림`;
    });
    await pass(100);
    return { log, ...await receiving };
}
const limited = Object.assign(new Error("그 자료만"), { isLimited: true });
const fatal = new Error("점검");

test("온 것부터 그리되 앞의 것을 앞지르지 않는다", async () => {
    const { log, received, failure } = await receive({ a: { wait: 20 }, b: {}, c: { wait: 40 } });
    assert.deepEqual(log, ["b 옴", "a 옴", "a", "b", "c 옴", "c"]);
    assert.deepEqual([received, failure], [{ a: "a 그림", b: "b 그림", c: "c 그림" }, undefined]);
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

test("그리지 못하면 남은 것은 넘기지 않고, 보낸 것이 올 때까지 기다린다", async () => {
    const taken = [];
    let failure;
    const call = name => new Promise(resolve => setTimeout(resolve, name === "b" ? 30 : 0));
    receiveEach(["a", "b"], call, name => {
        taken.push(name);
        throw fatal;
    }).then(result => failure = result.failure);
    await pass(20);
    assert.equal(failure, undefined);
    await pass(20);
    assert.equal(failure, fatal);
    assert.deepEqual(taken, ["a"]);
});

test("넥슨을 부르다 하루 한도에 걸리면 보내지 않은 것은 나가지 않고 보낸 것은 남는다", async () => {
    replies = [{ status: 200, body: "{}" }, OVER_LIMIT, { status: 200, body: "{}" }, OVER_LIMIT];
    const { signal } = new AbortController();
    const receiving = receiveEach([..."abcdef"], (name, stopping) => call(signal, { name, stopping }));
    await pass(3000);
    const { received, failure } = await receiving;
    assert.equal(names(), "abcb");
    assert.deepEqual(received, { a: "{}", c: "{}" });
    assert.ok(failure.isOverLimit);
});

test("그 자료만의 오류를 가린다", async () => {
    for (const [reply, isLimited] of [
        [refusal(400, "OPENAPI00004"), true],
        [refusal(400, "OPENAPI00009"), true],
        [refusal(400, "OPENAPI00003"), false],
        [refusal(400, "OPENAPI00005"), false],
        [refusal(503, "OPENAPI00011"), false],
        [refusal(500), false],
        [new TypeError("끊김"), false],
        // 200 인데 우리 서버로 이어 보낼 수 없는 것.
        ...["null", "[]", "1", '"글"', "", "{", "<html>"].map(body => [{ status: 200, body }, true]),
    ]) {
        replies = [reply];
        const failed = call();
        await pass(1500);
        await assert.rejects(failed, error => error.isLimited === isLimited, reply.body ?? "끊김");
    }
});

test("오래 접속하지 않은 캐릭터는 기본 정보의 이름이 null 로 오고, 지난 날의 것은 그대로 돌려준다", async () => {
    const body = '{"date":null,"character_name":null,"character_level":null}', { signal } = new AbortController();
    const reply = async path => {
        replies = [{ status: 200, body }];
        const answer = callNexon(path, signal).catch(error => error);
        await pass(1500);
        return answer;
    };
    const failure = await reply(`character/basic?ocid=${OCID}`);
    assert.deepEqual([messageOf(failure), failure.isLimited], ["오래 접속하지 않아 넥슨에 정보가 없는 캐릭터입니다.", true]);
    assert.equal(await reply(`character/basic?ocid=${OCID}&date=2026-12-01`), body);
    assert.equal(await reply(`character/stat?ocid=${OCID}`), body);
});

test("보낸 뒤 15초 동안 오지 않으면 끊고, 기다린 시간은 세지 않는다", async () => {
    const answer = globalThis.fetch;
    globalThis.fetch = (url, options) => names() === "" ? (answer(url, options).catch(() => {}), new Promise((_, reject) => options.signal.addEventListener("abort", () => reject(options.signal.reason)))) : answer(url, options);
    const stuck = call(undefined, { name: "a" });
    let isOver = false;
    stuck.catch(() => isOver = true);
    await pass(14_900);
    assert.equal(isOver, false);
    await pass(200);
    await assert.rejects(stuck, error => error.isOffline && !error.isLimited);
    const next = call(undefined, { name: "b" });
    await pass(20_000);
    assert.equal(await next, "{}", "제때 온 것은 끊지 않는다");
});

test("우리 서버의 답도 30초를 넘기 전에 끊고 연결 오류로 알린다", async () => {
    let failure;
    // 본문을 압축하는 시간은 시계와 상관없어, 보낼 때까지 기다린 뒤에 시계를 돌린다.
    await new Promise(sent => {
        globalThis.fetch = (url, { signal }) => new Promise((_, reject) => {
            signal.addEventListener("abort", () => reject(signal.reason));
            sent();
        });
        render("overview", "{}", new AbortController().signal).catch(error => failure = error);
    });
    await pass(25_000);
    assert.equal(failure, undefined);
    await pass(5000);
    assert.ok(failure.isOffline && !failure.isLimited);
    assert.equal(messageOf(failure), "서버에 연결하지 못했습니다. 네트워크를 확인해 주세요.");
});

test("받은 지 15분이 안 됐는지 가린다", () => {
    const minutes = count => count * 60 * 1000;
    assert.equal(isRecent(new Date(0), new Date(minutes(15) - 1)), true);
    assert.equal(isRecent(new Date(0), new Date(minutes(15))), false);
    assert.equal(isRecent(new Date(minutes(15)), new Date(0)), false, "앞선 시계로 받은 것은 막지 않는다");
    assert.equal(isRecent(undefined, new Date(0)), false);
});

test("앞선 시계로 받은 것은 더 오래된 것으로 친다", () => {
    const now = new Date(60), [old, fresh, ahead, further] = [10, 50, 70, 80].map(time => ({ time: new Date(time) }));
    const newer = (one, other) => [isNewer(one, other, now), isNewer(other, one, now)];
    assert.deepEqual(newer(fresh, old), [true, false]);
    assert.deepEqual(newer(old, ahead), [true, false]);
    assert.deepEqual(newer(further, ahead), [true, false]);
    assert.deepEqual(newer(old, undefined), [true, false]);
    assert.deepEqual([isNewer(old, old, now), isNewer(undefined, undefined, now)], [false, false]);
});

test("우리 서버의 오류는 받은 자료 탓인 것만 그 자료의 오류다", async () => {
    for (const [status, isLimited] of [[400, true], [413, true], [404, false], [405, false], [415, false], [429, false], [500, false], [503, false]]) {
        replies = [refusal(status)];
        const error = await renderFailure("{}");
        assert.deepEqual([error.isLimited, messageOf(error)], [isLimited, isLimited ? "응답을 해석하지 못했습니다." : status < 406 ? "새 버전이 나왔습니다. 페이지를 새로고침해 주세요." : "화면을 그리지 못했습니다. 잠시 뒤 다시 시도해 주세요."], String(status));
    }
});

test("키가 없으면 헤더 없이 우리 서버에 부르고, 키를 넣으면 그때부터 넥슨에 바로 부른다", async () => {
    removeKey();
    const text = callNexon(`character/basic?ocid=${SEALED}`);
    await pass(1000);
    assert.equal(await text, "{}");
    assert.deepEqual(requests.map(({ url, headers }) => [url, headers]), [[`/nexon/character/basic?ocid=${SEALED}`, {}]]);
    saveKey(KEY);
    callNexon("notice");
    await pass(1000);
    assert.deepEqual([requests[1].url, requests[1].headers], [`${NEXON}maplestory/v1/notice`, { "x-nxopen-api-key": KEY }]);
});

test("키가 없으면 이름표가 없고 오늘 부른 수에도 넣지 않는다", async () => {
    removeKey();
    assert.equal(await labelOfKey(), undefined);
    const text = callNexon("notice");
    await pass(1000);
    await text;
    assert.equal(localStorage.getItem("calls"), null);
    assert.equal(await useKey(KEY), await labelOf(KEY));
});

test("키 없이 불러도 1초에 다섯 건의 간격을 지킨다", async () => {
    removeKey();
    for (let n = 0; n < 8; n++) callNexon(`character/basic?ocid=${SEALED}${n}`);
    await pass(5000);
    assert.equal(requests.length, 8);
    for (const { at } of requests) assert.ok(requests.filter(other => other.at >= at && other.at < at + 1000).length <= 5);
});

test("키 없이 부르면 서버가 넥슨에서 받은 때를 받은 때로 치고, 10분이 지나면 다시 부른다", async () => {
    for (const [age, passed, isStillRecent] of [["0", 0, true], ["540", 540, true], ["599", 599, false]]) {
        removeKey();
        replies = [{ status: 200, body: "{}", headers: { age } }];
        const sentAt = Date.now(), response = fetchNexon(`character/basic?ocid=${SEALED}`);
        await pass(1000);
        const { body, time } = await response;
        assert.equal(body, "{}");
        assert.ok(time - (sentAt - passed * 1000) >= 0 && time - (sentAt - passed * 1000) <= 1000, age);
        assert.equal(isRecent(time, sentAt + 2000), isStillRecent, age);
    }
    const now = Date.now();
    assert.deepEqual([updateMinutes(), isRecent(now - 9.9 * 60_000), isRecent(now - 10 * 60_000)], [10, true, false]);
    saveKey(KEY);
    assert.deepEqual([updateMinutes(), isRecent(now - 14.9 * 60_000), isRecent(now - 15 * 60_000)], [15, true, false]);
});

test("방문자의 키로 받은 ocid 는 우리 서버로, 봉한 ocid 는 넥슨으로 보내지 않는다", async () => {
    const tryCall = async ocid => {
        let failure;
        callNexon(`character/basic?${new URLSearchParams({ ocid })}`).catch(error => failure = error);
        await pass(3000);
        return failure && messageOf(failure);
    };
    const again = "캐릭터를 다시 찾아야 합니다. 캐릭터를 다시 열어 주세요.";
    assert.deepEqual([isUsable(OCID), isUsable(SEALED), await tryCall(SEALED)], [true, false, again]);
    // 줄 서 있는 사이에 키가 거절돼 지워졌다.
    for (let n = 0; n < 5; n++) callNexon("notice");
    const waiting = tryCall(OCID);
    removeKey();
    assert.equal(await waiting, again);
    // 기본 키를 바꾸기 전에 봉한 것도 다시 찾는다.
    const old = SEALED.replace("ab12", "cd34");
    assert.deepEqual([OCID, SEALED, old].map(isUsable), [false, true, false]);
    assert.deepEqual([await tryCall(OCID), await tryCall(old), await tryCall(SEALED)], [again, again, undefined]);
    assert.deepEqual(requests.filter(({ url }) => url.includes("ocid")).map(({ url }) => url), [`/nexon/character/basic?ocid=${SEALED}`]);
});

test("우리 서버가 대신 부르지 않으면 다시 부르지 않고 서버가 적은 까닭을 보인다", async () => {
    for (const [status, name] of [[429, "VISITOR_LIMIT"], [429, "SHARED_LIMIT"], [503, "LOOKUP_UNAVAILABLE"], [404, "LOOKUP_NOT_ALLOWED"]]) {
        for (const isBackground of [false, true]) {
            removeKey();
            requests = [];
            replies = [refusal(status, name, `까닭 ${name}`)];
            let failure;
            callNexon("id?character_name=a", undefined, { isBackground }).catch(error => failure = error);
            await pass(10_000);
            assert.equal(requests.length, 1, name);
            assert.equal(messageOf(failure), `까닭 ${name}`);
            assert.ok(!failure.isKeyRejected && !failure.isOverLimit && failure.isKeyAdvised);
        }
    }
    replies = [refusal(502, "LOOKUP_FAILED", "까닭")];
    let failure;
    callNexon("id?character_name=a").catch(error => failure = error);
    await pass(10_000);
    assert.deepEqual([messageOf(failure), failure.isKeyAdvised], ["까닭", false]);
});

test("우리 서버의 줄이 밀려 온 429 는 넥슨의 것처럼 다시 부른다", async () => {
    removeKey();
    replies = [OVER_LIMIT];
    const text = callNexon("notice");
    await pass(5000);
    assert.equal(await text, "{}");
    assert.equal(requests.length, 2);
});

test("앞단이 막은 429 를 넥슨의 호출량이라고 하지 않는다", async () => {
    removeKey();
    replies = [refusal(429), refusal(429)];
    let failure;
    callNexon("notice").catch(error => failure = error);
    await pass(5000);
    assert.equal(messageOf(failure), "요청이 몰려 받지 못했습니다. 1분 뒤에 다시 시도해 주세요.");
    assert.equal(requests.length, 2);
});

test("창을 열어 둔 사이에 기본 키를 뺐으면 새로 열라고 한다", async () => {
    removeKey();
    replies = [refusal(404)];
    let failure;
    callNexon("notice").catch(error => failure = error);
    await pass(3000);
    assert.equal(messageOf(failure), "새 버전이 나왔습니다. 페이지를 새로고침해 주세요.");
    assert.equal(requests.length, 1);
});

test("추가한 캐릭터가 있는지 첫 그리기 전에 알린다", async () => {
    const script = await readFile(new URL("../MapleDock.Web/wwwroot/stored-key.js", import.meta.url), "utf8");
    for (const [added, expected] of [[null, false], ["[]", false], ['[{"ocid":"a"}]', true]]) {
        if (added !== null) localStorage.setItem("added", added);
        const shown = {};
        new Function("document", script)({ documentElement: { classList: { toggle: (name, isOn) => shown[name] = isOn } } });
        assert.equal(shown["has-added"], expected, String(added));
    }
});

test("키를 저장하지 못하면 까닭을 알린다", () => {
    assert.throws(() => saveKey("키 키"), error => messageOf(error).startsWith("키 형식이 아닙니다."));
    Object.defineProperty(globalThis, "sessionStorage", { configurable: true, get() { throw new Error("막힘"); } });
    assert.equal(hasKey(), false);
    assert.throws(() => saveKey(KEY), error => messageOf(error).startsWith("브라우저가 저장을 막아"));
    Object.defineProperty(globalThis, "sessionStorage", { configurable: true, writable: true, value: storage() });
});

test("다음에 여는 창은 기억해 둔 키를 이어받고, 지운 키는 돌아오지 않는다", async () => {
    // 첫 그리기 전에 도는 스크립트라 모듈이 아니다. 창을 새로 연 것처럼 한 번씩 돌린다.
    const script = await readFile(new URL("../MapleDock.Web/wwwroot/stored-key.js", import.meta.url), "utf8");
    const openWindow = () => {
        globalThis.sessionStorage = storage();
        let isShown;
        new Function("document", script)({ documentElement: { classList: { toggle: (_, isOn) => isShown = isOn } } });
        assert.equal(isShown, hasKey());
        return sessionStorage.getItem("api-key");
    };
    assert.equal(openWindow(), KEY);
    removeKey();
    assert.equal(openWindow(), null);
    // 넥슨이 받아 준 키만 기억한다.
    saveKey(KEY);
    assert.equal(openWindow(), null);
    saveKey(KEY);
    rememberKey();
    // 다른 창에서 새 키로 바꾼 뒤에 이 창의 옛 키를 지워도 새 키는 남는다.
    localStorage.setItem("api-key", "another-key");
    removeKey();
    assert.equal(openWindow(), "another-key");
    // 기억하지 못하는 브라우저에서는 그 창에서만 쓴다.
    Object.defineProperty(globalThis, "localStorage", { configurable: true, get() { throw new Error("막힘"); } });
    assert.equal(openWindow(), null);
    saveKey(KEY);
    rememberKey();
    assert.equal(hasKey(), true);
    removeKey();
    assert.equal(hasKey(), false);
    Object.defineProperty(globalThis, "localStorage", { configurable: true, writable: true, value: storage() });
});

test("확인하지 못한 키는 다른 창에서 기억해 둔 키를 덮거나 지우지 않는다", () => {
    const remembered = () => localStorage.getItem("api-key");
    // 거절된 키와 확인하던 중에 버린 키.
    for (const discard of [removeKey, dropKey]) {
        saveKey("wrong-key");
        discard();
        assert.equal(hasKey(), false);
        assert.equal(remembered(), KEY);
    }
    // 기억해 둔 것과 같은 키를 넣었다가 버려도 남고, 거절되면 지운다.
    saveKey(KEY);
    dropKey();
    assert.equal(remembered(), KEY);
    saveKey(KEY);
    removeKey();
    assert.equal(remembered(), null);
    // 이미 확인한 키는 다시 적지 않아, 창마다 다른 키를 써도 불러오기를 누른 창의 것이 덮지 않는다.
    saveKey(KEY);
    rememberKey();
    localStorage.setItem("api-key", "another-key");
    rememberKey();
    assert.equal(remembered(), "another-key");
});

test("키는 넥슨으로 가는 요청의 머리글에만 있다", async () => {
    replies = [OVER_LIMIT];
    const called = call();
    await pass(2000);
    await called;
    const json = '{"basic":{},"stat":{}}';
    await renderFailure(json);

    const toNexon = requests.filter(({ url }) => url.startsWith(NEXON));
    const toServer = requests.filter(({ url }) => !url.startsWith(NEXON));
    assert.equal(toNexon.length, 2);
    for (const { url, headers, redirect } of toNexon) {
        assert.deepEqual(headers, { "x-nxopen-api-key": KEY });
        assert.equal(redirect, "error");
        assert.ok(!url.includes(KEY));
    }
    // 받은 본문 말고는 아무것도 덧붙이지 않는다. 본문에서 식별자를 빼는 일은 app.js 가 한다.
    const [{ at, signal, body, ...sent }] = toServer;
    assert.equal(toServer.length, 1);
    assert.deepEqual(sent, { url: "/fragments/overview", method: "POST", headers: { "Content-Type": "application/json", "Content-Encoding": "gzip" } });
    assert.equal(gunzipSync(body).toString(), json);
});

test("압축할 줄 모르는 브라우저는 그대로 보낸다", async () => {
    const { CompressionStream } = globalThis;
    delete globalThis.CompressionStream;
    await renderFailure("{}");
    globalThis.CompressionStream = CompressionStream;
    const [{ headers, body }] = requests;
    assert.deepEqual({ headers, body }, { headers: { "Content-Type": "application/json" }, body: "{}" });
});

test("다른 창에 알리는 이름표에 키가 드러나지 않는다", async () => {
    const label = await labelOfKey();
    assert.match(label, /^[0-9a-f]{64}$/);
    saveKey("another-key");
    assert.notEqual(await labelOfKey(), label);
});

test("저장소에 키는 제자리에만 있고 ocid 는 남지 않는다", async () => {
    const label = await labelOf(OCID);
    saveChoices({ world: "루나", main: label, favorites: new Set([label]), hidden: new Set([label]), shown: new Set([label]), weeklyBoss: new Set([label]) });
    const called = call();
    await pass(500);
    await called;
    assert.ok(localStorage.text().includes(label), "고른 것은 저장된다");
    assert.equal(localStorage.getItem("api-key"), KEY);
    assert.ok(!localStorage.getItem("choices").includes(KEY) && !localStorage.getItem("calls").includes(KEY));
    assert.ok(!localStorage.text().includes(OCID));
    assert.ok(sessionStorage.text().includes(KEY));
    assert.ok(!sessionStorage.text().includes(OCID));
});
