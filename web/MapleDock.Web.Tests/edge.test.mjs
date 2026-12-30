// 웹 앞에 두는 Cloudflare Workers(web/edge). wrangler 없이 worker.js 만 부른다.
import assert from "node:assert/strict";
import { beforeEach, test } from "node:test";
import worker from "../edge/worker.js";

const ORIGIN = "https://origin.test", FRONT_SECRET = "dummy-front-secret";
let passed, asked, success;

beforeEach(() => {
    [passed, asked, success] = [[], [], true];
    globalThis.fetch = async (request, options) => {
        passed.push({ request, options });
        return new Response("웹의 답");
    };
});

const VISITOR_BURST = { limit: async ({ key }) => {
    asked.push(key);
    return { success };
} };
const visit = (path, { headers, ...options } = {}) =>
    worker.fetch(new Request(`https://front.test${path}`, { ...options, headers: { "CF-Connecting-IP": "203.0.113.1", ...headers } }), { ORIGIN, FRONT_SECRET, VISITOR_BURST });

test("비밀값과 방문자의 주소를 붙이고, 방문자가 꾸민 것은 덮어쓴다", async () => {
    for (const headers of [{}, { "x-front-secret": "forged", "X-FRONT-VISITOR": "198.51.100.1", "X-Forwarded-For": "198.51.100.2" }]) {
        assert.equal(await (await visit("/", { headers })).text(), "웹의 답");
        const sent = passed.pop().request.headers;
        assert.deepEqual([sent.get("X-Front-Secret"), sent.get("X-Front-Visitor")], [FRONT_SECRET, "203.0.113.1"]);
    }
});

test("경로와 쿼리를 그대로 이어 붙여 다른 서버를 부르지 않는다", async () => {
    for (const path of ["/", "/nexon/id?character_name=%EC%8B%9C%ED%97%98", "//other.test/a", "/%2F%2Fother.test", "/a?next=https://other.test/"]) {
        await visit(path);
        assert.equal(passed.pop().request.url, ORIGIN + path);
    }
});

test("메서드와 본문과 머리글을 그대로 넘기고 리다이렉트를 따라가지 않는다", async () => {
    await visit("/fragments/characters", { method: "POST", headers: { "Content-Type": "application/json", "Content-Encoding": "gzip" }, body: "본문" });
    const [{ request, options }] = passed;
    assert.deepEqual([request.method, request.headers.get("Content-Type"), request.headers.get("Content-Encoding"), await request.text()], ["POST", "application/json", "gzip", "본문"]);
    assert.equal(options.redirect, "manual");
});

test("IPv6 는 /64 로 묶어 세고, 웹에는 온전한 주소를 보낸다", async () => {
    const keyOf = async address => {
        await visit("/", { headers: { "CF-Connecting-IP": address } });
        assert.equal(passed.pop().request.headers.get("X-Front-Visitor"), address);
        return asked.pop();
    };
    const home = await keyOf("2001:db8:0:2:a:b:c:d");
    for (const same of ["2001:db8:0:2::1", "2001:db8:0:2::", "2001:db8::2:1:0:0:1"]) assert.equal(await keyOf(same), home);
    for (const other of ["2001:db8:0:3::1", "2001:db8::1", "::1"]) assert.notEqual(await keyOf(other), home);
    assert.equal(await keyOf("::1:2:3:4:5:6:7"), "0:1:2:3");
    assert.equal(await keyOf("::ffff:203.0.113.1"), "::ffff:203.0.113.1");
});

test("한 주소에서 너무 많이 부르면 웹까지 보내지 않는다", async () => {
    success = false;
    const response = await visit("/");
    assert.equal(response.status, 429);
    assert.match(await response.text(), /1분 뒤/);
    assert.deepEqual([asked, passed], [["203.0.113.1"], []]);
});
