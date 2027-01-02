// 창 없는 Chrome 으로 웹을 처음부터 끝까지 써 본다. 넥슨 Open API 는 이 파일의 가짜 서버로 돌린다.
// 쓰는 법: node e2e.mjs [웹 주소] [스크린샷을 남길 폴더]. 폴더를 주지 않으면 찍지 않는다.
import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import fs from "node:fs";
import https from "node:https";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { crc32, deflateSync, gunzipSync } from "node:zlib";
import { changeOf, historyOf, newsOf, recordOf, sampleOf } from "./e2e-samples.mjs";

const BASE = new URL(process.argv[2] ?? "http://localhost:5000").origin;
const CHROME = process.env.CHROME ?? "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
const FIXTURES = new URL("../../windows/MapleDock.Tests/Fixtures/", import.meta.url);
const KEY = "fake-key-for-e2e";
const LOOK_ADDRESS = "https://open.api.nexon.com/static/maplestory/character/look/";
const TEMP = fs.mkdtempSync(join(tmpdir(), "maple-dock-e2e-"));
const PROFILE = join(TEMP, "chrome");
const SHOTS = process.argv[3];
// 월드와 직업 그림이 있는 홈페이지. CI 에서는 부르지 않고 아무 그림이나 준다.
const HOMEPAGES = process.env.CI ? ["ssl.nexon.com", "lwi.nexon.com"] : [];
const fixture = name => fs.readFileSync(new URL(`${name}.json`, FIXTURES), "utf8");
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

let chrome;
// 중간에 실패하거나 Ctrl+C 로 멈춰도 여기를 지난다.
process.on("exit", () => {
    chrome?.kill("SIGKILL");
    try {
        // Chrome 은 잠금 소켓을 다른 임시 폴더에 만들고 자료 폴더에는 링크만 둔다.
        fs.rmSync(dirname(fs.readlinkSync(join(PROFILE, "SingletonSocket"))), { recursive: true, force: true });
    } catch { /* Chrome 이 뜨기 전이다. */ }
    fs.rmSync(TEMP, { recursive: true, force: true, maxRetries: 10 });
});
for (const signal of ["SIGINT", "SIGTERM"]) process.on(signal, () => process.exit(1));
if (SHOTS) fs.mkdirSync(SHOTS, { recursive: true });
await fetch(BASE).catch(() => { throw new Error(`${BASE} 에 웹이 떠 있지 않습니다.`); });

/** 네모 [왼쪽, 위, 오른쪽, 아래, RGBA] 를 차례로 칠한 PNG. 나머지는 비친다. */
function png(width, height, boxes) {
    const stride = width * 4 + 1, rows = Buffer.alloc(stride * height), header = Buffer.alloc(13);
    for (const [left, top, right, bottom, color] of boxes) for (let y = top; y < bottom; y++) for (let x = left; x < right; x++) rows.writeUInt32BE(color, y * stride + 1 + x * 4);
    header.writeUInt32BE(width, 0); header.writeUInt32BE(height, 4); header.set([8, 6], 8);
    const chunk = (type, data) => {
        const body = Buffer.concat([Buffer.from(type), data]), length = Buffer.alloc(4), check = Buffer.alloc(4);
        length.writeUInt32BE(data.length); check.writeUInt32BE(crc32(body));
        return Buffer.concat([length, body, check]);
    };
    return Buffer.concat([Buffer.from("\x89PNG\r\n\x1a\n", "latin1"), chunk("IHDR", header), chunk("IDAT", deflateSync(rows)), chunk("IEND", Buffer.alloc(0))]);
}
const ITEM = png(30, 34, [[0, 0, 30, 34, 0x788cb4ff], [6, 6, 24, 28, 0xe1e6f0ff]]);
// 넥슨 그림처럼 둘레가 비어 있다. overlaps 가 보는 몸의 자리는 이 그림의 것이다.
// 넥슨이 그림을 주지 못할 때 대신 주는 것.
const NO_IMAGE = png(256, 256, [[0, 0, 256, 256, 0xccccccff]]);
const LOOK = png(300, 300, [[109, 169, 118, 173, 0xb4b4c8ff], [118, 164, 127, 169, 0xb4b4c8ff], [127, 159, 137, 164, 0xb4b4c8ff], [130, 116, 170, 131, 0x5a3c78ff], [134, 131, 166, 151, 0xecbe96ff], [140, 138, 146, 144, 0x1e1e32ff], [154, 138, 160, 144, 0x1e1e32ff], [136, 151, 164, 185, 0xc84650ff], [138, 185, 147, 200, 0x3c3c5aff], [153, 185, 162, 200, 0x3c3c5aff]]);

const JOBS = ["나이트로드", "비숍", "히어로", "메르세데스", "은월", "제논", "아크메이지(불,독)", "레테", "호영", "엔젤릭버스터", "팔라딘"];
const HTML_NAME = "<b>굵게</b><img src=x onerror=alert(1)>", LONG_NAME = "아주길고긴이름을가진시험용캐릭터입니다";
const characters = Array.from({ length: 45 }, (_, i) => ({
    ocid: `SECRET-OCID-${i}`,
    character_name: i === 3 ? LONG_NAME : i === 4 ? HTML_NAME : `시험${i}`,
    world_name: i < 25 ? "스카니아" : i < 37 ? "루나" : i < 42 ? "크로아" : "엘리시움",
    character_class: i === 5 ? "모르는직업" : i === 44 ? "키네시스" : JOBS[i % JOBS.length],
    // 레벨 250 미만은 처음부터 숨는다. 같은 레벨은 이름의 차례라 번호의 차례 그대로다.
    character_level: Math.max(290 - i * 2, 250),
}));

/** 날짜별 기록에서 스탯과 추가옵션이 바뀌는 캐릭터. */
const CHANGING = [26, 27];
/** 0~2번은 시험 자료 그대로(1번의 무기만 주문서를 되돌릴 수 있다), 3번은 한계에 가까운 장비, 4번은 적용 중인 프리셋을 모르는 응답. */
function gearOf(index) {
    const body = JSON.parse(fixture("item-equipment").replaceAll("https://example.com/icon", "https://open.api.nexon.com/static/maplestory/item/icon/A"));
    if (index === 4) return { preset_no: null };
    if (index === 1) body.item_equipment_preset_1.find(item => item.item_equipment_slot === "무기").scroll_resilience_count = "2";
    if (index !== 3) return body;
    const all = value => Object.fromEntries(["str", "dex", "int", "luk", "all_stat", "max_hp", "max_mp", "max_hp_rate", "max_mp_rate", "attack_power", "magic_power", "armor", "speed", "jump", "boss_damage", "ignore_monster_armor", "damage"].map(name => [name, String(/rate|all_stat|damage|ignore/.test(name) ? 100 : value)]));
    const one = body.item_equipment_preset_1, weapon = one.find(item => item.item_equipment_slot === "무기");
    Object.assign(weapon, { item_name: LONG_NAME, starforce: "30", date_expire: "expired", item_total_option: all(9999), item_base_option: all(5000), item_add_option: all(1175), item_etc_option: all(1105), item_starforce_option: all(1255),
        soul_name: "아주 긴 이름을 가진 위대한 시험용 소울 적용", soul_option: "공격 시 100% 확률로 시험용 스킬 발동, 보스 몬스터 공격 시 데미지 +7%",
        potential_option_flag: "true", soul_potential_grade: "유니크", soul_potential_amplified_grade: 2, soul_potential_option_1: "공격력 +9%", soul_potential_option_2: "보스 몬스터 데미지 +20%",
        item_exceptional_option: { str: "15", dex: "15", int: "15", luk: "15", max_hp: "750", max_mp: "750", attack_power: "10", magic_power: "10", exceptional_upgrade: 1 } });
    one.find(item => item.item_equipment_slot === "모자").item_name = HTML_NAME;
    const two = structuredClone(one).filter(item => item.item_equipment_slot !== "망토"), hat = two.find(item => item.item_equipment_slot === "모자");
    hat.item_add_option.str = "77"; hat.item_total_option.str = "77";
    two.find(item => item.item_equipment_slot === "장갑").starforce = "22";
    two.push({ ...structuredClone(weapon), item_equipment_slot: "새로 생긴 자리", item_name: "모르는 자리의 장비" });
    return { ...body, item_equipment_preset_2: two, item_equipment_preset_3: structuredClone(one) };
}

/** 가짜 넥슨의 상태. refused 는 캐릭터마다 기본 정보 대신 줄 오류 코드다. lastDay 는 브라우저의 시계로 이력과 날짜별 기록이 있는 마지막 날이다. answers 는 자료 하나(이름이 "*" 면 목록과 기본 정보 말고 모두)의 응답을 바꾼다. 이름 뒤에 번호를 붙이면(`scheduler 3`) 그 캐릭터의 것만이다. status 가 0 이면 끊고, wait 는 늦추는 시간이다. */
const nexon = { mode: "ok", answers: {}, refused: {}, failing: undefined, calls: [], delays: {}, cors: true, corsLook: true, list: characters, looks: [], cdn: new Map(), noImage: undefined, lastDay: undefined };
/** 가짜 넥슨이 받은 모든 ocid. */
const sentOcids = [];
const [keyFile, certFile] = ["key.pem", "cert.pem"].map(name => join(TEMP, name));
execFileSync("openssl", ["req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-subj", "/CN=open.api.nexon.com", "-keyout", keyFile, "-out", certFile], { stdio: "pipe" });
const server = https.createServer({ key: fs.readFileSync(keyFile), cert: fs.readFileSync(certFile) }, (request, response) => {
    const url = new URL(request.url, "https://x");
    if (HOMEPAGES.includes(request.headers.host)) return response.writeHead(200, { "content-type": "image/png", "access-control-allow-origin": "*" }).end(ITEM);
    const cors = { "access-control-allow-origin": "*", "access-control-allow-headers": "x-nxopen-api-key" };
    if (request.method === "OPTIONS") return response.writeHead(204, cors).end();
    if (/^\/static\/maplestory\/(item|skill\/icon)/.test(url.pathname)) return response.writeHead(200, { "content-type": "image/png" }).end(ITEM);
    if (url.pathname.startsWith("/static/")) {
        const index = Number(url.pathname.split("/").pop());
        const isCors = "origin" in request.headers;
        const frame = url.searchParams.get("action") ?? "", key = `${index}${frame && ` ${frame}`}`;
        nexon.looks.push(isCors ? `${key} CORS` : key);
        // 넥슨의 CDN 은 처음 준 것을 남긴다. CORS 로 처음 부른 그림은 빈 그림이 남는다.
        if (!nexon.cdn.has(key)) nexon.cdn.set(key, isCors || index === nexon.noImage ? NO_IMAGE : LOOK);
        return response.writeHead(200, { "content-type": "image/png", vary: "Origin", ...(nexon.cors ? cors : {}) }).end(isCors && !nexon.corsLook ? NO_IMAGE : nexon.cdn.get(key));
    }
    if (!url.pathname.startsWith("/maplestory/v1/")) return response.writeHead(404).end();
    const ocid = url.searchParams.get("ocid"), path = url.pathname.slice("/maplestory/v1/".length);
    const grade = url.searchParams.get("character_skill_grade"), name = grade ? `skill-${grade}` : path === "scheduler/character-state" ? "scheduler" : path.split("/").pop();
    const date = url.searchParams.get("date");
    if (ocid) sentOcids.push(ocid);
    nexon.calls.push({ at: Date.now(), name, ocid, date, key: request.headers["x-nxopen-api-key"] });
    if (nexon.mode === "cut") return request.socket.destroy();
    const send = (status, body) => setTimeout(() => response.writeHead(status, { ...cors, "content-type": "application/json" }).end(body), nexon.answers[name]?.wait ?? nexon.delays[ocid] ?? 0);
    if (nexon.mode === "500" || name === nexon.failing) return send(500, "<html>");
    if (nexon.mode !== "ok") return send(400, JSON.stringify({ error: { name: nexon.mode, message: "m" } }));
    if (name === "list") return send(200, JSON.stringify({ account_list: [{ account_id: "SECRET-ACCOUNT", character_list: nexon.list }] }));
    if (name === "id") {
        const found = characters.find(({ character_name }) => character_name === url.searchParams.get("character_name"));
        return found ? send(200, JSON.stringify({ ocid: found.ocid })) : send(400, JSON.stringify({ error: { name: "OPENAPI00004" } }));
    }
    if (name === "basic" && !date && nexon.refused[ocid]) return send(400, JSON.stringify({ error: { name: nexon.refused[ocid] } }));
    const answer = nexon.answers[`${name} ${ocid?.split("-").pop()}`] ?? nexon.answers[name] ?? (name === "basic" ? undefined : nexon.answers["*"]);
    if (answer?.status === 0) return request.socket.destroy();
    if (answer?.body) return send(answer.status ?? 200, answer.body);
    if (newsOf(name)) return send(200, JSON.stringify(newsOf(name)));
    if (path.startsWith("history/")) return send(200, JSON.stringify(historyOf(name, date, (Date.parse(nexon.lastDay) - Date.parse(date)) / DAY)));
    const index = Number(ocid.split("-").pop()), daysAgo = (Date.parse(nexon.lastDay) - Date.parse(date)) / DAY, sample = date ? CHANGING.includes(index) ? changeOf(name, daysAgo) : recordOf(name, daysAgo, 1) : sampleOf(name, index);
    if (date && !sample) return send(400, JSON.stringify({ error: { name: "OPENAPI00004" } }));
    // 그날의 기본 정보는 지금과 다르다. 이날 보기에서 섞이면 드러난다.
    if (date && name === "basic") return send(200, JSON.stringify({ ...JSON.parse(fixture(name)), character_name: `옛시험${index}`, character_guild_name: "옛길드", character_image: LOOK_ADDRESS + index, ...sample }));
    if (sample) return send(200, JSON.stringify(sample));
    const body = JSON.parse(fixture(name));
    if (name === "basic") Object.assign(body, characters[index], { ocid: undefined, character_image: LOOK_ADDRESS + index });
    if (name === "item-equipment") Object.assign(body, gearOf(index));
    send(200, JSON.stringify(body));
}).listen(0, "127.0.0.1");
await once(server, "listening");

chrome = spawn(CHROME, [
    "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${PROFILE}`, "--no-first-run", "--disable-component-update",
    // 리눅스의 창 없는 Chrome 은 마우스가 없다고 알린다. 올려 보는 시험을 하게 있다고 정한다.
    "--blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4",
    "--ignore-certificate-errors", `--host-resolver-rules=${["open.api.nexon.com", ...HOMEPAGES].map(host => `MAP ${host}:443 127.0.0.1:${server.address().port}`)}`, "about:blank"], { stdio: "ignore" });
chrome.on("exit", () => { throw new Error("Chrome 이 꺼졌습니다."); });
let target;
for (let i = 0; i < 60 && !target; i++) {
    await sleep(250);
    try {
        const [port] = fs.readFileSync(join(PROFILE, "DevToolsActivePort"), "utf8").split("\n");
        target = (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find(item => item.type === "page");
    } catch { /* 아직 안 떴다. */ }
}
if (!target) throw new Error("Chrome 에 붙지 못했습니다.");
const socket = new WebSocket(target.webSocketDebuggerUrl);
await new Promise(resolve => socket.onopen = resolve);
let id = 0, checks = 0, failures = 0, transferred = 0;
const waiting = new Map(), ours = [], problems = [], urls = new Map();
/** 우리 서버의 답이 아직 오지 않은 화면 조각. */
const unanswered = new Set();
/** Fetch.enable 로 붙잡아 둔 요청. */
const held = [];
/** 있으면 붙잡은 요청에 바로 이것으로 답한다. */
let answering;
/** 그렇게 답한 요청. */
const answered = [];
/** 키 없이 우리 서버에 부른 것(path)과 그때 보낸 헤더. */
const lookups = [];
/** 우리 서버가 ocid 를 봉하는 것을 흉내 낸다(OcidSeal.cs). */
const SEALED = "sealed.e2e0.", seal = ocid => SEALED + Buffer.from(ocid).toString("base64url"), unseal = value => Buffer.from(value.slice(SEALED.length), "base64url").toString();
/** 있으면 우리 서버가 넥슨에 묻지 않고 돌려보내는 까닭이다. [상태, 이름, 글] */
let lookupRefusal;
/** 우리 서버가 저장해 둔 답을 줄 때 받은 지 몇 초가 지났는가. */
let lookupAge = 0;
/** 우리 서버가 대신 부르는 것과 저마다 하나만 받는 쿼리(LookupAddress.cs). 소식에는 쿼리가 없다. */
const LOOKUP_QUERIES = { id: "character_name", ...Object.fromEntries(["basic", "stat", "item-equipment", "symbol-equipment", "hexamatrix", "hexamatrix-stat", "pet-equipment", "cashitem-equipment", "hyper-stat", "ability", "set-effect"].map(name => [`character/${name}`, "ocid"])), "notice-event": "", "notice-update": "", notice: "" };
/** 우리 서버 대신 답한다. 기본 키 없이 띄운 서버로도 시험하게, 가짜 넥슨에 물어 그대로 넘긴다. */
async function answerLookup({ requestId, request }) {
    const path = request.url.slice(`${BASE}/nexon/`.length);
    lookups.push({ path, headers: request.headers });
    const [name, query] = path.split("?"), ocid = new URLSearchParams(query).get("ocid"), asked = ocid ? `${name}?${new URLSearchParams({ ocid: unseal(ocid) })}` : path;
    const refused = !(name in LOOKUP_QUERIES) ? [404, "LOOKUP_NOT_ALLOWED", "대신 부르지 않는 것"] : [...new URLSearchParams(query).keys()].join() !== LOOKUP_QUERIES[name] ? [400, "OPENAPI00004", "모르는 쿼리"] : lookupRefusal;
    const [status, body] = ocid && !ocid.startsWith(SEALED) ? [400, JSON.stringify({ error: { name: "LOOKUP_OUTDATED", message: "봉하지 않은 ocid" } })] : refused ? [refused[0], JSON.stringify({ error: { name: refused[1], message: refused[2] } })] : await new Promise((resolve, reject) => https.get({ host: "127.0.0.1", port: server.address().port, path: `/maplestory/v1/${asked}`, headers: { host: "open.api.nexon.com" }, rejectUnauthorized: false }, async response => {
        const parts = [];
        for await (const part of response) parts.push(part);
        const body = Buffer.concat(parts).toString();
        resolve([response.statusCode, name === "id" && response.statusCode === 200 ? JSON.stringify({ ocid: seal(JSON.parse(body).ocid) }) : body]);
    }).on("error", reject));
    cdp("Fetch.fulfillRequest", { requestId, responseCode: status, responseHeaders: [{ name: "content-type", value: "application/json" }, { name: "age", value: String(lookupAge) }], body: Buffer.from(body).toString("base64") });
}
/** 압축해 보낸 본문은 풀어 둔다. */
const unpacked = request => request.headers["Content-Encoding"] === "gzip" ? { ...request, postData: gunzipSync(Buffer.concat(request.postDataEntries.map(({ bytes }) => Buffer.from(bytes, "base64")))).toString() } : request;
socket.onmessage = ({ data }) => {
    const { id: replied, result, error, method, params } = JSON.parse(data);
    if (replied) return waiting.get(replied)(result ?? error);
    if (method === "Network.requestWillBeSent" && params.request.url.startsWith(BASE)) { ours.push(unpacked(params.request)); urls.set(params.requestId, params.request.url); if (params.request.method === "POST") unanswered.add(params.requestId); }
    if (["Network.loadingFinished", "Network.loadingFailed"].includes(method)) unanswered.delete(params.requestId);
    // 페이지를 새로 열어 끊긴 요청은 끝났다고 알려 오지 않는다.
    if (method === "Runtime.executionContextsCleared") unanswered.clear();
    if (method === "Network.loadingFinished" && urls.has(params.requestId)) transferred += params.encodedDataLength;
    if (method === "Fetch.requestPaused") { if (params.request.url.startsWith(`${BASE}/nexon/`)) answerLookup(params); else if (answering) { answered.push(params.request); cdp(answering[0], { requestId: params.requestId, ...answering[1] }); } else held.push(params.requestId); }
    if (method === "Runtime.exceptionThrown") problems.push(params.exceptionDetails.exception?.description ?? params.exceptionDetails.text);
    if (method === "Log.entryAdded" && ["security", "javascript", "violation"].includes(params.entry.source)) problems.push(`${params.entry.source}: ${params.entry.text}`);
};
const cdp = (method, params = {}) => new Promise(resolve => { waiting.set(++id, resolve); socket.send(JSON.stringify({ id, method, params })); });
const ev = async expression => {
    const { result, exceptionDetails } = await cdp("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true, userGesture: true });
    return exceptionDetails ? `EXC ${exceptionDetails.exception.description}` : result.value;
};
const until = async (expression, ms = 8000) => {
    for (const end = Date.now() + ms; Date.now() < end; await sleep(40)) if (await ev(expression) === true) return true;
    // 결과를 보지 않는 곳이 많아, 알리지 않으면 엉뚱한 것을 기다려도 느려지기만 한다. 부른 곳은 안쪽부터 적는다.
    console.log(`느림 ${ms}ms ${[...new Error().stack.matchAll(/e2e\.mjs:(\d+)/g)].slice(1).map(([, line]) => `${line}줄`).join(" < ")} ${expression}`);
    return false;
};
const ok = (name, passed, detail = "") => { checks++; if (passed !== true) failures++; console.log(`${passed === true ? "ok  " : "FAIL"} ${name}${passed === true ? "" : ` ${detail || JSON.stringify(passed)}`}`); };
const size = async (width, height) => { await cdp("Emulation.setDeviceMetricsOverride", { width, height, deviceScaleFactor: 1, mobile: width < 700 }); await sleep(150); };
const shot = async (name, full = false) => SHOTS && fs.writeFileSync(join(SHOTS, `${name}.png`), Buffer.from((await cdp("Page.captureScreenshot", { captureBeyondViewport: full })).data, "base64"));
/** 처음 온 것처럼 연다. Chrome 은 같은 주소로 다시 가도 보던 자리를 기억한다. */
const visit = async () => { await ev(`history.replaceState(null, "")`); await cdp("Page.navigate", { url: `${BASE}/` }); };
const load = async () => { await visit(); await until("document.readyState === 'complete' && document.fonts.size === 1"); };
const press = async (key, code = key, keyCode = 0, text) => { await cdp("Input.dispatchKeyEvent", { type: "keyDown", key, code, windowsVirtualKeyCode: keyCode, text }); await cdp("Input.dispatchKeyEvent", { type: "keyUp", key, code, windowsVirtualKeyCode: keyCode }); };
/** 화면이 둘 이상인 묶음의 첫 화면은 아래의 고르는 줄에서 누른다. 위의 탭은 마지막에 본 화면을 연다. */
const click = selector => ev(`document.querySelector(${JSON.stringify(selector.replace(/^#tab-(equipment|skills|growth)$/, "#view-$1"))}).click()`);
/** 브라우저의 시계만 돌린다. 받은 지 15분이 안 되면 새로고침해도 부르지 않는다. */
const later = (minutes = 16) => ev(`void (window.name = Number(window.name) + ${minutes} * 60000)`);
const refresh = async () => { await later(); await click("#refresh"); };
const forget = async () => { await click("#open-settings"); await click("#forget-key"); await click("#remove-key"); };
const submit = key => ev(`(() => { const input = document.querySelector("#key"); input.value = ${JSON.stringify(key)}; input.dispatchEvent(new Event("input", { bubbles: true })); document.querySelector("#save-key").click(); })()`);
const text = selector => ev(`document.querySelector(${JSON.stringify(selector)})?.textContent.trim()`);
const screen = "document.body.dataset.screen";
const noScroll = () => ev("document.documentElement.scrollWidth <= innerWidth && [...document.querySelectorAll('.scroll, #worlds, main')].every(x => x.clientWidth === 0 || x.scrollWidth <= x.clientWidth)");
/** 화면이 쓰는 모듈의 폴더. 다른 주소로 부르면 따로 도는 모듈이 된다. */
const MODULES = `document.querySelector("script[type=module]").src.replace(/[^/]+$/, "")`;
const card = index => `.card[data-character="${index}"]`;
const position = () => ev("document.querySelector('#picker .scroll').scrollTop + scrollY");
const isActive = index => ev(`document.querySelector('${card(index)}').getAttribute("aria-current") === "true" && document.querySelectorAll(".card[aria-current]").length === 1`);
const names = selector => ev(`[...document.querySelectorAll("${selector} > .card")].map(x => x.dataset.name).join("|")`);
const idle = () => until(`!document.querySelector("#refresh").ariaDisabled`, 20000);
/** 뒤에서 다시 그리는 개요까지 보냈다. */
const settled = async () => { await idle(); for (let before = -1; before !== ours.length; await sleep(300)) before = ours.length; };
/** 목록 없이 여는 도구가 character.css 에 기대는 요소. 스크립트가 붙이는 이름과 id 로 고르는 규칙은 WebTests 가 보지 못한다. */
const leaning = () => ev(`(() => {
    const late = [...document.styleSheets].find(x => x.href.includes("/character.")), seen = [...document.getElementById(${screen}).querySelectorAll("*")].filter(x => x.checkVisibility());
    const read = () => seen.map(x => ["", "::before", "::after"].map(part => { const style = getComputedStyle(x, part); return [...style].map(name => style.getPropertyValue(name)).join(); }).join());
    const full = read(); late.disabled = true; const bare = read(); late.disabled = false;
    return seen.length ? seen.filter((_, i) => full[i] !== bare[i]).map(x => x.localName + "." + x.className).join(" ") : "보이는 것이 없음";
})()`);
const loaded = () => until("[...document.images].filter(x => x.checkVisibility() && x.getBoundingClientRect().top < innerHeight && x.getBoundingClientRect().bottom > 0).every(x => x.complete && x.naturalWidth) && document.fonts.status === 'loaded'", 10000);
const nextFrame = () => ev("new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve(true))))");
const overlaps = () => ev(`(() => {
    const box = x => x.getBoundingClientRect(), hit = (a, b) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
    const banner = document.querySelector(".page:not([hidden]) .banner"), look = banner.querySelector(".look");
    if (!look || look.hidden) return true;
    const b = box(look), zoom = b.width / 300, body = { left: b.left + 104 * zoom, right: b.left + 170 * zoom, top: b.top + 115 * zoom, bottom: b.top + 200 * zoom };
    return ![...banner.querySelectorAll("h2, .affiliation, .power, .dps")].some(x => { const r = document.createRange(); r.selectNodeContents(x); return hit(r.getBoundingClientRect(), body); });
})()`);
/** 누르는 곳은 32px 이상이다. 강화 통계의 막대는 가까운 곳을 눌러도 되고 앞뒤 버튼으로도 옮겨 세지 않는다. 폭 352 아래에서는 탭 열과 새로고침이 다 들어가지 않아 탭의 폭만 28px 까지 둔다. */
const smallTargets = (within = "body") => ev(`[...document.querySelector("${within}").querySelectorAll("button, a.button, a, input, summary")].filter(x => x.checkVisibility() && !x.closest(".day-bars")).map(x => { const r = (x.closest("label") ?? x).getBoundingClientRect(), a = getComputedStyle(x, "::after"); const extra = a.content !== "none" && a.top.startsWith("-") ? -2 * parseFloat(a.top) : 0; return [x.textContent.trim().slice(0, 12), Math.round(r.width + extra), Math.round(r.height + extra), x.role === "tab" && innerWidth < 352 ? 28 : 32]; }).filter(([, w, h, min]) => w < min || h < 32).map(String).join(" / ")`);

for (const domain of ["Page", "Network", "Runtime", "Log"]) await cdp(`${domain}.enable`);
// 시계는 한국 시각 아침 6시에서 시작해, 시험하는 사이에 날이 바뀌지 않는다. 돌린 만큼은 새로고침해도 남게 window.name 에 둔다.
const DAY = 86_400_000, morning = 6 * 3_600_000 - (Date.now() + 9 * 3_600_000) % DAY;
await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `{ window.name ||= "${morning}"; const Real = Date, now = () => Real.now() + Number(window.name); window.Date = class extends Real { constructor(...values) { super(...values.length ? values : [now()]); } static now() { return now(); } }; }` });
// 17.4 전의 Safari 에는 AbortSignal.any 가 없다.
await cdp("Page.addScriptToEvaluateOnNewDocument", { source: "delete AbortSignal.any; window.shifts = 0; new PerformanceObserver(list => { for (const e of list.getEntries()) if (!e.hadRecentInput) window.shifts += e.value; }).observe({ type: 'layout-shift', buffered: true });" });

// 첫 화면
await size(1200, 800); await load(); await sleep(500);
const first = [...urls.values()].map(url => url.slice(BASE.length)); const fonts = first.filter(url => url.includes(".ttf"));
const fontBytes = await ev("performance.getEntriesByType('resource').filter(x => x.name.includes('.ttf')).reduce((n, x) => n + x.transferSize, 0)");
console.log(`     첫 화면 ${first.length}건, 서체 빼고 ${Math.round((transferred - fontBytes) / 102.4) / 10}KB, 서체 ${Math.round(fontBytes / 1024)}KB`);
ok("첫 화면은 서체 빼고 45KB 아래", transferred - fontBytes < 45 * 1024); ok("쓰지 않는 모듈은 받지 않음", !first.some(url => /compar|character|library|looks|banner|faces|union|news|weekly|crystals|odds|enhancement|listing|dumm|capture|tooltip|growth|history|records|days?\b/.test(url)), first.join(" "));
ok("같은 파일을 두 번 받지 않음", new Set(first).size === first.length, first.join(" "));
ok("서체 한 번", fonts.length === 1, fonts.join());
const cached = await ev(`(async () => { const { src } = document.querySelector("script[type=module]"), read = async url => (await fetch(url, { cache: "no-store" })).headers.get("cache-control"); return JSON.stringify([await read(src), await read(src.replace(/\\/m\\/[^/]+/, "/m/0123456789abcdef"))]); })()`);
ok("모듈은 오래 두고, 옛 폴더로 부르면 두지 않음", cached === '["max-age=31536000, immutable","no-cache"]', cached);
ok("키를 보내지 않는다는 말은 늘 보이고 나머지는 접음", await ev(`document.querySelector("#key-notice").checkVisibility() && !document.querySelector("#key-setup details[open]")`) && await text("#key-notice") === "키는 이 브라우저에만 저장하고 우리 서버로 보내지 않습니다. 여럿이 쓰는 컴퓨터라면 다 쓴 뒤 설정에서 키를 지워 주세요.", await text("#key-notice"));
ok("출처와 고지는 두 줄", await ev(`[...document.querySelectorAll("footer p")].map(x => x.textContent).join("|")`) === "Data based on NEXON Open API|이미지 출처: 넥슨 · 비공식 서비스 · 고지" && await ev(`[...document.querySelectorAll("footer p")].every(x => { const range = document.createRange(); range.selectNodeContents(x); return new Set([...range.getClientRects()].map(y => Math.round(y.bottom / 8))).size === 1; })`), await text("footer"));
ok("첫 화면은 키 입력", await ev(`${screen} === "key-setup" && document.querySelector("#save-key").disabled`));
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740]]) { await size(w, h); ok(`키 화면 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`key-${w}`, w === 360); }
await click("#key-setup summary"); const small = await smallTargets(); ok("펼쳐도 360 누르는 곳 32px", small === "" && await noScroll(), small); await shot("key-open-360", true); await click("#key-setup summary");
ok("발급 버튼은 1단계 줄", await ev(`document.querySelector("#key-setup li:first-child a").textContent === "키 발급받기" && !document.querySelector("#key-setup .key-form a")`));
await size(1200, 800);
// 키 없이 쓰는 도구
const toolRows = () => ev(`[...document.querySelectorAll("#tools .row")].filter(x => x.checkVisibility()).map(x => x.id).join()`), KEYLESS_TOOLS = "open-listing";
const atListing = `${screen} === "listing" && document.activeElement === document.querySelector("#listing h2")`;
const canEnterKey = () => ev(`document.querySelector("#enter-key").checkVisibility() && !document.querySelector("#sync").checkVisibility()`);
ok("키가 없으면 매물 계산만", await toolRows() === KEYLESS_TOOLS, await toolRows()); await click("#open-listing"); ok("키 없이 매물 계산", await until(atListing) && await canEnterKey());
await ev(`(() => { const input = document.querySelector("#listing [data-name=stat]"); input.value = "60"; input.dispatchEvent(new Event("input", { bubbles: true })); })()`); ok("키 없이도 셈", await until(`document.querySelector("#listing .listing-result").textContent.includes("추가옵션 60급")`)); await loaded(); await shot("listing-keyless-1200");
for (const [w, h] of [[360, 740], [320, 640]]) { await size(w, h); ok(`키 없는 매물 계산 ${w}`, await smallTargets() === "" && await noScroll(), await smallTargets()); await shot(`listing-keyless-${w}`, true); } await size(1200, 800);
await ev("void (window.old = true)"); await cdp("Page.reload"); ok("키 없이 F5 는 보던 도구", await until(`!window.old && ${atListing}`) && await toolRows() === KEYLESS_TOOLS);
await ev("history.back()"); ok("키 없이 뒤로 가면 키 화면", await until(`${screen} === "key-setup" && document.querySelector("#key").checkVisibility()`)); await ev("history.forward()"); ok("앞으로 가면 도구", await until(atListing));
await click("#enter-key"); ok("버튼으로 키 화면에 돌아옴", await ev(`${screen} === "key-setup" && document.activeElement.id === "key" && history.state === null`)); ok("키 없이는 넥슨을 부르지 않음", nexon.calls.length === 0);
await submit("키 키"); ok("형식 오류", (await text("#key-error")).startsWith("키 형식이 아닙니다"));
await submit(`  ${KEY}\n`);
ok("즐겨찾기가 없으면 고르기", await until(`${screen} === "picker"`));
ok("앞뒤 공백을 뗀 키", nexon.calls[0].key === KEY);

// 고르기
const rows = () => ev(`[...document.querySelectorAll("#worlds li:not([hidden]) .row")].map(x => x.querySelector(".row-title").textContent + x.querySelector(".count").textContent + (x.hasAttribute("aria-current") ? "*" : "")).join(" ")`);
ok("월드 순서와 첫 월드", await rows() === "전체45* 스카니아25 루나12 크로아5 엘리시움3", await rows());
ok("아직 연 캐릭터가 없으면 첫 캐릭터", await text("#switcher strong") === "시험0" && await isActive(0));
ok("카드 45", await ev(`document.querySelectorAll(".shown .card").length === 45`));
ok("월드 아이콘을 눌러도 카드가 눌림", await ev(`(({ left, top }) => document.elementFromPoint(left + 8, top + 8).closest(".pick") === document.querySelector('${card(0)} .pick'))(document.querySelector('${card(0)} .world-icon').getBoundingClientRect())`));
ok("월드 줄이 수까지 읽힘", await ev(`[...document.querySelectorAll("#worlds li:not([hidden]) .row")].slice(0, 2).map(x => x.ariaLabel).join("|")`) === "전체, 캐릭터 45명|스카니아, 캐릭터 25명");
await ev(`document.querySelector("#worlds .row").focus()`); const steps = []; for (const key of ["ArrowUp", "ArrowDown", "ArrowDown", "End", "ArrowDown", "ArrowUp", "Home"]) { await press(key); steps.push(await ev("document.activeElement.dataset.world")); }
ok("화살표로 월드 줄을 옮기고 열지는 않음", steps.join() === ",스카니아,루나,엘리시움,엘리시움,크로아," && await text("#world-title") === "전체", steps.join());
ok("HTML 이름은 글자", await ev(`document.querySelector('${card(4)} strong').textContent === ${JSON.stringify(HTML_NAME)} && !document.querySelector("b")`));
ok("모르는 직업은 그림 없음", (await text(`${card(5)} span.job`)) === "그림 없음");
ok("그림을 안 불렀음", nexon.calls.length === 1);
await loaded(); await shot("picker-1200");
ok("그림은 보일 때 받음", await ev(`[...document.querySelectorAll(".card img[src]")].every(x => x.loading === "lazy")`));
await click('#worlds [data-world="루나"]');
ok("루나 12명", await text("#world-title") === "루나" && await text(".world-count") === "12명");
await click(`${card(30)} [data-action=favorite]`);
ok("즐겨찾기가 맨 앞", (await names(".shown")).startsWith("시험30|시험25"));
await click(`${card(26)} [data-action=hide]`); await click(`${card(27)} [data-action=hide]`);
ok("숨기면 수가 줄고 옆에 숨긴 수가 생김", await text(".world-count") === "10명" && await text(".world-count + .hidden-toggle") === "숨김 2명" && await ev(`document.querySelector(".hidden-toggle").ariaExpanded === "false" && document.querySelector("#hidden-part").hidden`));
ok("숨긴 뒤 초점", await ev(`document.activeElement === document.querySelector('${card(28)} .hide')`));
ok("숨기기 버튼에 이름이 읽힘", await ev(`document.activeElement.ariaLabel`) === "시험28 숨기기");
ok("별 버튼에도 이름이 읽히고 툴팁은 그대로", await ev(`[30, 28].map(i => document.querySelector('.card[data-character="' + i + '"] [data-action=favorite]')).map(x => x.ariaLabel + "/" + x.title).join()`) === "시험30 즐겨찾기 해제/즐겨찾기 해제,시험28 즐겨찾기에 추가/즐겨찾기에 추가");
await click(".hidden-toggle"); ok("펼치기", await ev(`document.querySelector(".hidden-toggle").ariaExpanded === "true"`) && await names(".hidden-cards") === "시험26|시험27" && await ev(`document.querySelector(".hidden-cards").checkVisibility()`));
ok("숨긴 카드는 그림만 흐림", await ev(`[...document.querySelectorAll(".hidden-cards :is(strong, .secondary, .star)")].every(x => { for (; x; x = x.parentElement) if (getComputedStyle(x).opacity !== "1") return false; return true; }) && [...document.querySelectorAll(".hidden-cards img")].every(x => getComputedStyle(x).filter === "opacity(0.6)")`));
await loaded(); await shot("picker-hidden-1200");
await click(`${card(26)} [data-action=hide]`); ok("다시 보이기", await text(".world-count") === "11명" && await text(".hidden-toggle") === "숨김 1명 접기"); await click(".hidden-toggle");
ok("키보드로도 숨기기가 보임", await ev(`(() => { document.querySelector('${card(25)} .hide').focus(); return getComputedStyle(document.querySelector('${card(25)} .hide')).opacity === "1"; })()`));
const stored = await ev(`JSON.stringify({ ...localStorage, "api-key": "" })`); ok("키의 자리 말고는 저장에 ocid·키 없음", !stored.includes("SECRET") && !stored.includes(KEY) && /[0-9a-f]{64}/.test(stored));
ok("우리 서버 재호출 없음", ours.filter(request => request.method === "POST" && !request.url.endsWith("/fragments/listing")).length === 1);

// 캐릭터
nexon.calls.length = 0;
// 잠깐 보이는 것을 읽기 전에 지나가지 않게 늦춘다.
nexon.delays[characters[30].ocid] = 500;
await click(`${card(30)} .pick`);
ok("받는 동안 안내", await ev(`!document.querySelector("#page-loading").hidden`)); delete nexon.delays[characters[30].ocid];
ok("개요가 뜸", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30" && !document.querySelector("#panel-overview").hidden`));
await settled(); ok("개요에 드는 호출만", nexon.calls.map(call => call.name).join().endsWith(",item-equipment") && nexon.calls.map(call => call.name).sort().join() === "basic,item-equipment,stat");
await loaded(); await sleep(200); await shot("overview-1200");
ok("내 캐릭터가 섬", await ev(`!document.querySelector("#panel-overview .look").hidden`)); ok("글자를 가리지 않음", await overlaps());
ok("조회 시각", /^\d+월 \d+일 \d\d:\d\d 조회$/.test(await text("#panel-overview .banner .fetched")));
const HELP_OPEN = `document.querySelector("#dps-tip").matches(":popover-open")`, helpOpen = () => ev(HELP_OPEN);
ok("전투력 아래에 실전 예상 DPS", /^실전 예상 DPS 약 [\d,.]+[만억조](~[\d,.]+[만억조])?$/.test(await text("#panel-overview .dps p")) && await ev(`document.querySelector("#panel-overview .dps").previousElementSibling.matches(".power")`), await text("#panel-overview .dps p"));
ok("도움말은 접어 둠", !await helpOpen()); await click("#panel-overview .help"); ok("누르면 도움말이 열림", await helpOpen() && (await text("#dps-tip")).startsWith("물약 없이") && await ev(`document.querySelector(".help").title === document.querySelector("#dps-tip").firstChild.data`)); await shot("overview-dps-1200");
await click("#panel-overview .help"); ok("다시 누르면 닫힘", !await helpOpen());
await ev(`document.querySelector("#panel-overview .help").focus()`); await press("Enter", "Enter", 13, "\r"); const openedByKey = await helpOpen(); await press("Escape", "Escape", 27); ok("키보드로 열고 닫음", openedByKey && !await helpOpen() && await ev(`document.activeElement.ariaLabel`) === "DPS 설명");
ok("도움말은 넥슨도 우리 서버도 부르지 않음", nexon.calls.length === 3);
ok("사이드바 캐릭터", await text("#switcher strong") === "시험30" && await text(".switcher-subtitle") === "루나 · Lv.250" && await ev(`!document.querySelector("#switcher .star").hidden`));
ok("고른 월드 표시 없음", !(await rows()).includes("*"));
await ev(`navigator.clipboard.writeText = async value => { window.copied = value; }`); await click("[data-summary]");
const before = await ev("window.copied"); ok("요약 복사", before.includes("시험30") && before.includes("스타포스") && await text("[data-summary]") === "요약 복사됨");
ok("복사 글자 되돌아옴", await until(`document.querySelector("[data-summary]").textContent === "요약 복사"`, 2500));
await ev(`document.querySelector("#tab-overview").focus()`); await press("ArrowRight", "ArrowRight", 39);
ok("화살표로 탭 이동", await ev(`document.activeElement.id === "tab-equipment" && !document.querySelector("#panel-overview").hidden`));
await press("Enter", "Enter", 13, "\r");
ok("장비가 뜸", await until(`document.querySelectorAll("#panel-equipment .preset:not([hidden]) .slot").length === 25`));
ok("개요에서 받은 장비로 그림", nexon.calls.length === 3);
await loaded(); await sleep(200); await shot("equipment-1200");
await click("#tab-overview");
await click("#tab-equipment"); ok("오가도 다시 부르지 않음", nexon.calls.length === 3);
ok("End·Home", await (async () => { await ev(`document.querySelector("#tab-equipment").focus()`); await press("Home", "Home", 36); return ev(`document.activeElement.id === "tab-overview"`); })());
nexon.delays[characters[30].ocid] = 500; await refresh(); ok("새로고침 글자", await text("#refresh") === "불러오는 중"); delete nexon.delays[characters[30].ocid];
ok("장비의 새로고침은 기본 정보와 장비", await until(`document.querySelector("#refresh").textContent.trim() === "새로고침"`) && nexon.calls.slice(3).map(call => call.name).sort().join() === "basic,item-equipment");
await click("#switcher"); ok("전환 버튼은 그 월드의 고르기", await text("#world-title") === "루나" && await ev(`document.querySelector('${card(30)}').getAttribute("aria-current") === "true"`) && await until(`!document.querySelector('${card(30)} .look').hidden`));
await loaded(); await shot("picker-active-1200");
const spot = await ev(`(() => { const r = document.querySelector('${card(25)}').getBoundingClientRect(); return { x: r.left + 60, y: r.top + 80 }; })()`);
await cdp("Input.dispatchMouseEvent", { type: "mouseMoved", ...spot }); await sleep(150); ok("마우스를 올리면 숨기기가 보임", await ev(`getComputedStyle(document.querySelector('${card(25)} .hide')).opacity === "1" && getComputedStyle(document.querySelector('${card(28)} .hide')).opacity === "0"`)); await shot("picker-hover-1200");
await click(`${card(30)} [data-action=favorite]`); await click(`${card(30)} [data-action=hide]`); ok("보던 캐릭터를 숨기면 첫 캐릭터로", await text("#switcher strong") === "시험0" && await ev(`!document.querySelector(".card[aria-current]")`));
await click(`${card(30)} [data-action=hide]`); await click(`${card(30)} [data-action=favorite]`); ok("다시 보이면 보던 캐릭터로", await text("#switcher strong") === "시험30" && await isActive(30));
await ev(`(() => { const other = window.open("/notices"), saved = JSON.parse(localStorage.choices); window.before = localStorage.choices; other.localStorage.setItem("choices", JSON.stringify({ ...saved, world: "크로아", hidden: [...saved.hidden, "0".repeat(64)] })); other.close(); })()`);
await sleep(200); await click('#worlds [data-world="루나"]'); ok("다른 탭에서 숨긴 것이 지워지지 않음", await ev(`localStorage.choices.includes("0".repeat(64))`) && await text("#world-title") === "루나"); await ev(`localStorage.setItem("choices", window.before)`);
// 넥슨을 부를 때마다 횟수가 저장된다. 그때마다 카드를 다시 놓으면 누르던 클릭이 사라진다.
await ev(`(() => { window.heard = window.moved = 0; window.addEventListener("storage", ({ key }) => window.heard += key === "calls"); new MutationObserver(list => window.moved += list.length).observe(document.querySelector("#picker .shown"), { childList: true }); const other = window.open("/notices"); other.localStorage.setItem("calls", localStorage.calls + " "); other.close(); })()`);
ok("다른 창이 넥슨을 불러도 카드를 다시 놓지 않음", await until("window.heard > 0") && await ev("window.moved") === 0, await ev("window.moved"));
const called = nexon.calls.length; await click(`${card(30)} .pick`); await sleep(400);
ok("보던 캐릭터로 돌아오면 그대로", nexon.calls.length === called && await text("#panel-equipment h2") === "시험30" && await ev(`!document.querySelector("#panel-equipment").hidden`)); await click("#switcher");

// 폭마다
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await click('#worlds [data-world=""]'); await loaded();
    ok(`고르기 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`picker-${w}`);
    if (w === 1200 || w === 360) {
        await click(`${card(2)} [data-action=hide]`); ok(`숨겨도 밀리지 않음 ${w}`, await position() === 0, await position());
        await click(".hidden-toggle"); ok(`펼치면 그 자리로 옮겨 감 ${w}`, await position() > 0 && await ev(`(() => { const note = document.activeElement, { top, bottom } = note.getBoundingClientRect(); return note.textContent === "직접 숨긴 캐릭터와 레벨 250 미만 캐릭터입니다." && top >= 0 && bottom <= innerHeight; })()`)); await click(".hidden-toggle"); ok(`접기 ${w}`, await ev(`document.querySelector("#hidden-part").hidden && document.activeElement.matches(".hidden-toggle")`)); await click(`${card(2)} [data-action=hide]`);
        await ev(`document.querySelector('${card(35)}').scrollIntoView({ block: "center" })`); const at = await position();
        await click(`${card(35)} [data-action=hide]`); await sleep(100); ok(`아래에서 숨겨도 밀리지 않음 ${w}`, at > 0 && await position() === at, `${at} ${await position()}`); await click(`${card(35)} [data-action=hide]`);
        await click(`${card(35)} [data-action=favorite]`); await sleep(100); ok(`즐겨찾기에 넣어도 밀리지 않음 ${w}`, await position() === at, `${at} ${await position()}`); await click(`${card(35)} [data-action=favorite]`); await click('#worlds [data-world=""]');
    }
    if (w < 700) { const tiny = await smallTargets(); ok(`고르기 ${w} 누르는 곳 32px`, tiny === "", tiny); ok(`카드 두 칸 ${w}`, await ev(`getComputedStyle(document.querySelector(".cards")).gridTemplateColumns.split(" ").length >= 2`)); }
    for (const i of [1, 3, 4, 5]) {
        await click(`${card(i)} .pick`); await click("#tab-overview"); await until(`!document.querySelector("#panel-overview").hidden`); await loaded(); await sleep(150);
        ok(`개요 ${w} #${i} 가로 스크롤 없음`, await noScroll()); ok(`개요 ${w} #${i} 글자를 가리지 않음`, await overlaps());
        if (w > 320) await shot(`overview-${i}-${w}`, w === 360);
        if (i === 3) ok(`개요 ${w} 직업과 길드와 조회 시각이 잘리지 않음`, await ev(`(() => { const [line, time] = [".affiliation-text", ".fetched"].map(part => document.querySelector("#panel-overview .banner " + part)); return line.scrollWidth <= line.clientWidth && time.textContent !== "" && time.getBoundingClientRect().right <= time.closest(".banner").getBoundingClientRect().right; })()`));
        if (i === 3) ok(`전투 보조 ${w} 이름이 잘리지 않음`, await ev(`(() => { const x = [...document.querySelectorAll("#panel-overview .stats section")].find(x => x.querySelector("h3").textContent === "전투 보조"); return x.checkVisibility() && x.querySelectorAll("dt").length === 6 && [...x.querySelectorAll("dt")].every(x => x.scrollWidth <= x.clientWidth); })()`));
        if (i === 1) { if (w < 700) { const tiny = await smallTargets(); ok(`개요 ${w} 누르는 곳 32px`, tiny === "", tiny); } await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); await loaded(); await sleep(150); ok(`장비 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`equipment-${w}`); }
        await click("#switcher");
    }
}
await size(360, 740); await click(`${card(1)} .pick`); await click("#tab-overview"); await until(`!document.querySelector("#panel-overview").hidden`); ok("휴대폰에서는 도구가 접혀 있음", await toolRows() === ""); await ev("scrollTo(0, 0)"); await click("#to-tools"); await loaded(); await shot("tools-360");
ok("버튼을 누르면 바로 아래에 펼쳐짐", await ev(`(() => { const rows = [...document.querySelectorAll("#tools .row")].map(x => x.getBoundingClientRect()); return rows.length === 7 && rows[0].top >= document.querySelector("#to-tools").getBoundingClientRect().bottom && rows.every(x => x.height >= 32 && x.bottom <= innerHeight) && document.querySelector("#to-tools").ariaExpanded === "true"; })()`) && await noScroll()); await ev(`document.querySelector("#to-tools").focus()`); await press("Tab", "Tab", 9); ok("다음 초점은 첫 도구", await ev("document.activeElement.id") === "open-news");
await press("Escape", "Escape", 27); ok("Esc 로 접으면 초점은 버튼", await toolRows() === "" && await ev(`document.activeElement.id === "to-tools" && document.activeElement.ariaExpanded === "false"`)); await click("#to-tools"); await click("#open-listing"); ok("도구를 고르면 접힘", await until(atListing) && await toolRows() === ""); await ev("history.back()"); await until(`${screen} === "character"`);
const tap = async selector => { const [x, y] = await ev(`(r => [r.left + r.width / 2, r.top + r.height / 2])(document.querySelector(${JSON.stringify(selector)}).getBoundingClientRect())`); for (const type of ["mousePressed", "mouseReleased"]) await cdp("Input.dispatchMouseEvent", { type, x, y, button: "left", clickCount: 1 }); }, toolsState = () => ev(`document.querySelector("#open-news").checkVisibility() + " " + document.querySelector("#to-tools").ariaExpanded`);
await ev("scrollTo(0, 150)"); await nextFrame(); await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); await settled(); await tap("#to-tools"); await tap("#view-equipment"); ok("보던 탭을 눌러도 도구가 접힘", await toolsState() === "false false", await toolsState());
await tap("#to-tools"); const isOpened = await toolsState(); await tap("#tab-overview"); ok("펼친 채 탭을 누르면 탭이 열리고 도구는 접힘", isOpened === "true true" && await toolsState() === "false false" && await ev(`!document.querySelector("#panel-overview").hidden && document.activeElement.id === "tab-overview"`), `${isOpened} ${await toolsState()}`); await nextFrame(); ok("접힌 만큼 밀리지 않고 보던 자리", await ev("scrollY") === 150, await ev("scrollY")); await shot("tools-tab-360");
await ev("scrollTo(0, 0)"); await nextFrame(); await tap("#to-tools"); await ev(`document.querySelector("#tab-overview").focus()`); await press("Enter", "Enter", 13, "\r"); ok("키보드로 탭을 열어도 접히고 초점은 그 탭", await toolsState() === "false false" && await ev("document.activeElement.id") === "tab-overview");
await tap("#to-tools"); await ev(`document.querySelector("#tools").click()`); const isKept = await toolsState(); await tap("#to-tools"); ok("메뉴의 빈 자리를 누르면 그대로, 도구를 다시 누르면 접힘", isKept === "true true" && await toolsState() === "false false", `${isKept} ${await toolsState()}`);
await tap("#to-tools"); await tap("#open-settings"); await until(`document.querySelector("#key-dialog").open`); await tap("#key-dialog-title"); await tap("#close-key-dialog"); await until(`!document.querySelector("#key-dialog").open`); await nextFrame(); ok("설정을 닫으면 펼친 메뉴의 설정으로 돌아옴", await toolsState() === "true true" && await ev("document.activeElement.id") === "open-settings", `${await toolsState()} ${await ev("document.activeElement.id")}`); await press("Escape", "Escape", 27); await ev("scrollTo(0, 0)"); await nextFrame();
ok("불러오기는 그림만 남아도 이름이 읽힘", await ev(`document.querySelector("#sync").offsetWidth < 60 && document.querySelector("#sync").innerText.trim() === "불러오기"`)); await click("#switcher");
await size(1200, 800); ok("창에서는 도구 버튼이 없음", await ev(`!document.querySelector("#to-tools").checkVisibility()`));
for (const w of [1500, 1300, 1100, 1000, 900, 820, 760, 720, 660, 560, 480, 420]) { await size(w, 800); await click(`${card(1)} .pick`); await click("#tab-overview"); await until(`!document.querySelector("#panel-overview").hidden`); await loaded(); await sleep(100); ok(`배너 ${w}`, await overlaps() === true && await noScroll() === true); ok(`배너 ${w} 의 글자가 넘치지 않음`, await ev(`(() => { const box = document.querySelector("#panel-overview .banner").getBoundingClientRect(); return [...document.querySelectorAll("#panel-overview .banner :is(.name, .power, .help)")].every(x => { const r = x.getBoundingClientRect(); return r.top >= box.top && r.right <= box.right && r.bottom <= box.bottom; }); })()`)); ok(`배너 ${w} 에도 내 캐릭터가 섬`, await ev(`!document.querySelector("#panel-overview .look").hidden`)); await shot(`banner-${w}`); await click("#switcher"); }
await size(1200, 800);
await ev(`document.querySelector("#picker .scroll").scrollTop = 300`); const seenAt = await position(); await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); ok("불러오기를 눌러도 보던 자리", seenAt > 0 && await position() === seenAt, `${seenAt} ${await position()}`);
const longStat = JSON.parse(fixture("stat")); longStat.final_stat.find(x => x.stat_name === "보스 몬스터 데미지").stat_value = "123456.00"; nexon.answers = { stat: { body: JSON.stringify(longStat) } };
await size(860, 800); await click(`${card(0)} .pick`); await until(`document.querySelector("#panel-overview h2")?.checkVisibility()`); await loaded(); await sleep(100); await shot("overview-860"); ok("스탯은 이름이 길어도 한 줄", await ev(`[...document.querySelectorAll("#panel-overview .stats dl > div")].every(x => x.offsetHeight < 24 && x.scrollWidth <= x.clientWidth)`) && await ev(`[...document.querySelectorAll("#panel-overview .stats dt")].some(x => x.scrollWidth > x.clientWidth)`)); nexon.answers = {}; await click("#switcher"); await size(1200, 800);

// 터치 기기. 새로 열어 화면 밖 그림을 미리 받지 않는지도 본다.
await cdp("Emulation.setEmulatedMedia", { features: [{ name: "hover", value: "none" }, { name: "pointer", value: "coarse" }] }); await cdp("Emulation.setTouchEmulationEnabled", { enabled: true });
await size(360, 740); await ev(`localStorage.setItem("kept", localStorage.choices); localStorage.removeItem("choices")`); await cdp("Network.clearBrowserCache"); await cdp("Page.reload"); await until(`document.querySelectorAll(".shown .card").length === 45`); await loaded();
ok("터치 기기로 보임", await ev(`matchMedia("(hover: none)").matches`));
ok("터치에서는 숨기기가 늘 보임", await ev(`[...document.querySelectorAll(".hide")].every(x => getComputedStyle(x).opacity === "1")`));
ok("버튼과 월드 아이콘이 겹치지 않음", await ev(`[...document.querySelectorAll(".card")].every(x => { const [i, h, s] = [".world-icon", ".hide", ".star"].map(y => x.querySelector(y).getBoundingClientRect()); return i.right <= h.left && h.right <= s.left + 1; })`));
ok("화면 밖 그림은 받지 않음", await ev(`!document.querySelector('${card(44)} img.job').complete`)); await shot("picker-touch-360");
await click(`${card(1)} .pick`); await until(`document.querySelector("#panel-overview .help")?.checkVisibility()`); await loaded(); await sleep(200);
const touchHelp = async () => { const [x, y] = await ev(`(() => { const r = document.querySelector("#panel-overview .help").getBoundingClientRect(); return [r.right + 5, r.top + r.height / 2]; })()`); await cdp("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: [{ x, y }] }); await cdp("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] }); };
await touchHelp(); ok("손끝으로도 도움말이 열리고 화면 안에 보임", await until(HELP_OPEN) && await ev(`(() => { const r = document.querySelector("#dps-tip").getBoundingClientRect(); return r.left >= 0 && r.right <= innerWidth && r.top >= document.querySelector("#panel-overview .help").getBoundingClientRect().bottom && r.bottom <= innerHeight; })()`) && await noScroll()); await shot("overview-dps-360"); await touchHelp(); ok("다시 누르면 닫힘", await until(`!${HELP_OPEN}`));
await ev(`localStorage.setItem("choices", localStorage.kept); localStorage.removeItem("kept")`); await cdp("Emulation.setEmulatedMedia", { features: [] }); await cdp("Emulation.setTouchEmulationEnabled", { enabled: false });
await size(1200, 800); await visit(); await until(`${screen} === "character"`); await click("#switcher"); await click('#worlds [data-world=""]');

// 장비 탭
const gear = {
    slot: name => `[...document.querySelectorAll(".preset:not([hidden]) .slot")].find(x => x.ariaLabel.split(":")[0] === ${JSON.stringify(name)})`,
    pick: name => ev(`${gear.slot(name)}.click()`),
    preset: number => click(`.choice[data-preset="${number}"]`),
    detail: () => ev(`[...document.querySelectorAll(".detail")].filter(x => x.checkVisibility()).map(x => x.querySelector("h3").textContent).join("|")`),
    chosen: () => ev(`[...document.querySelectorAll(".slot[aria-checked=true]")].filter(x => x.checkVisibility()).map(x => x.ariaLabel.split(":")[0]).join("|")`),
    rows: () => ev(`[...document.querySelectorAll(".comparison:not([hidden]) li")].map(x => [...x.children].map(y => y.textContent.trim()).join(",")).join("|")`),
    empty: () => ev(`[...document.querySelectorAll(".comparison > p")].filter(x => x.checkVisibility()).map(x => x.textContent).join("|")`),
    open: async i => { await click(`${card(i)} .pick`); await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); },
};
// 장비가 보인 뒤에 개요를 뒤에서 다시 그리는 요청이 하나 더 나간다.
await gear.open(1); await settled(); const posts = ours.length, nexonCalls = nexon.calls.length;
ok("처음에는 적용 중인 프리셋의 무기", await gear.detail() === "시험용 무기 1" && await gear.chosen() === "무기" && await text(".choice[aria-pressed=true]") === "프리셋 1 적용 중");
const summary = () => text(".detail:not([hidden]) header p.secondary:not(.stars, .expiry)"); ok("레벨, 복구 횟수, 가위 횟수", await summary() === "아대 · 110제 · 주문서 5회, 남은 횟수 1 · 복구 가능 2회 · 가위 3회 남음", await summary());
await gear.pick("반지1"); ok("특수 반지 레벨", await summary() === "반지 · 111제 · 주문서 0회, 남은 횟수 2 · 특수 반지 레벨 4", await summary()); await gear.pick("무기");
ok("칸에 이름이 뜸", await ev(`${gear.slot("모자")}.title`) === "모자: 시험용 모자 1");
ok("비교 세 줄", await gear.rows() === "1 적용 중,시험용 무기 1,★8,유니크,에디셔널 에픽|2,시험용 무기 2,★13,레어,에디셔널 레어|3,시험용 무기 3,★4,에픽,에디셔널 에픽" || await gear.rows());
const potentials = () => ev(`[...document.querySelectorAll(".preset:not([hidden]) .statistics section:last-child .total")].map(x => x.textContent.replace(/\\s+/g, " ").trim()).join("|")`); ok("잠재능력 합계", await potentials() === "LUK +115%|공격력 +157%|데미지 +34%", await potentials());
await loaded(); ok("숨은 프리셋의 그림은 아직 받지 않음", await ev(`[...document.querySelectorAll(".preset[hidden] img")].length > 40 && [...document.querySelectorAll(".preset[hidden] img")].every(x => !x.complete)`));
await gear.pick("모자"); ok("칸을 누르면 상세가 바뀜", await gear.detail() === "시험용 모자 1" && await gear.chosen() === "모자");
ok("기간은 한국 시각", await text(".detail:not([hidden]) .expiry") === "2030년 1월 2일 23:59까지", await text(".detail:not([hidden]) .expiry"));
await gear.preset(2); ok("잠재능력 합계도 프리셋마다", await potentials() === "LUK +90%(-25%)|공격력 +150%(-7%)|데미지 +44%(+10%)", await potentials()); ok("프리셋을 바꿔도 자리가 남음", await gear.detail() === "시험용 모자 2" && await gear.chosen() === "모자" && await text(".preset:not([hidden]) .difference") === "프리셋 1과 다른 자리 25곳을 점으로 표시했습니다." || await text(".preset:not([hidden]) .difference"));
ok("점 25", await ev(`document.querySelectorAll(".preset:not([hidden]) .differs").length`) === 25); await loaded(); await shot("equipment-preset2-1200");
await click("#tab-overview"); await click("#tab-equipment"); ok("다른 탭에 다녀와도 고른 것이 남음", await gear.detail() === "시험용 모자 2");
await gear.preset(1); await gear.pick("무기"); await ev(`${gear.slot("무기")}.focus()`);
const moves = []; for (const [key, code] of [["ArrowUp", 38], ["ArrowRight", 39], ["ArrowRight", 39], ["ArrowRight", 39], ["ArrowRight", 39], ["ArrowUp", 38], ["ArrowUp", 38], ["ArrowUp", 38], ["ArrowUp", 38], ["ArrowLeft", 37], ["ArrowLeft", 37]]) { await press(key, key, code); moves.push(await gear.chosen()); }
ok("화살표로 칸 옮기기", moves.join() === "펜던트,눈장식,귀고리,훈장,훈장,뱃지,엠블렘,엠블렘,엠블렘,모자,반지4", moves.join());
ok("초점도 따라감", await ev(`document.activeElement === ${gear.slot("반지4")} && document.querySelectorAll(".preset:not([hidden]) .slot[tabindex='0']").length === 1`)); await shot("equipment-focus-1200");
ok("고르는 동안 요청 없음", ours.length === posts && nexon.calls.length === nexonCalls);
const { nodes } = await cdp("Accessibility.getFullAXTree"); const radios = nodes.filter(node => node.role?.value === "radio" && !node.ignored).map(node => node.name.value);
ok("읽히는 이름에 자리와 장비", radios.length === 25 && radios.includes("반지4: 시험용 반지4 1") && radios.includes("무기: 시험용 무기 1"), radios.join());
ok("옵션 표가 표로 읽힘", nodes.some(node => node.role?.value === "columnheader" && node.name.value === "스타포스") && nodes.some(node => node.role?.value === "table" && !node.ignored));
await gear.preset(3); const drawnBefore = ours.length; await refresh(); await idle(); ok("새로 받아도 데스크톱처럼 고른 프리셋과 칸이 남음", ours.length > drawnBefore && await gear.detail() === "시험용 반지4 3" && await gear.chosen() === "반지4", `${ours.length - drawnBefore} ${await gear.detail()}`);
await click("#switcher"); await gear.open(3);
ok("만료, 별 30개, 소울", await ev(`(() => { const d = document.querySelector(".detail:not([hidden])"); return d.querySelector(".expiry").textContent === "기간 만료" && d.querySelectorAll(".stars > .star").length === 6 && d.querySelectorAll(".options tbody tr").length === 17 && d.querySelector(".soul h4").textContent.startsWith("아주 긴"); })()`));
const extras = () => ev(`(() => { const d = document.querySelector(".detail:not([hidden])"); return [...d.querySelectorAll("h4.grade"), d.querySelector(".exceptional")].map(x => x?.textContent).join("|"); })()`);
ok("봉인, 소울 잠재능력, 익셉셔널", /^잠재능력 유니크 · 봉인\|에디셔널 잠재능력 에픽\|소울 잠재능력 유니크 · 증폭 2단계\|익셉셔널 강화 1회: STR \+15.* 표에 익셉셔널 칸이 없어 총합이 나머지 칸의 합과 다를 수 있습니다\.$/.test(await extras()), await extras());
await gear.pick("모자"); ok("HTML 이름은 글자", await gear.detail() === HTML_NAME && await ev(`!document.querySelector("#panel-equipment b")`));
await gear.preset(2); ok("이름이 같아도 옵션이 다르면 다른 상세", await ev(`document.querySelector(".detail:not([hidden]) .options tbody tr").textContent`) === "STR+77" + "77" || await ev(`document.querySelector(".detail:not([hidden]) .options tbody tr").textContent`));
ok("달라진 자리만 점", await ev(`[...document.querySelectorAll(".preset:not([hidden]) .slot:has(.differs)")].map(x => x.ariaLabel.split(":")[0]).join()`) === "모자,장갑,망토,새로 생긴 자리"); ok("무엇이 다른지 적음", /^1 적용 중,[^|]*에픽\|2,[^|]*에픽다른 점: 추가옵션\|3,[^|]*에픽$/.test(await gear.rows()), await gear.rows());
await gear.pick("망토"); ok("빈 자리", await gear.empty() === "망토 자리가 비어 있습니다." && await gear.detail() === "" && (await gear.rows()).includes("2,비어 있음,,"));
await loaded(); await shot("equipment-empty-1200");
await gear.pick("새로 생긴 자리"); ok("모르는 자리도 나옴", await gear.detail() === "모르는 자리의 장비"); await gear.preset(3);
ok("칸이 없는 자리를 고른 채 프리셋을 바꿈", await gear.empty() === "새로 생긴 자리 자리가 비어 있습니다." && await gear.chosen() === "" && await ev(`${gear.slot("반지4")}.tabIndex === 0`)); ok("같은 프리셋", await text(".preset:not([hidden]) .difference") === "프리셋 1과 같습니다.");
await click("#switcher"); await gear.open(4); ok("적용 중인 프리셋을 모르면 1번부터", await text(".choice[aria-pressed=true]") === "프리셋 1" && await gear.detail() === "시험용 무기 1"); await gear.preset(2); ok("그때는 늘 같은 문구", await text(".preset:not([hidden]) .difference") === "지금 적용 중인 장비입니다."); await click("#switcher");
// 빈 프리셋도 골라 볼 수 있다. 새 값이 올 때만 적용 중인 것으로 돌아간다.
const shownPreset = () => text("#panel-equipment .choice[aria-pressed=true]");
nexon.answers = { "item-equipment 5": { body: JSON.stringify({ ...gearOf(5), item_equipment_preset_3: [] }) } }; await gear.open(5); await settled(); await gear.preset(3); await click("#tab-overview"); await click("#tab-equipment"); ok("빈 프리셋을 고른 채 다른 탭에 다녀와도 남음", await shownPreset() === "프리셋 3", await shownPreset());
await click("#switcher"); await gear.open(5); ok("고르기에 다녀와도 남음", await shownPreset() === "프리셋 3", await shownPreset()); await refresh(); await idle(); ok("새 값에서도 비었으면 적용 중인 것", await shownPreset() === "프리셋 1 적용 중", await shownPreset()); nexon.answers = {}; await click("#switcher");
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [608, 900], [360, 740], [320, 640]]) {
    await size(w, h); await gear.open(3); await gear.preset(1); await gear.pick("무기"); await loaded(); await sleep(400); await ev("scrollTo(0, 0)");
    if (w > 320) ok(`한계에 가까운 장비 ${w} 가로 스크롤 없음`, await noScroll());
    ok(`${w} 숫자가 줄바꿈되지 않음`, await ev(`[...document.querySelectorAll(".detail:not([hidden]) .options td")].every(x => x.offsetHeight < 24)`)); await shot(`equipment-max-${w}`, w < 700);
    if (w < 700) {
        const tiny = await smallTargets(); ok(`장비 ${w} 누르는 곳 32px`, tiny === "", tiny);
        const at = await ev(`(() => { scrollTo(0, 0); const r = ${gear.slot("모자")}.getBoundingClientRect(); return { x: r.left + 20, y: r.top + 20 }; })()`);
        for (const type of ["mousePressed", "mouseReleased"]) await cdp("Input.dispatchMouseEvent", { type, ...at, button: "left", clickCount: 1 });
        await sleep(700); ok(`${w} 누르면 이름이 보임`, await ev(`(() => { const r = document.querySelector(".detail:not([hidden]) header").getBoundingClientRect(); return r.top >= 0 && r.bottom <= document.querySelector("#panel-equipment .experience").getBoundingClientRect().top; })()`)); await shot(`equipment-tapped-${w}`);
    }
    await click("#switcher");
}
await size(1200, 800);

// 늦게 온 응답
nexon.delays["SECRET-OCID-0"] = 1200; nexon.calls.length = 0;
await click(`${card(0)} .pick`); await sleep(600); await click("#switcher"); await click(`${card(7)} .pick`);
ok("나중 것이 뜸", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험7"`)); await sleep(1500);
ok("늦은 응답이 덮지 않음", await text("#panel-overview h2") === "시험7");
nexon.calls.length = 0;
for (const i of [8, 9, 10, 11, 12, 13]) { await click("#switcher"); await click(`${card(i)} .pick`); await sleep(100); }
ok("마지막 것", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험13"`, 12000));
ok("초당 5건 이하", Math.max(...nexon.calls.map(call => nexon.calls.filter(other => other.at >= call.at && other.at < call.at + 1000).length)) <= 5);

// 받는 시간. 한동안 부르지 않았으면 처음 여는 데 드는 세 건을 띄우지 않고 부른다.
await sleep(1200); nexon.calls.length = 0; await visit(); await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`);
ok("목록, 기본 정보, 스탯을 띄우지 않고 부름", nexon.calls.map(call => call.name).sort().join() === "basic,list,stat" && nexon.calls[2].at - nexon.calls[1].at < 150, JSON.stringify(nexon.calls.map(({ at, name }) => [at - nexon.calls[0].at, name])));
ok("저장한 시각에 ocid 없음", await ev(`/^[\\[\\d,\\]]+$/.test(sessionStorage.sent) && Object.keys(sessionStorage).sort().join() === "api-key,looks,sent"`));

// 본 캐릭터를 남겨 두기
const go = async (i, name = characters[i].character_name) => { await click("#switcher"); await click('#worlds [data-world=""]'); await click(`${card(i)} .pick`); const isShown = await until(`[...document.querySelectorAll(".page:not([hidden]) h2")].some(x => x.checkVisibility() && x.textContent === "${name}")`); await settled(); return isShown; };
/** 모듈은 오래 두고 쓰므로 비우지 않으면 부르지 않는다. */
const hold = async file => { await cdp("Network.clearBrowserCache"); await cdp("Fetch.enable", { patterns: [{ urlPattern: `*/${file}` }] }); };
const block = async (file, answer = ["Fetch.failRequest", { errorReason: "ConnectionFailed" }]) => { answering = answer; await hold(file); };
const unblock = async () => { answering = undefined; await cdp("Fetch.disable"); };
const release = async () => { for (const requestId of held.splice(0)) await cdp("Fetch.continueRequest", { requestId }); await cdp("Fetch.disable"); };
const isHeld = async () => { while (!held.length) await sleep(40); };
const posted = () => ours.filter(request => request.method === "POST");
/** 넥슨과 우리 서버를 몇 번 불렀는지. */
const spent = async action => { const [calls, posts] = [nexon.calls.length, posted().length]; await action(); return `${nexon.calls.length - calls} ${posted().length - posts}`; };
const move = async (step, expected) => { cost = await spent(async () => { await ev(`history.${step}()`); await until(expected); await nextFrame(); }); return await ev(expected) === true && cost === "0 0"; };
const at = (page, name) => `${screen} === "character" && document.querySelector("#tab-${page}").ariaSelected === "true" && document.querySelector("#panel-${page} h2")?.checkVisibility() && document.querySelector("#panel-${page} h2").textContent === "${name}"`;
const placed = () => ev(`(() => { const banner = document.querySelector(".page:not([hidden]) .banner"); return banner.getAttribute("style") + banner.querySelector(".illustration").getAttribute("style"); })()`);
await go(15); await loaded(); await size(1200, 520); await ev(`document.querySelector("#panel-overview .scroll").scrollTop = 120`); await nextFrame();
await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); await gear.preset(2); await gear.pick("모자");
await ev(`document.querySelectorAll("#panel-equipment .scroll").forEach((x, i) => x.scrollTop = 60 + i)`); await nextFrame();
await go(16); await size(900, 520); let cost = await spent(async () => { await go(15); await nextFrame(); });
ok("돌아오면 아무것도 부르지 않고 보임", cost === "0 0", cost);
ok("보던 탭, 고른 장비, 스크롤", await ev(`document.querySelector("#tab-equipment").ariaSelected === "true" && [...document.querySelectorAll("#panel-equipment .scroll")].map(x => x.scrollTop).join() === "60,61"`) && await gear.detail() === "시험용 모자 2", await ev(`[...document.querySelectorAll("#panel-equipment .scroll")].map(x => x.scrollTop).join()`));
const returned = await placed(); await size(910, 520); await size(900, 520); await nextFrame(); ok("그사이 바뀐 폭에 배너를 맞춤", returned === await placed(), returned);
await click("#tab-overview"); ok("다른 탭의 스크롤도 남음", await ev(`document.querySelector("#panel-overview .scroll").scrollTop`) === 120); await size(1200, 800);
// 장비를 받고 뒤에서 다시 그리던 개요가 끝나기 전에 떠나면, 돌아왔을 때 다시 그린다.
await settled();
for (const i of [17, 18, 19, 20]) await go(i);
cost = await spent(() => go(15)); ok("마지막에 본 다섯 명은 남음", cost === "0 0", cost); cost = await spent(() => go(16)); ok("그보다 먼저 본 캐릭터는 다시 받음", cost === "3 2", cost); await go(20);
nexon.list = characters.filter((_, i) => i !== 16); await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); nexon.list = characters; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled && document.querySelector('#worlds [data-world=""] .count').textContent === "44"`);
cost = await spent(() => go(16)); ok("목록에서 사라졌던 캐릭터는 다시 받음", cost === "3 2", cost); cost = await spent(() => go(20)); ok("나머지는 남음", cost === "0 0", cost);
// 15번은 앞서 본 캐릭터, 20번은 보고 있던 캐릭터다.
for (const i of [15, 20]) Object.assign(characters[i], { character_name: `새이름${i}`, character_level: 299 });
await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`);
for (const i of [15, 20]) { cost = await spent(() => go(i, `새이름${i}`)); ok(`목록에서 달라진 ${i}번은 다시 받아 사이드바와 같음`, cost === "3 2" && await text("#switcher strong") === `새이름${i}` && await text("#panel-overview .experience strong") === "Lv. 299", cost); }
cost = await spent(() => go(16)); ok("달라지지 않은 캐릭터는 남음", cost === "0 0", cost);
for (const i of [15, 20]) Object.assign(characters[i], { character_name: `시험${i}`, character_level: 290 - i * 2 });
await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); await go(20);
nexon.list = characters.filter((_, i) => i !== 20); await click("#sync"); ok("보던 캐릭터가 사라지면 비우고 고르기로", await until(`${screen} === "picker" && !document.querySelector(".banner")`)); nexon.list = characters; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled && document.querySelector('#worlds [data-world=""] .count').textContent === "44"`);
nexon.delays["SECRET-OCID-21"] = 600; await click(`${card(21)} .pick`); await sleep(200); await go(22); cost = await spent(() => go(21)); ok("받다 만 캐릭터는 새로 받음", cost === "3 2" && await ev(`document.querySelector("#notice").hidden`), cost); delete nexon.delays["SECRET-OCID-21"];
await size(360, 740); await go(17); await ev("scrollTo(0, 200)"); await nextFrame(); await go(18); ok("새로 연 화면은 맨 위", await ev("scrollY") === 0); await go(17); ok("휴대폰에서도 보던 자리", await ev("scrollY") === 200, await ev("scrollY")); await size(1200, 800);
nexon.answers = { "item-equipment": { wait: 1000 } }; await click("#switcher"); await click('#worlds [data-world=""]'); await click(`${card(3)} .pick`); await until(at("overview", LONG_NAME)); await click("#panel-overview .help"); const diagnosedNow = () => text("#panel-overview .diagnostics"), WAITING = /자료:?\s*장비/, checkedEarly = await helpOpen() && WAITING.test(await diagnosedNow()); await settled(); nexon.answers = {};
ok("개요를 먼저 보이고, 늦게 온 장비로 점검과 배지만 채워 열어 둔 도움말이 닫히지 않음", checkedEarly && await helpOpen() && !WAITING.test(await diagnosedNow()) && await ev(`!document.querySelector("#tab-expiration .badge").hidden && document.querySelector("#panel-overview [data-summary]").dataset.summary.includes("스타포스")`), `${await diagnosedNow()} ${await helpOpen()} ${await ev(`document.querySelector("#tab-expiration .badge").outerHTML`)}`); await click("#panel-overview .help");
await click("#tab-scheduler"); await idle(); await go(17); ok("일정을 보다 옮기면 앞서 본 캐릭터도 일정", await ev(at("scheduler", "시험17")));
/** 누른 칸의 바로 아래나 위에 붙고 창 밖으로 나가지 않는다. */
const tipAt = n => ev(`(() => { const button = document.querySelectorAll("#panel-scheduler .tip")[${n}]; button.scrollIntoView({ block: "center" }); button.click(); const [a, b] = [button, document.querySelector("#scheduler-tip")].map(x => x.getBoundingClientRect()); return b.height > 0 && document.querySelector("#scheduler-tip").textContent === button.title && Math.min(Math.abs(b.top - a.bottom), Math.abs(a.top - b.bottom)) <= 6 && b.left >= 0 && b.right <= innerWidth && b.top >= 0 && b.bottom <= innerHeight; })()`);
for (const w of [1200, 360]) { await size(w, 800); ok(`보스 칸의 설명이 누른 칸에 붙음 ${w}`, await tipAt(0)); ok(`다른 칸을 누르면 그 칸으로 옮겨 감 ${w}`, await tipAt(1)); await shot(`scheduler-tip-${w}`); await press("Escape", "Escape", 27); } await size(1200, 800); await click("#tab-overview");
await forget(); await submit(KEY); await until(`${screen} === "character"`); await idle(); cost = await spent(() => go(17)); ok("키를 지우면 남기지 않음", cost === "3 2", cost);

// 캐릭터 그림. 앞 캐릭터의 그림이 늦게 와 섞이지 않게 다 받고 센다.
await until(`document.querySelector("#panel-overview .look").naturalWidth === 300`); nexon.looks.length = 0; await go(23); await until(`document.querySelector("#panel-overview .look").naturalWidth === 300`); await click("#switcher"); await loaded(); await sleep(200);
// 카드는 같은 주소를 그냥 부른다. 앞서 연 캐릭터의 카드도 그렇다. 가짜 서버는 오래 두라고 하지 않아 다시 올 수 있다.
ok("그림은 그냥 받은 뒤 CORS 로 받고, 카드도 보임", /^23,23 CORS(,23)?$/.test(nexon.looks.filter(look => look.startsWith("23")).join()) && await ev(`(() => { const look = document.querySelector('${card(23)} .look'); return !look.hidden && look.naturalWidth === 300; })()`), nexon.looks.join());
nexon.looks.length = 0; nexon.cdn.delete("24"); nexon.noImage = 24; await click(`${card(24)} .pick`); await until(`document.querySelector("#panel-overview h2")?.textContent === "시험24"`); await loaded(); await sleep(300); ok("빈 그림은 배너에 두지 않고 CORS 로 다시 부르지 않음", nexon.looks.join() === "24,24 A00.1" && await ev(`document.querySelector("#panel-overview .look").hidden`), nexon.looks.join()); await shot("no-image-1200");
await click("#switcher"); ok("카드는 직업 그림 그대로", await ev(`document.querySelector('${card(24)} .look').hidden && !document.querySelector('${card(24)} .job').hidden`)); nexon.noImage = undefined;
nexon.corsLook = false; await click(`${card(22)} .pick`); await loaded(); ok("CORS 로만 빈 그림이 와도 캐릭터가 섬", await until(`(() => { const look = document.querySelector("#panel-overview .look"); return look.naturalWidth === 300 && !look.hidden && !look.crossOrigin; })()`)); nexon.corsLook = true;
await click("#switcher"); ok("그때도 카드에 캐릭터 그림", await until(`(() => { const look = document.querySelector('${card(22)} .look'); return !look.hidden && look.naturalWidth === 300; })()`));
nexon.looks.length = 0; nexon.cdn.set("26", NO_IMAGE); await click('#worlds [data-world=""]'); await click(`${card(26)} .pick`); await until(`document.querySelector("#panel-overview h2")?.textContent === "시험26"`); ok("CDN 에 빈 그림이 남았으면 다음 프레임으로 받음", await until(`(() => { const look = document.querySelector("#panel-overview .look"); return look?.naturalWidth === 300 && !look.hidden; })()`) && nexon.looks.filter(look => look.startsWith("26")).join() === "26,26 A00.1,26 A00.1 CORS", nexon.looks.join()); await click("#switcher"); await click('#worlds [data-world="스카니아"]');

// 오래 떠나 있다 돌아오면 서버를 깨운다
await ev(`window.leaveFor = minutes => { const { now } = Date, turn = hidden => { Object.defineProperty(document, "hidden", { configurable: true, value: hidden }); document.dispatchEvent(new Event("visibilitychange")); }; turn(true); Date.now = () => now() + minutes * 60000; turn(false); Date.now = now; }`);
const woken = async minutes => { const posts = posted().length; await ev(`leaveFor(${minutes})`); await sleep(300); return posted().slice(posts).map(request => request.url.slice(BASE.length) + request.postData).join(); };
await settled(); ok("잠깐이면 부르지 않음", await woken(4) === ""); ok("오래면 빈 목록 한 번", await woken(6) === '/fragments/characters{"account_list":[]}'); ok("깨워도 화면 그대로", await ev(`${screen} === "picker" && document.querySelectorAll(".shown .card").length === 25`));

const LOADOUT = "ability,hyper-stat,set-effect";
// 심볼부터 일정까지의 탭. 부르는 수, 거르기, 일부만 실패했을 때, 저절로 다시 받는 일정을 본다.
const SKILLS = [..."6 5 hyperactive hyperpassive 4 3 2.5 2 1.5 1 0".split(" ").map(grade => `skill-${grade}`), "link-skill"].sort().join();
const open = async page => { await click(`#tab-${page}`); await idle(); };
const notice = () => ev(`document.querySelector("#notice").hidden ? "" : document.querySelector("#notice").textContent`);
/** 그동안 부른 넥슨 자료의 이름. 띄우지 않고 보낸 것은 닿는 차례가 바뀌기도 해 이름 순서로 늘어놓는다. 보내는 차례는 nexon.test.mjs 가 본다. */
const calledBy = async action => { const before = nexon.calls.length; await action(); return nexon.calls.slice(before).map(call => call.name).sort().join(); };
const show = async i => { nexon.answers = {}; await go(i); await click("#tab-overview"); await idle(); };
const refuse = (code, status = 400) => ({ status, body: JSON.stringify({ error: { name: code } }) });
const guide = () => ev(`[...document.querySelectorAll(".guide h2")].filter(x => x.checkVisibility()).map(x => x.textContent).join("|")`);
const drawnOverview = expected => until(`${JSON.stringify(expected)}.every(x => document.querySelector("#panel-overview").textContent.includes(x))`);
const badge = (tab = "#tab-expiration") => ev(`(() => { const tab = document.querySelector("${tab}"), badge = tab.querySelector(".badge"); return badge.hidden ? "" : badge.textContent + " " + tab.ariaLabel; })()`);
const BRIEF = "받은 지 15분이 안 돼 다시 부르지 않았습니다. 서버 값도 평균 15분마다 바뀝니다.";

await show(3);
const tabTexts = read => ev(`[...document.querySelectorAll(".bar [role=tab]")].map(x => ${read}).join()`), TABS = "개요,장비,스킬,세팅,성장,일정";
ok("탭의 차례와 이름", await tabTexts(`x.querySelector(".tab-name").textContent`) === TABS, await tabTexts(`x.querySelector(".tab-name").textContent`)); const choices = () => ev(`[...document.querySelectorAll("[data-views] [role=tab]")].filter(x => x.checkVisibility()).map(x => x.querySelector(".view-name").textContent + (x.ariaSelected === "true" ? "*" : "")).join()`), group = async page => { await ev(`document.querySelector("#tab-${page}").click()`); await idle(); return choices(); };
await open("overview"); ok("화면이 하나인 탭에는 고르는 줄이 없음", await choices() === "", await choices()); const inGear = await group("equipment"); await open("symbols"); await open("overview"); const inSymbols = await group("equipment"); ok("탭은 마지막에 본 화면을 엶", inGear === "장비*,심볼,만료" && inSymbols === "장비,심볼*,만료" && await ev(`!document.querySelector("#panel-symbols").hidden && document.querySelector("#tab-equipment").ariaSelected === "true" && document.querySelector("#tab-equipment").getAttribute("aria-controls") === "panel-symbols"`), `${inGear} ${inSymbols}`);
await ev(`document.querySelector("#tab-symbols").focus()`); await press("ArrowRight", "ArrowRight", 39); const arrowed = await ev("document.activeElement.id"); await press("ArrowRight", "ArrowRight", 39); ok("화살표는 고르는 줄 안에서만 돎", arrowed === "tab-expiration" && await ev("document.activeElement.id") === "view-equipment", arrowed); await open("equipment"); await show(1);
/** 탭과 새로고침이 한 줄에 있고 서로 겹치거나 창 밖으로 나가지 않는다. */
const tabsInRow = () => ev(`(() => { const boxes = [...document.querySelectorAll(".bar [role=tab], #refresh")].map(x => x.getBoundingClientRect()); return boxes.length === 7 && boxes.every((x, n) => x.top === boxes[0].top && x.left >= (boxes[n - 1]?.right ?? 0) - .01 && x.right <= innerWidth + .01); })()`);
for (const w of [1200, 1040, 768, 360, 352, 320]) { await size(w, 740); const tiny = await smallTargets(); ok(`탭 열이 한 줄에 들어감 ${w}`, await tabsInRow() && await noScroll() && (w > 700 || tiny === ""), tiny); await shot(`tabs-${w}`); }
for (const w of [440, 360, 320]) { await size(w, 740); ok(`휴대폰에서는 탭 이름이 그림 아래에 보임 ${w}`, await ev(`[...document.querySelectorAll(".bar [role=tab]")].every(tab => { const [name, picture, box] = [tab.querySelector(".tab-name"), tab.querySelector("img"), tab].map(x => x.getBoundingClientRect()); return name.width > 10 && name.top >= picture.bottom && name.bottom <= box.bottom && name.left >= box.left && name.right <= box.right; })`)); }
for (const w of [1200, 720, 560, 360]) { await size(w, 800); ok(`탭의 이름이 늘 보임 ${w}`, await ev(`[...document.querySelectorAll(".bar .tab-name")].every(x => x.checkVisibility() && x.getBoundingClientRect().width > 10)`)); } await size(1200, 800);
for (const [page, expected] of [["symbols", "symbol-equipment"], ["hexa", "hexamatrix,hexamatrix-stat"], ["loadout", LOADOUT], ["equipment", ""], ["expiration", "cashitem-equipment,pet-equipment"], ["scheduler", "scheduler"], ["skills", SKILLS]]) {
    const names = await calledBy(() => open(page)); ok(`${page} 는 제 것만 받음`, names === expected && await ev(`!document.querySelector("#panel-${page}").hidden`), names);
    await loaded(); await shot(`${page}-tab-1200`);
    if (page === "symbols") { const keys = Object.keys(JSON.parse(posted().findLast(request => request.url.endsWith("/symbols")).postData)).join(); ok("심볼에는 심볼만 보냄", keys === "basic,symbol-equipment", keys); }
}
ok("1150ms 에 다섯 건까지", nexon.calls.every((call, i) => !nexon.calls[i + 5] || nexon.calls[i + 5].at - call.at > 1000));
ok("다른 탭의 자료로 개요를 다시 그림", await drawnOverview(["성장 중인 심볼 3개", "HEXA 코어 1 / 9 만렙", "만료된 아이템", "남은 주간 보스 1마리", "윌 · 월간 보스 검은 마법사 남음 · 1 / 12 처치"]), await text("#panel-overview .diagnostics"));
ok("만료 배지가 장비 탭에도", /^\d+ 만료, 곧 만료 \d+건$/.test(await badge()) && await badge("#tab-equipment") === (await badge()).replace("만료,", "장비,"), `${await badge()} ${await badge("#tab-equipment")}`);
for (const w of [320, 360, 390, 430]) { await size(w, 740); const cut = await ev(`document.querySelector("#tab-equipment .badge").getBoundingClientRect().right - document.querySelector("#tab-equipment").getBoundingClientRect().right`); ok(`만료 배지가 잘리지 않음 ${w}`, cut <= 0, cut); } await size(1200, 800);
cost = await spent(async () => { for (const page of ["overview", "equipment", "skills", "symbols", "hexa", "loadout", "expiration", "scheduler"]) await open(page); }); ok("오가도 아무것도 부르지 않음", cost === "0 0", cost);
for (const page of ["overview", "equipment", "skills", "symbols", "hexa", "loadout", "expiration", "scheduler"]) {
    await open(page); cost = await spent(async () => { await click("#refresh"); await idle(); }); ok(`${page} 15분 안의 새로고침은 알리기만`, cost === "0 0" && await notice() === BRIEF, `${cost} ${await notice()}`);
}
ok("알림은 잠시 뒤 사라짐", await until(`document.querySelector("#notice").hidden`, 6000));
await open("overview"); const fetchedAt = await text("#panel-overview .fetched"), refreshTitle = () => ev(`document.querySelector("#refresh").title`); ok("새로고침의 툴팁에 조회 시각", await refreshTitle() === `최신 값 다시 받기\n${fetchedAt}`, await refreshTitle());
nexon.answers = { stat: { wait: 600 } }; await refresh(); ok("받는 동안에도 개요의 조회 시각은 그대로", await text("#panel-overview .fetched") === fetchedAt && await refreshTitle() === "최신 값 다시 받기\n불러오는 중", `${await text("#panel-overview .fetched")} ${await refreshTitle()}`); await idle(); nexon.answers = {};
await open("hexa"); let calledNames = await calledBy(async () => { await refresh(); await idle(); }); ok("15분 뒤에는 그 탭의 것을 다시 받음", calledNames === "hexamatrix,hexamatrix-stat", calledNames);

// 새로고침과 불러오기를 키보드로 누름. 받는 동안과 끝난 뒤에 초점이 그대로고, 받는 동안 또 눌러도 한 번만 부른다.
const enter = async () => { await press("Enter", "Enter", 13, "\r"); await sleep(50); }, isHolding = id => ev(`document.activeElement.id === "${id}" && document.activeElement.ariaDisabled === "true"`);
nexon.answers = { hexamatrix: { wait: 500 }, list: { wait: 500 } };
for (const [id, expected] of [["refresh", "hexamatrix,hexamatrix-stat"], ["sync", "list"]]) {
    await later(); await ev(`document.querySelector("#${id}").focus()`); let isKept; calledNames = await calledBy(async () => { await enter(); await enter(); isKept = await isHolding(id); if (id === "refresh") await shot("refresh-focus-1200"); await until(`!document.querySelector("#${id}").ariaDisabled`); await sleep(100); });
    ok(`#${id} 를 키보드로 눌러도 초점이 남음`, isKept === true && calledNames === expected && await ev(`document.activeElement.id`) === id, `${isKept} ${calledNames} ${await ev("document.activeElement.outerHTML.slice(0, 80)")}`);
}
nexon.answers = {};

// 보던 캐릭터에 머문 채 목록을 다시 불러옴
await show(21); characters[21].character_level = 299; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); await open("symbols");
ok("다른 탭을 열어도 목록의 새 레벨을 되돌리지 않음", await text(".switcher-subtitle") === "스카니아 · Lv.299" && await text(`${card(21)} .card-text .number`) === "Lv. 299", await text(".switcher-subtitle"));
cost = await spent(async () => { await go(21); await idle(); }); ok("보던 캐릭터도 목록에서 달라졌으면 다시 받음", cost === "3 2" && await text("#panel-overview .experience strong") === "Lv. 299" && await text(".switcher-subtitle") === "스카니아 · Lv.299", cost);
cost = await spent(() => go(21)); ok("같으면 그대로", cost === "0 0", cost);
characters[21].character_level = 250; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`);

// 심볼과 HEXA
await show(0); await open("symbols"); ok("빈 심볼", await guide() === "장착한 심볼이 없습니다", await guide()); await open("hexa"); ok("빈 HEXA", await guide() === "활성화된 HEXA 코어가 없습니다", await guide());
// 하루에 얻는 수는 적은 캐릭터에만 남고, 새로 받아도 초점과 함께 이어진다.
await show(40); await open("symbols"); const typeDaily = (kind, value) => ev(`(input => { input.focus(); input.value = ${JSON.stringify(value)}; input.dispatchEvent(new Event("input", { bubbles: true })); })(document.querySelector("[data-daily=${kind}]"))`), symbolDays = () => ev(`[...document.querySelectorAll("#panel-symbols .tile-left")].map(x => x.textContent).join("|")`);
ok("다 자란 구역에는 적는 칸이 없음", await ev(`[...document.querySelectorAll("[data-daily]")].map(x => x.dataset.daily).join()`) === "authentic" && await symbolDays() === "480개 남음|480개 남음|480개 남음", await symbolDays());
cost = await spent(() => typeDaily("authentic", "-2x0")); ok("적으면 며칠인지 나옴", cost === "0 0" && await symbolDays() === "480개 남음약 24일|480개 남음약 24일|480개 남음약 24일" && await ev(`document.querySelector("[data-daily]").value`) === "20", `${cost} ${await symbolDays()}`); await shot("symbols-daily-1200");
for (const w of [360, 320]) { await size(w, 740); const tiny = await smallTargets(); ok(`하루에 얻는 수가 폭에 들어감 ${w}`, await noScroll() && tiny === "", tiny); await shot(`symbols-daily-${w}`); } await size(1200, 800);
await refresh(); await idle(); ok("새로 받아도 적은 수와 초점이 남음", (await symbolDays()).startsWith("480개 남음약 24일") && await ev("document.activeElement.dataset.daily") === "authentic", await symbolDays());
await typeDaily("authentic", "0"); ok("0 이면 적지 않음", await symbolDays() === "480개 남음|480개 남음|480개 남음" && await ev(`document.querySelector("[data-daily]").nextElementSibling.checkVisibility()`), await symbolDays()); await typeDaily("authentic", "20");
await show(6); await open("symbols"); ok("다른 캐릭터에는 나오지 않음", await ev(`document.querySelector("[data-daily]").value`) === "" && await ev(`Object.values(JSON.parse(localStorage.getItem("symbols"))).map(x => x.authentic).join()`) === "20", await symbolDays());
await show(5); nexon.answers = { "symbol-equipment": refuse("OPENAPI00009") }; await open("symbols"); ok("심볼을 받지 못함", await guide() === "아직 불러온 심볼이 없습니다" && await notice() !== "", await guide()); await shot("symbols-failed-1200");
const CORES_LEFT = `document.querySelectorAll("#panel-hexa .tile").length`;
await show(6); await open("hexa"); const spentErda = await ev(`[...document.querySelectorAll("#panel-hexa .erda-amount")].map(x => x.textContent).join("|")`); ok("쓴 솔 에르다와 조각", /^[1-9][\d,]* \/ 1,794\|[1-9][\d,]* \/ 51,553$/.test(spentErda), spentErda);
for (const [i, title, answer, expected] of [
    [31, "준비되지 않음", refuse("OPENAPI00009"), "준비"], [32, "풀리지 않음", { body: '{"character_hexa_stat_core":1}' }, "해석하지 못"], [33, "객체가 아님", { body: "[]" }, "해석하지 못"],
    [34, "429", refuse("OPENAPI00007", 429), "호출량"], [35, "끊김", { status: 0 }, "네트워크"],
]) {
    await show(i); nexon.answers = { "hexamatrix-stat": answer }; await open("hexa");
    ok(`HEXA 스탯만 ${title}`, await ev(CORES_LEFT) === 9 && (await notice()).includes(expected), `${await ev(CORES_LEFT)} ${await notice()}`);
    nexon.answers = {}; await open("overview"); calledNames = await calledBy(() => open("hexa")); ok(`HEXA 스탯만 ${title}: 다시 열면 그것만`, calledNames === "hexamatrix-stat" && await ev(CORES_LEFT) === 11 && await notice() === "", calledNames);
}

// 세팅. 하나만 실패하면 나머지를 그리고 빠진 것의 이름을 적는다. 일정의 보스컷은 받아 둔 어빌리티를 함께 보내 한 줄 적는다.
await show(0); await open("loadout"); const loadoutTitles = () => ev(`[...document.querySelectorAll("#panel-loadout section:not(.union) h3")].map(x => x.textContent).join()`), says = text => ev(`document.querySelector("#panel-loadout").textContent.includes(${JSON.stringify(text)})`);
ok("빈 세팅", await guide() === "" && await loadoutTitles() === "" && await says("하이퍼스탯, 어빌리티, 세트 효과가 비어 있습니다") && await notice() === "", await guide());
for (const [i, title, answer, expected] of [
    [31, "준비되지 않음", refuse("OPENAPI00009"), "준비"], [32, "풀리지 않음", { body: "{}" }, "해석하지 못"], [33, "객체가 아님", { body: "[]" }, "해석하지 못"],
    [34, "429", refuse("OPENAPI00007", 429), "호출량"], [35, "끊김", { status: 0 }, "네트워크"],
]) {
    await show(i); nexon.answers = { "set-effect": answer }; await open("loadout");
    ok(`세트 효과만 ${title}`, await loadoutTitles() === "하이퍼스탯,어빌리티" && await says("받지 못한 자료: 세트 효과") && (await notice()).includes(expected), `${await loadoutTitles()} ${await notice()}`); if (i === 31) await shot("loadout-partly-1200");
    nexon.answers = {}; await open("overview"); calledNames = await calledBy(() => open("loadout")); ok(`세트 효과만 ${title}: 다시 열면 그것만`, calledNames === "set-effect" && await loadoutTitles() === "하이퍼스탯,어빌리티,세트 효과" && !await says("받지 못한") && await notice() === "", calledNames);
}
await show(36); nexon.answers = { "hyper-stat": refuse("OPENAPI00009") }; calledNames = await calledBy(() => open("loadout")); ok("앞의 것이 없어도 나머지를 마저 받음", calledNames === LOADOUT && await loadoutTitles() === "어빌리티,세트 효과" && await says("받지 못한 자료: 하이퍼스탯"), `${calledNames} ${await loadoutTitles()}`);
// 하이퍼스탯의 프리셋 카드를 누르면 그 상승량을 보이고, 새로 받아도 고른 것과 초점이 남는다.
await show(31); await open("loadout"); const hyperSays = () => ev(`[document.querySelector(".hyper [aria-pressed=true] strong").textContent, ...[...document.querySelectorAll(".hyper tr > :last-child")].slice(0, 3).map(x => x.textContent), [...document.querySelectorAll(".hyper thead th")].findIndex(x => x.matches(".active"))].join("|")`);
const H1 = "프리셋 1|프리셋 1 상승량|INT 15% 증가|크리티컬 데미지 27% 증가|1", hyperFirst = await hyperSays(); cost = await spent(async () => { await ev(`document.querySelector('[data-hyper="1"]').focus()`); await press("Enter", "Enter", 13, "\r"); }); ok("프리셋 카드를 누르면 그 상승량", cost === "0 0" && hyperFirst === "프리셋 2 적용 중|프리셋 2 상승량|INT 24% 증가||2" && await hyperSays() === H1, `${cost} ${hyperFirst} ${await hyperSays()}`); await shot("loadout-preset1-1200");
await refresh(); await idle(); ok("새로 받아도 고른 카드와 초점이 남음", await hyperSays() === H1 && await ev("document.activeElement.dataset.hyper") === "1", await hyperSays());
for (const w of [360, 320]) { await size(w, 740); const tiny = await smallTargets(); ok(`하이퍼스탯이 폭에 들어감 ${w}`, await noScroll() && tiny === "", tiny); await shot(`loadout-preset1-${w}`); } await size(1200, 800);
await show(37); nexon.answers = { "*": refuse("OPENAPI00009") }; await open("loadout"); ok("세팅을 하나도 받지 못함", await guide() === "아직 불러온 세팅이 없습니다" && (await notice()).includes("준비"), await guide());
nexon.answers = { "hyper-stat": { wait: 600 } }; await click("#tab-overview"); await click("#tab-loadout"); await sleep(100); ok("세팅을 받는 동안의 안내", await guide() === "세팅을 불러오는 중", await guide()); await idle(); nexon.answers = {};
nexon.answers = { ability: { body: "{}" } }; calledNames = await calledBy(async () => { await refresh(); await idle(); }); ok("새로 받은 것이 풀리지 않으면 앞의 것을 둠", calledNames === LOADOUT && await loadoutTitles() === "하이퍼스탯,어빌리티,세트 효과" && (await notice()).includes("해석하지 못"), `${calledNames} ${await notice()}`); nexon.answers = {};
const TWO = "크리티컬 확률 5% 증가\n방어율 무시 36% 증가", TWO_STAGES = [2, 3].map(set_count => ({ set_count, set_option: TWO })), twoLines = `[...document.querySelectorAll(".hyper td:last-child, .ability-lines li, .set-stages li > :last-child, .set-next > :last-child")].filter(x => x.textContent.trim())`;
await show(42); nexon.answers = { "hyper-stat": { body: JSON.stringify({ use_preset_no: "1", hyper_stat_preset_1: [{ stat_type: "크리티컬 확률", stat_level: 5, stat_increase: TWO }], hyper_stat_preset_2: [], hyper_stat_preset_3: [] }) }, "ability": { body: JSON.stringify({ preset_no: 1, ability_info: [{ ability_value: TWO }], ability_preset_1: null, ability_preset_2: null, ability_preset_3: null }) }, "set-effect": { body: JSON.stringify({ set_effect: [{ set_name: "시험 세트", total_set_count: 2, set_effect_info: TWO_STAGES.slice(0, 1), set_option_full: TWO_STAGES }] }) } };
await open("loadout"); nexon.answers = {}; ok("온 줄바꿈대로 줄을 바꿈", await ev(`${twoLines}.map(x => x.innerText).join("|")`) === Array(4).fill(TWO).join("|"), await ev(`${twoLines}.map(x => x.innerText).join("|")`));
await size(320, 640); const splitWords = await ev(`${twoLines}.flatMap(x => { const node = x.firstChild, tops = [...node.data].map((_, n) => { const range = document.createRange(); range.setStart(node, n); range.setEnd(node, n + 1); return range.getBoundingClientRect().top; }); return [...node.data].filter((_, n) => n > 0 && /\\S{2}/.test(node.data.slice(n - 1, n + 1)) && Math.abs(tops[n] - tops[n - 1]) > 4); }).join()`); ok("좁아도 낱말 가운데에서 줄을 바꾸지 않음", splitWords === "", splitWords); await size(1200, 800);
const HUNTING = "어빌리티에 메소 획득량과 아이템 드롭률이 있어 사냥 세팅일 수 있습니다", cutNotes = () => text("#panel-scheduler .cut-notes"), sentToScheduler = () => posted().findLast(request => request.url.endsWith("/scheduler")).postData;
await show(41); calledNames = await calledBy(() => open("scheduler")); ok("어빌리티를 받지 않았으면 적지도 부르지도 않음", calledNames === "scheduler" && !(await cutNotes()).includes("사냥 세팅") && !sentToScheduler().includes('"ability"'), calledNames);
// 얼굴 그림이 오기 전에는 그 자리에 이름의 첫 글자가 있어, 빼고 읽는다.
const bossText = () => ev(`(() => { const list = document.querySelector("#panel-scheduler .bosses .entries").cloneNode(true); for (const face of list.querySelectorAll("[data-boss]")) face.remove(); return list.textContent.trim(); })()`);
const verdicts = await bossText(); await open("loadout"); await settled(); cost = await spent(() => open("scheduler")); ok("세팅을 본 뒤에는 넥슨을 부르지 않고 보스컷에 한 줄", cost === "0 1" && (await cutNotes()).includes(HUNTING), `${cost} ${await cutNotes()}`);
ok("판정은 그대로", verdicts !== "" && await bossText() === verdicts); ok("일정에는 어빌리티와 장비와 켠 물약만 더 보냄", Object.keys(JSON.parse(sentToScheduler())).sort().join() === "ability,basic,item-equipment,potions,scheduler,stat,stat-fetched-at" && !/OCID|fake-key/.test(sentToScheduler()), Object.keys(JSON.parse(sentToScheduler())).join());
await click("[data-show=bosses]"); await nextFrame(); await shot("scheduler-hunting-1200"); await open("overview"); ok("개요의 다음 목표 보스에도 사냥 세팅", (await text("#panel-overview .next-boss")).includes(HUNTING), await text("#panel-overview .next-boss")); cost = await spent(() => open("scheduler")); ok("다시 열면 그대로", cost === "0 0", cost);
const potionTotal = () => text("#panel-scheduler .potion-total"), isFolded = () => ev(`document.querySelector("#potion-picker").hidden`), cheapTotal = await potionTotal();
ok("물약은 접혀 있고 처음은 흙도핑", await isFolded() && cheapTotal.includes("%"), cheapTotal); await click("[data-fold]"); await nextFrame(); await shot("scheduler-potions-1200");
cost = await spent(async () => { await click("#panel-scheduler [data-pick=none]"); await until(`document.querySelector(".potion-total").textContent !== ${JSON.stringify(cheapTotal)}`); }); const noTotal = await potionTotal(); ok("물약을 꺼도 넥슨은 부르지 않고 합계가 바뀜", cost === "0 1" && noTotal !== cheapTotal && await ev("localStorage.potions") === "[]", `${cost} ${noTotal}`);
await refresh(); await idle(); ok("새로 받아도 펼친 채이고 켠 것이 남음", !await isFolded() && await potionTotal() === noTotal && await ev(`document.querySelectorAll("#panel-scheduler [data-potion]:checked").length`) === 0, await potionTotal());
await click("#panel-scheduler [data-pick=cheap]"); ok("흙도핑으로 돌아옴", await until(`document.querySelector(".potion-total").textContent === ${JSON.stringify(cheapTotal)}`), await potionTotal());
const potionNote = () => text("#panel-scheduler .potion-note"); ok("개요에서 받은 장비에서 공격력%를 읽음", (await potionNote()).includes("장비에서 읽은 공격력%") && !(await potionNote()).includes("장비 탭을 열면"), await potionNote());
await click("#panel-scheduler [data-potion=blue-star]"); ok("일정에서도 꺼진 물약을 알리고 방무는 보스마다 다름", await text("#panel-scheduler .potion-notice") === "함께 먹을 수 없어 꺼졌습니다: 반짝이는 빨간별" && (await text("#panel-scheduler .potion:has([data-potion=blue-star])")).endsWith("보스마다 다름"), await text("#panel-scheduler .potion-notice"));
/** 배율을 적은 칸마다 "배율"과 "물약 뒤"의 숫자. */
const bossRates = () => ev(`[...document.querySelectorAll("#panel-scheduler .cuts")].map(x => [...x.children].filter(y => ["배율", "물약 뒤"].includes(y.children[0].textContent)).map(y => parseFloat(y.children[1].textContent)).join("<")).join()`);
const hasPotionRate = isOn => until(`[...document.querySelectorAll("#panel-scheduler .cuts")].every(x => x.textContent.includes("물약 뒤") === ${isOn})`);
ok("방무 물약을 켜면 배율 아래에 물약 뒤의 더 큰 배율", await hasPotionRate(true) && (await bossRates()).split(",").every(x => { const [bare, doped] = x.split("<").map(Number); return bare < doped; }), await bossRates()); await shot("scheduler-potion-rate-1200", true);
await click("#panel-scheduler [data-pick=cheap]"); ok("방무 없는 물약만 켜면 배율은 한 줄", await hasPotionRate(false) && /^[\d.]+(,[\d.]+)*$/.test(await bossRates()), await bossRates());
// 다른 창에서 켠 물약을 따라가고, 셈하지 못해도 거기서 고른 것은 지우지 않는다.
const pickElsewhere = (...ids) => ev(`(() => { const other = window.open("/notices"); other.localStorage.setItem("potions", ${JSON.stringify(JSON.stringify(ids))}); other.close(); })()`), pickedHere = () => ev(`[...document.querySelectorAll("#panel-scheduler [data-potion]:checked")].map(x => x.dataset.potion).join()`);
const totalIs = condition => until(`(total => ${condition})(document.querySelector("#panel-scheduler .potion-total").textContent)`), CUT = `total.startsWith("서버에 연결하지 못했습니다.")`, CHEAP = `total === ${JSON.stringify(cheapTotal)}`; await totalIs(CHEAP);
await pickElsewhere("seiram", "boss-killer"); ok("다른 창에서 켠 물약을 일정도 따라감", await totalIs(`!(${CHEAP})`) && await pickedHere() === "seiram,boss-killer", await pickedHere());
await block("fragments/scheduler"); await pickElsewhere("seiram", "penetration"); ok("셈하지 못해도 다른 창에서 켠 물약이 남음", await totalIs(CUT) && await pickedHere() === "seiram,penetration" && await ev("localStorage.potions") === '["seiram","penetration"]', `${await pickedHere()} ${await ev("localStorage.potions")}`);
const askedBefore = answered.length; await click("#panel-scheduler [data-potion=extreme]"); for (let i = 0; i < 100 && answered.length === askedBefore; i++) await sleep(50); await sleep(200); ok("누른 것까지 셈하지 못해도 다른 창에서 켠 물약으로 되돌림", answered.length > askedBefore && await pickedHere() === "seiram,penetration" && await ev("localStorage.potions") === '["seiram","penetration"]', `${await pickedHere()} ${await ev("localStorage.potions")}`);
await unblock(); await click("#panel-scheduler [data-potion=extreme]"); ok("그 뒤에 누르면 거기에 더함", await totalIs(`/%/.test(total)`) && await pickedHere() === "seiram,extreme,penetration", await pickedHere());
await block("fragments/scheduler"); await click("#panel-scheduler [data-pick=none]"); ok("누른 것을 셈하지 못하면 되돌림", await totalIs(CUT) && await pickedHere() === "seiram,extreme,penetration" && await ev("JSON.parse(localStorage.potions).length") === 3, await pickedHere()); await unblock(); await click("#panel-scheduler [data-pick=cheap]"); await totalIs(CHEAP);
// 장비를 받으면 개요도 뒤에서 다시 그린다. 그 요청까지 나간 뒤에 센다.
await open("equipment"); await settled(); cost = await spent(() => open("scheduler")); ok("장비를 본 뒤에도 다시 부르거나 그리지 않음", cost === "0 0" && (await potionNote()).includes("장비에서 읽은 공격력%") && !(await potionNote()).includes("장비 탭을 열면") && "item-equipment" in JSON.parse(sentToScheduler()), `${cost} ${await potionNote()}`);
await ev(`localStorage.potions = '["guild","boss-killer","vip","penetration"]'`); await refresh(); await idle(); ok("앞 배포에서 저장한 물약은 함께 쓸 수 있는 것만 켜져 있음", await ev(`[...document.querySelectorAll("#panel-scheduler [data-potion]:checked")].map(x => x.dataset.potion).join()`) === "vip,penetration" && /%/.test(await potionTotal()), await potionTotal()); await click("[data-fold]"); await ev(`localStorage.removeItem("potions")`);
await ev(`document.querySelector("#tab-skills").focus()`); await press("ArrowRight", "ArrowRight", 39); cost = await spent(async () => { await press("Enter", "Enter", 13, "\r"); await idle(); }); ok("스킬의 오른쪽이 세팅", cost === "0 0" && await ev(`document.activeElement.id === "tab-loadout" && !document.querySelector("#panel-loadout").hidden`), cost);
await press("ArrowRight", "ArrowRight", 39); ok("세팅의 오른쪽이 성장", await ev(`document.activeElement.id === "tab-growth"`)); await later(); await open("loadout"); calledNames = await calledBy(async () => { await refresh(); await idle(); }); ok("세팅의 새로고침은 셋", calledNames === LOADOUT, calledNames); await ev(`document.querySelector("#panel-loadout .scroll").scrollTop = 9999`); await shot("loadout-1200-down");

// 유니온. 버튼을 눌러야만 받고, 받은 것은 이 창에 남아 다시 열 때 먼저 보인다.
const UNION = "union,union-artifact,union-champion,union-raider", LEVEL = "레벨 8,512 · 시험 그랜드 마스터 유니온 3", PARTS = "유니온 스탯,공격대원 효과,아티팩트 효과,챔피언 휘장 효과 합계";
const unionParts = () => ev(`[...document.querySelectorAll("#panel-loadout .union h4")].map(x => x.textContent).join()`), unionButton = () => ev(`(x => x.textContent + (x.ariaDisabled ? " 꺼짐" : ""))(document.querySelector("#fetch-union"))`), pressUnion = async () => { await click("#fetch-union"); await idle(); };
const loadoutTime = () => text("#panel-loadout .banner .fetched"), READY = "유니온 받기 · 호출 4건", BUSY = "유니온을 불러오는 중 꺼짐";
await show(28); await open("loadout"); await later(); calledNames = await calledBy(async () => { await click("#refresh"); await idle(); }); ok("열거나 새로고침해도 유니온은 부르지 않음", calledNames === LOADOUT && await says("저절로 부르지 않습니다") && await unionParts() === "" && await unionButton() === READY, `${calledNames} ${await unionButton()}`);
await settled(); const diagnosed = await text("#panel-overview .diagnostics"), loadoutFetched = await loadoutTime(); await later(1);
nexon.answers = { "union-champion": { wait: 600 } }; await ev(`document.querySelector("#panel-loadout .scroll").scrollTop = 9999; document.querySelector("#fetch-union").focus()`); let unionBusy;
const unionAt = await ev(`document.querySelector("#panel-loadout .scroll").scrollTop`); calledNames = await calledBy(async () => { await enter(); await enter(); unionBusy = `${await isHolding("fetch-union")} ${await unionButton()} ${await guide()}`; await idle(); });
ok("버튼을 누르면 넷을 한 번만 받음", calledNames === UNION && unionBusy === `true ${BUSY} ` && await unionButton() === READY && await notice() === "", `${calledNames} ${unionBusy} ${await notice()}`);
ok("받은 뒤에도 초점과 보던 자리가 남음", await ev(`document.activeElement.id === "fetch-union" && document.querySelector("#panel-loadout .scroll").scrollTop === ${unionAt}`), await ev(`document.activeElement.id + document.querySelector("#panel-loadout .scroll").scrollTop`));
ok("레벨과 네 부분", await unionParts() === PARTS && await says(LEVEL) && await says("아티팩트 AP 3 남음") && await says("비어 온 프리셋: 6번, 7번, 8번, 9번, 10번") && !await says("받지 못한") && !await says("전에 받은"), await unionParts());
ok("적용 중인 프리셋에만 테두리", await ev(`[...document.querySelectorAll(".union .loadout-card")].map(x => x.querySelector("h5").textContent + (getComputedStyle(x).boxShadow === "none" ? "" : "*")).join()`) === "프리셋 1,프리셋 2 적용 중*,프리셋 3,프리셋 4,프리셋 5,프리셋 1 적용 중*,프리셋 2");
const sentUnion = posted().findLast(request => request.url.endsWith("/loadout")).postData; ok("쓰지 않는 것과 이름을 보내지 않음", Object.keys(JSON.parse(sentUnion)).sort().join() === `ability,basic,hyper-stat,set-effect,union,union-artifact,union-champion,union-fetched-at,union-raider` && !/SECRET|OCID|fake-key|union_block|champion_name|crystal/.test(sentUnion), Object.keys(JSON.parse(sentUnion)).join());
await settled(); ok("개요의 점검과 세팅의 조회 시각은 그대로", await text("#panel-overview .diagnostics") === diagnosed && await loadoutTime() === loadoutFetched, `${await loadoutTime()} ${loadoutFetched}`);
nexon.answers = {}; cost = await spent(pressUnion); ok("15분 안에 다시 누르면 알리기만", cost === "0 0" && await notice() === BRIEF && await unionParts() === PARTS, `${cost} ${await notice()}`);
await later(); calledNames = await calledBy(async () => { await click("#refresh"); await idle(); }); ok("받은 뒤의 새로고침도 셋", calledNames === LOADOUT && await unionParts() === PARTS, calledNames);
nexon.answers = { "union-champion": { wait: 600 } }; await click("#fetch-union"); await sleep(100); await ev(`document.querySelector("#panel-loadout .scroll").focus()`); await idle(); ok("받는 동안 읽던 곳으로 옮긴 초점이 남음", await ev(`document.activeElement === document.querySelector("#panel-loadout .scroll")`), await ev("document.activeElement.outerHTML.slice(0, 80)")); await later();
nexon.answers = { "union-artifact": refuse("OPENAPI00009") }; calledNames = await calledBy(pressUnion); ok("하나를 받지 못하면 앞의 것을 두고 언제 것인지 적음", calledNames === UNION && await unionParts() === PARTS && await says("전에 받은 자료: 유니온 아티팩트(") && (await notice()).includes("준비"), `${calledNames} ${await notice()}`); nexon.answers = {};
for (const [name, answer, expected, missing] of [
    ["union-raider", refuse("OPENAPI00009"), "준비", "유니온 공격대"], ["union-raider", { body: "{}" }, "해석하지 못", "유니온 공격대"], ["union-champion", { body: `{"champion_badge_total_info":3}` }, "해석하지 못", "유니온 챔피언"],
    ["union-champion", { status: 0 }, "네트워크", "유니온 챔피언"], ["union-champion", refuse("OPENAPI00007", 429), "호출량", "유니온 챔피언"],
    // 줄이 너무 많아 서버가 그리지 않는 공격대.
    ["union-raider", { body: JSON.stringify({ union_state_stat: [], union_raider_stat: [], union_state_stat_preset: Array.from({ length: 10 }, (_, n) => ({ preset_no: n + 1, union_state_stat: Array.from({ length: 21 }, (_, x) => `효과${n}가${x}`) })) }) }, "해석하지 못", "유니온 공격대"],
]) {
    // 키를 지우지 않고 유니온을 잊게 하려고 새로 연다.
    await visit(); await until(at("overview", "시험30")); await idle(); await open("loadout"); nexon.answers = { [name]: answer }; await pressUnion(); const got = await unionParts();
    ok(`${missing}만 ${expected}`, await says(LEVEL) && await says(`받지 못한 자료: ${missing}`) && got === PARTS.split(",").filter(part => missing === "유니온 공격대" ? !/스탯|공격대원/.test(part) : !/휘장/.test(part)).join() && (await notice()).includes(expected), `${got} ${await notice()}`);
    nexon.answers = {}; calledNames = await calledBy(pressUnion); ok(`${missing}만 ${expected}: 다시 누르면 그것만`, calledNames === name && await unionParts() === PARTS && await notice() === "", `${calledNames} ${await notice()}`);
}
await show(0); await open("loadout"); await pressUnion(); ok("비어 와도 없다고 하지 않음", await says("하이퍼스탯, 어빌리티, 세트 효과가 비어 있습니다") && await says("응답에 유니온 레벨과 등급이 없습니다") && await says("응답에 유니온 스탯이 없습니다") && await says("남은 아티팩트 AP는 응답에 없습니다") && await says("응답에 챔피언 휘장 효과가 없습니다") && await notice() === "", await notice()); await loaded(); await shot("union-empty-1200");
// 받는 도중 다른 탭과 다른 캐릭터에 다녀온다.
await show(43); await open("loadout"); nexon.answers = { "union-raider": { wait: 600 } }; calledNames = await calledBy(async () => { await click("#fetch-union"); await sleep(100); await click("#tab-symbols"); await settled(); }); ok("받다가 다른 탭을 열어도 마저 받음", calledNames === [...UNION.split(","), "symbol-equipment"].sort().join() && await notice() === "", calledNames);
cost = await spent(() => open("loadout")); ok("돌아오면 받은 것이 보임", cost === "0 0" && await unionParts() === PARTS && await unionButton() === READY, `${cost} ${await unionButton()}`);
await show(44); await open("loadout"); nexon.answers = { "union-raider": { wait: 600 } }; await click("#fetch-union"); await sleep(100); await go(43); await sleep(800); nexon.answers = {}; await open("loadout"); ok("받다가 옮겨 가면 앞의 캐릭터 것이 붙지 않음", await unionParts() === PARTS && await notice() === "");
calledNames = await calledBy(async () => { await go(44); await idle(); }); ok("돌아오면 저절로 이어 받지 않고 다시 누를 수 있음", calledNames === "" && await unionParts() === "" && await unionButton() === READY, `${calledNames} ${await unionButton()}`); calledNames = await calledBy(pressUnion); ok("다시 누르면 넷", calledNames === UNION && await unionParts() === PARTS, calledNames);
for (const i of [31, 32, 33, 34, 35]) await show(i); await go(44); calledNames = await calledBy(() => open("loadout")); ok("여러 캐릭터를 본 뒤에도 받아 둔 유니온이 먼저 보임", calledNames === LOADOUT && await unionParts() === PARTS, `${calledNames} ${await unionParts()}`);
await later(); for (const i of [31, 32, 33, 34, 35]) await go(i); nexon.answers = { "*": refuse("OPENAPI00009") }; await go(44); await open("loadout"); ok("세팅 셋을 받지 못해도 유니온은 보임", await unionParts() === PARTS && await says("아직 불러온 세팅이 없습니다") && (await notice()).includes("준비"), `${await unionParts()} ${await notice()}`); nexon.answers = {};
// 길고 많은 자료(열 벌)와 보통 자료를 폭마다.
const clipped = () => ev(`[...document.querySelectorAll("#panel-loadout .union, #panel-loadout .union *")].filter(x => x.checkVisibility() && (x.scrollWidth > x.clientWidth + 1 && x.clientWidth > 0 || x.getBoundingClientRect().right > document.querySelector("#panel-loadout .sections").getBoundingClientRect().right + 1)).map(x => x.className + x.textContent.slice(0, 20)).join("|")`);
for (const [i, kind] of [[28, ""], [3, "-long"]]) {
    await show(i); await open("loadout"); await pressUnion();
    for (const [w, h] of [[1200, 800], [768, 1024], [360, 740], [320, 640]]) {
        await size(w, h); const cut = await clipped(), tiny = w < 700 ? await smallTargets() : ""; ok(`유니온${kind} ${w} 잘리지 않음`, await noScroll() && cut === "" && tiny === "", `${cut} ${tiny}`);
        await size(w, 4600); await ev(`document.querySelector(".union").scrollIntoView()`); await loaded(); await shot(`union${kind}-${w}`);
    }
    await size(1200, 800);
}

// 개요의 점검에서 빠진 자료. 없는 것만 받고, 받은 것은 그 탭이 다시 부르지 않는다.
await visit(); await until(at("overview", "시험30")); await idle(); await show(43);
const REST = "cashitem-equipment,hexamatrix,pet-equipment,scheduler,symbol-equipment", restButton = () => ev(`(x => x?.checkVisibility() ? x.textContent + (x.ariaDisabled ? " 꺼짐" : "") : "")(document.querySelector("#fetch-rest"))`), pressRest = async () => { await click("#fetch-rest"); await idle(); };
ok("빠진 자료를 받는 버튼에 호출 수", await restButton() === "나머지 받기 · 호출 5건", await restButton());
for (const w of [1200, 360, 320]) { await size(w, w > 700 ? 800 : 740); ok(`나머지 받기 ${w}`, await noScroll() && (w > 700 || await smallTargets("#panel-overview") === ""), await smallTargets("#panel-overview")); await ev(`document.querySelector("#fetch-rest").scrollIntoView({ block: "center" })`); await shot(`fetch-rest-${w}`); } await size(1200, 800);
nexon.answers = { scheduler: { wait: 600 } }; await ev(`document.querySelector("#fetch-rest").focus()`); let restBusy;
calledNames = await calledBy(async () => { await enter(); await enter(); restBusy = `${await isHolding("fetch-rest")} ${await restButton()}`; await idle(); });
ok("누르면 없는 것만 한 번씩 받음", calledNames === REST && restBusy === "true 불러오는 중 꺼짐" && await restButton() === "" && !(await text("#panel-overview .diagnostics")).includes("받지 않은") && await notice() === "", `${calledNames} ${restBusy} ${await text("#panel-overview .diagnostics")} ${await notice()}`);
ok("다 받아 버튼이 없어지면 초점은 탭으로", await ev(`document.activeElement.id === "tab-overview"`), await ev("document.activeElement.outerHTML.slice(0, 80)")); nexon.answers = {};
calledNames = await calledBy(async () => { for (const page of ["equipment", "symbols", "expiration", "scheduler"]) { await open(page); await settled(); } }); ok("받은 것은 각 탭이 다시 부르지 않음", calledNames === "", calledNames); calledNames = await calledBy(() => open("hexa")); ok("HEXA 스탯은 점검에 쓰지 않아 HEXA 탭에서 받음", calledNames === "hexamatrix-stat", calledNames);
await show(44); nexon.answers = { "pet-equipment": refuse("OPENAPI00009"), "symbol-equipment": { body: "<html>" } }; await ev(`document.querySelector("#fetch-rest").focus()`); calledNames = await calledBy(async () => { await enter(); await idle(); }); nexon.answers = {};
ok("받지 못한 것이 있어도 나머지를 받고 이름과 까닭을 적음", calledNames === REST && await notice() === "받지 못한 자료가 있습니다. 펫: 데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요. 심볼: 응답을 해석하지 못했습니다." && await restButton() === "나머지 받기 · 호출 2건" && await ev(`document.activeElement.id === "fetch-rest"`), `${calledNames} ${await notice()} ${await restButton()}`); await shot("fetch-rest-failed-1200");
calledNames = await calledBy(pressRest); ok("다시 누르면 받지 못한 것만", calledNames === "pet-equipment,symbol-equipment" && await restButton() === "" && await notice() === "", `${calledNames} ${await notice()}`);
for (const [i, code, expected] of [[42, "OPENAPI00010", "점검"], [41, "OPENAPI00007", "호출량"]]) {
    await show(i); nexon.answers = { "*": refuse(code) }; const before = nexon.calls.length; await pressRest(); nexon.answers = {};
    ok(`${expected}이면 거기서 멈춤`, nexon.calls.length - before <= 3 && /^받지 못한 자료: 펫, 캐시, 심볼, HEXA, 오늘 일정\. 넥슨/.test(await notice()) && (await notice()).includes(expected) && await restButton() === "나머지 받기 · 호출 5건", `${nexon.calls.length - before} ${await notice()} ${await restButton()}`);
}
nexon.answers = { "symbol-equipment": { wait: 600 } }; calledNames = await calledBy(async () => { await click("#fetch-rest"); await sleep(100); await click("#tab-symbols"); await settled(); }); ok("받는 동안 다른 탭을 열어도 두 번 부르지 않음", calledNames === REST && await notice() === "", `${calledNames} ${await notice()}`); await open("overview"); ok("돌아오면 다 받아 둠", await restButton() === "", await restButton());
await show(42); nexon.answers = { "symbol-equipment": { wait: 600 } }; await click("#fetch-rest"); await sleep(100); await go(43); await sleep(800); nexon.answers = {}; ok("받다가 옮겨 가면 그 캐릭터에 섞이지 않음", await notice() === "" && await restButton() === "", `${await notice()} ${await restButton()}`);
await show(42); ok("돌아와 남은 것을 다시 받을 수 있음", (await restButton()).startsWith("나머지 받기 · 호출 ") && !(await restButton()).includes("꺼짐"), await restButton()); await pressRest(); ok("이어서 다 받음", await restButton() === "" && await notice() === "", `${await restButton()} ${await notice()}`);
await show(40); nexon.answers = { "symbol-equipment": { body: '{"symbol":1}' } }; calledNames = await calledBy(pressRest); nexon.answers = {}; ok("풀지 못한 것도 받지 못했다고 함", calledNames === REST && await notice() === "받지 못한 자료: 심볼. 응답을 해석하지 못했습니다." && await restButton() === "나머지 받기 · 호출 1건", `${calledNames} ${await notice()} ${await restButton()}`);
calledNames = await calledBy(pressRest); ok("풀지 못한 것도 다시 누르면 부름", calledNames === "symbol-equipment" && await restButton() === "" && await notice() === "", `${calledNames} ${await notice()}`);
await show(36); nexon.answers = { "pet-equipment": refuse("OPENAPI00009"), "symbol-equipment": { wait: 600 } }; await click("#fetch-rest"); await sleep(100); await open("symbols"); await settled(); nexon.answers = {}; const tabNotice = await notice(); await open("overview"); ok("다른 탭을 보는 사이에 받지 못한 것은 개요로 돌아오면 알림", tabNotice === "" && await notice() === "받지 못한 자료: 펫. 데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요.", `${tabNotice} ${await notice()}`); await open("symbols"); await open("overview"); ok("한 번 알린 것은 되풀이하지 않음", await notice() === "", await notice());
await show(44); nexon.answers = { "symbol-equipment": { ...refuse("OPENAPI00009"), wait: 600 } }; await click("#fetch-rest"); await sleep(300); await click("#tab-symbols"); nexon.answers = {}; await settled(); const symbolsHere = await text("#panel-symbols .symbol .tile-name"); await open("overview"); ok("받지 못한 것을 그 탭에서 받았으면 돌아와도 알리지 않음", symbolsHere !== "" && await notice() === "" && await restButton() === "", `${symbolsHere} ${await notice()} ${await restButton()}`);
nexon.answers = { "item-equipment": { body: '{"item_equipment":1}' } }; await go(37); nexon.answers = {}; const unreadGear = await restButton(); calledNames = await calledBy(pressRest); ok("개요가 풀지 못한 장비도 적힌 수만큼 부름", unreadGear === "나머지 받기 · 호출 6건" && calledNames.split(",").length === 6 && await restButton() === "", `${unreadGear} ${calledNames} ${await restButton()}`);
await visit(); await until(at("overview", "시험30")); await idle();

// 스탯만 없는 개요
for (const [i, title, answer, expected] of [[38, "비어 옴", { body: "{}" }, "해석하지 못"], [39, "받지 못함", refuse("OPENAPI00009"), "준비"]]) {
    await click("#switcher"); nexon.answers = { stat: answer }; calledNames = await calledBy(async () => { await go(i); await idle(); });
    ok(`스탯만 ${title}: 이름, 레벨, 안내`, calledNames === "basic,stat" && await guide() === "아직 불러온 정보가 없습니다" && (await notice()).includes(expected) && await ev(`document.querySelector("#panel-overview .thin h2").checkVisibility()`) && await text("#panel-overview .experience strong") === `Lv. ${characters[i].character_level}`, `${calledNames} ${await guide()} ${await notice()}`); await loaded(); await shot(`overview-no-stat-${i}-1200`);
    await open("symbols"); calledNames = await calledBy(() => open("overview")); ok(`스탯만 ${title}: 다시 열면 스탯만`, calledNames === "stat", calledNames);
    nexon.answers = {}; await open("symbols"); await open("overview"); ok(`스탯만 ${title}: 오면 다 그림`, await ev(`!!document.querySelector("#panel-overview .full")`) && await notice() === "", await notice());
}

// 우리 서버만 끊김
await show(7); await cdp("Network.setBlockedURLs", { urls: [`${BASE}/fragments/*`] }); calledNames = await calledBy(() => open("symbols")); ok("우리 서버만 끊김", calledNames === "symbol-equipment" && await notice() !== "" && await ev(`document.querySelector("#page-offline").hidden`), `${calledNames} ${await notice()}`);
await cdp("Network.setBlockedURLs", { urls: [] }); await open("overview"); cost = await spent(() => open("symbols")); ok("다시 열 때 넥슨은 부르지 않음", cost.startsWith("0 ") && await ev(`document.querySelectorAll("#panel-symbols .tile").length`) === 9, cost);

// 우리 서버의 답이 오지 않음. 28초를 기다리지 않고, 올 것이 다 온 뒤에 시간 제한을 직접 울린다.
await ev(`{ const real = window.unhurried = window.setTimeout; window.limits = []; window.setTimeout = (act, ms, ...values) => { if (ms > 20000) limits.push(act); return real(act, ms, ...values); }; }`);
const expire = async button => { for (let i = 0; i < 100 && await ev(`!!document.querySelector("${button}").ariaDisabled`); i++, await sleep(50)) await ev("limits.splice(0).forEach(act => act())"); };
for (const [i, page, fragment, calls] of [[31, "symbols", "symbols", "symbol-equipment"], [32, "skills", "skill-groups", SKILLS]]) {
    await show(i); await cdp("Fetch.enable", { patterns: [{ urlPattern: `*/fragments/${fragment}` }] });
    const before = nexon.calls.length; await click(`#tab-${page}`); for (let n = 0; n < 200 && (held.length === 0 || nexon.calls.length - before < calls.split(",").length); n++) await sleep(50);
    await expire("#refresh"); calledNames = nexon.calls.slice(before).map(call => call.name).sort().join();
    ok(`${fragment} 의 답이 오지 않으면 끊고 알림`, held.length > 0 && calledNames === calls && await notice() === "서버에 연결하지 못했습니다. 네트워크를 확인해 주세요.", `${held.length} ${calledNames} ${await notice()}`);
    await open("hexa"); ok(`${fragment} 뒤에도 다른 탭은 열림`, await ev(CORES_LEFT) === 11 && await notice() === "", await notice());
    held.length = 0; await cdp("Fetch.disable"); cost = await spent(async () => { await open(page); await click("#refresh"); await idle(); }); ok(`${fragment} 를 다시 열면 넥슨은 부르지 않고 그림`, cost.startsWith("0 ") && await ev(`document.querySelector("#panel-${page}").checkVisibility()`), cost);
}
await cdp("Fetch.enable", { patterns: [{ urlPattern: "*/fragments/characters" }] }); await click("#sync"); for (let n = 0; n < 200 && held.length === 0; n++) await sleep(50);
await expire("#sync"); ok("목록 조각의 답이 오지 않아도 불러오기가 풀리고 알림", held.length === 1 && await text("#library-error") === "서버에 연결하지 못했습니다. 네트워크를 확인해 주세요.", `${held.length} ${await text("#library-error")}`);
held.length = 0; await cdp("Fetch.disable"); await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); await ev("void (window.setTimeout = window.unhurried)");

// 개요를 뒤에서 다시 그리는 것이 늦어도 다음 탭은 기다리지 않는다
await show(8); await cdp("Fetch.enable", { patterns: [{ urlPattern: "*/fragments/overview" }] }); await open("symbols"); await open("hexa");
for (let i = 0; i < 20 && held.length < 2; i++) await sleep(50);
ok("개요를 기다리지 않음", held.length === 2 && await ev(CORES_LEFT) === 11 && !(await text("#panel-overview")).includes("성장 중인 심볼"), held.length);
for (const requestId of held.splice(0)) await cdp("Fetch.continueRequest", { requestId }); await cdp("Fetch.disable"); ok("끝에 남는 개요에 둘 다", await drawnOverview(["성장 중인 심볼", "HEXA 코어"]));
nexon.delays["SECRET-OCID-9"] = 500; calledNames = await calledBy(async () => { await click("#switcher"); await click(`${card(9)} .pick`); await sleep(200); await open("symbols"); }); ok("개요를 받다 옮겨도 하나만 더", calledNames === "basic,stat,symbol-equipment" && await drawnOverview(["성장 중인 심볼"]), calledNames);
await click("#tab-hexa"); await sleep(200); await go(10); await sleep(900); ok("늦게 온 HEXA 가 붙지 않음", await ev(`document.querySelector("#panel-hexa").childElementCount`) === 0); delete nexon.delays["SECRET-OCID-9"];

// 만료
await show(11); calledNames = await calledBy(() => open("expiration")); ok("만료는 개요에서 받은 장비 말고 두 건", calledNames === "cashitem-equipment,pet-equipment", calledNames);
calledNames = await calledBy(() => open("equipment")); ok("그 뒤의 장비는 없음", calledNames === "", calledNames); await open("expiration");
const kinds = () => ev(`[...document.querySelectorAll("#panel-expiration .choice")].map(x => x.textContent).join()`), urgent = await badge(), allKinds = await kinds();
cost = await spent(() => click("#panel-expiration [data-filter=Pet]")); ok("종류 고르기", cost === "0 0" && await ev(`[...document.querySelectorAll("#panel-expiration [data-category]")].filter(x => x.checkVisibility()).every(x => x.dataset.category === "Pet")`), cost);
ok("잘린 이름을 툴팁으로 볼 수 있음", await ev(`[...document.querySelectorAll(".expiration-name")].every(x => x.title === x.textContent)`));
nexon.answers = { "item-equipment": { body: JSON.stringify({ item_equipment: [] }) } }; await open("equipment"); await refresh(); await idle(); ok("장비를 새로 받아도 배지에 펫과 캐시가 남음", await badge() === "2 만료, 곧 만료 2건", `${urgent} > ${await badge()}`);
cost = await spent(() => open("expiration")); ok("만료를 새로 그려도 고른 종류가 남음", await text("#panel-expiration [aria-pressed=true]") === (await kinds()).split(",")[2], await text("#panel-expiration [aria-pressed=true]")); ok("만료도 새 장비로", cost === "0 1" && await kinds() !== allKinds && (await kinds()).includes("장비 (0)"), `${cost} ${await kinds()}`); ok("개요의 점검에도 남음", await drawnOverview(["만료된 아이템 1개", "7일 이내 만료 예정 1개"]));
nexon.answers = { "item-equipment": { body: "{}" }, "pet-equipment": { body: "{}" }, "cashitem-equipment": { body: "{}" } }; await refresh(); await idle(); ok("새로 받아 0개", await guide() === "기간제 항목이 없습니다" && await badge() === "", `${await guide()} ${await badge()}`);
await show(12); nexon.answers = { "pet-equipment": refuse("OPENAPI00009") }; await open("expiration"); ok("펫만 받지 못함", (await notice()).includes("준비") && (await kinds()).includes("캐시 (2)"), await kinds()); nexon.answers = {}; await open("overview"); calledNames = await calledBy(() => open("expiration")); ok("다시 열면 펫만", calledNames === "pet-equipment" && (await kinds()).includes("펫 (2)"), calledNames);

// 스킬
const titles = () => ev(`[...document.querySelectorAll(".skill-group:not([hidden]) > h3")].map(x => x.textContent).join("|")`);
const picked = () => ev(`[...document.querySelectorAll(".skill[aria-pressed=true]")].map(x => x.title).join("|") + " / " + document.querySelector(".skill-detail h3")?.textContent`);
const type = value => ev(`(() => { const input = document.querySelector(".skill-search input"); input.value = ${JSON.stringify(value)}; input.dispatchEvent(new Event("input", { bubbles: true })); })()`);
const FIRST_TWO = "6차 스킬6개|5차 스킬14개", groupsShown = count => `document.querySelectorAll(".skill-group").length === ${count}`;
await show(13); nexon.answers = { "skill-hyperactive": { wait: 3000 } }; const firstCall = nexon.calls.length, firstDraw = ours.length; await click("#tab-skills");
ok("온 묶음부터 보임", await until(groupsShown(2)) && await titles() === FIRST_TWO && await text("#panel-skills .fetched") === "불러오는 중" && await picked() === "6차 시험 스킬 1 / 6차 시험 스킬 1", `${await titles()} ${await picked()}`);
await click(".skill-list [data-resource=skill-5] li:nth-child(3) .skill"); await type("시험"); await sleep(1200); ok("뒤의 것이 먼저 와도 기다림", await titles() === FIRST_TWO, await titles());
ok("다 옴", await until(groupsShown(10), 9000) && await idle()); ok("고른 것과 검색이 남음", (await picked()).startsWith("5차 시험 스킬 3 ") && await ev(`document.querySelector(".skill-search input").value`) === "시험", await picked());
const draws = ours.slice(firstDraw).filter(request => request.url.endsWith("/skill-groups")).length; ok("모아서 그림", draws <= 6, draws); ok("열둘을 한 번씩", nexon.calls.slice(firstCall).map(call => call.name).sort().join() === SKILLS);
await click("[data-action=clear-query]"); ok("검색 지우기", await ev(`document.activeElement === document.querySelector(".skill-search input") && document.querySelector("[data-action=clear-query]").hidden`));
await type("없는 말"); ok("맞는 것이 없음", await ev(`document.querySelector(".skills-empty").checkVisibility() && document.querySelector(".skill-panes").hidden`)); await type("");
await ev(`document.querySelectorAll(".skill")[3].click(); document.querySelector(".skill-search input").focus()`); const keptSkill = await picked();
await cdp("Input.imeSetComposition", { text: "싷", selectionStart: 1, selectionEnd: 1 }); ok("조합 중인 글자에 맞는 것이 없어도 목록이 남음", await ev(`document.querySelector(".skill-panes").checkVisibility() && !document.querySelector(".skills-empty").checkVisibility() && document.querySelectorAll(".skill-group:not([hidden])").length === 10 && !document.querySelector("[data-action=clear-query]").hidden`));
for (const typed of ["ㅅ", "시", "싷", "시허"]) await cdp("Input.imeSetComposition", { text: typed, selectionStart: typed.length, selectionEnd: typed.length }); await cdp("Input.insertText", { text: "시험" }); await sleep(50); ok("한글을 조합해도 고른 것이 남음", await picked() === keptSkill && await ev(`document.querySelector(".skill-search input").value`) === "시험", await picked()); await type("");
nexon.answers = {}; await ev(`(() => { const skill = document.querySelectorAll(".skill")[2]; skill.click(); skill.focus(); window.swaps = 0; new MutationObserver(() => window.swaps++).observe(document.querySelector(".skill-list [data-resource=skill-6]"), { childList: true }); })()`);
calledNames = await calledBy(async () => { const before = ours.length; await refresh(); await sleep(900); ok("새로고침은 다 온 뒤에 바뀜", await ev("window.swaps") === 0); await idle(); ok("새로고침은 한 번에 그림", ours.slice(before).filter(request => request.url.endsWith("/skill-groups")).length === 1); }); ok("새로고침 열둘에 한 번 바뀌고 초점과 고른 것이 남음", calledNames === SKILLS && await ev("window.swaps") === 1 && await ev("document.activeElement.title") === "6차 시험 스킬 3" && (await picked()).startsWith("6차 시험 스킬 3"), `${calledNames} ${await picked()}`);
await click(".choices [data-group='4차 스킬']"); await click(".skill-list [data-resource=skill-4] li:nth-child(2) .skill"); const mineSkill = await picked(); await go(14); cost = await spent(() => go(13)); ok("돌아온 캐릭터의 스킬이 그대로", cost === "0 0" && await picked() === mineSkill && await titles() === "4차 스킬11개", `${cost} ${await titles()}`); await click(".choices [data-group='']"); ok("돌아온 뒤에도 눌림", (await titles()).split("|").length === 10);
const listTop = () => ev(`document.querySelector(".skill-list").scrollTop`); await ev(`document.querySelector(".skill-list").scrollTop = 300`); const slid = await listTop(); await click(".choices [data-group='3차 스킬']"); ok("묶음을 고르면 목록이 맨 위로", slid === 300 && await listTop() === 0, `${slid} ${await listTop()}`); await click(".choices [data-group='']");
await show(15); nexon.answers = { "skill-hyperactive": refuse("OPENAPI00009") }; calledNames = await calledBy(() => open("skills")); ok("한 차수만 없으면 나머지는 받음", calledNames === SKILLS && (await titles()).split("|").length === 9 && (await notice()).includes("준비"), `${calledNames} ${await notice()}`);
nexon.answers = {}; await open("overview"); calledNames = await calledBy(() => open("skills")); ok("다시 열면 그 차수만", calledNames === "skill-hyperactive" && (await titles()).split("|").length === 10, calledNames);
await show(16); nexon.answers = { "skill-hyperactive": refuse("OPENAPI00007", 429) }; await open("skills"); ok("호출량을 넘으면 받은 데까지", (await titles()).startsWith(FIRST_TWO) && (await notice()).includes("호출량"), `${await titles()} ${await notice()}`);
nexon.answers = {}; await open("overview"); calledNames = await calledBy(() => open("skills")); ok("이어서 받음", calledNames.includes("skill-hyperactive") && !/skill-[56]/.test(calledNames) && await ev(groupsShown(10)), calledNames);
await show(17); nexon.answers = { "skill-4": { status: 0 } }; await open("skills"); ok("끊겨도 받은 묶음이 남음", (await titles()).startsWith("6차 스킬6개") && (await notice()).includes("네트워크"), await titles());
await show(18); nexon.answers = { "*": { body: "{}" } }; await click("#tab-skills"); await until(at("skills", "시험18")); ok("받는 동안의 껍데기", await guide() === "스킬을 불러오는 중" && await text("#panel-skills h2") === "시험18", await guide()); await idle(); ok("배운 스킬이 없음", await guide() === "배운 스킬이 없습니다", await guide());
await show(19); await click("#tab-skills"); await sleep(500); await show(20); await sleep(1500); ok("늦게 온 스킬이 붙지 않음", await ev("document.querySelectorAll('.skill-group').length") === 0);
// 스킬을 지나가면 다음 탭이 먼저 뜨고, 스킬은 뒤에서 끝까지 받는다.
const isShown = page => `!document.querySelector("#panel-${page}").hidden`, isRefreshOff = () => ev(`document.querySelector("#refresh").ariaDisabled === "true"`), skillCalls = () => nexon.calls.filter(call => call.name.includes("skill")).length;
await show(34); let passedFrom = nexon.calls.length, passedAt = Date.now(); await click("#tab-skills"); await sleep(100); await click("#tab-symbols"); ok("스킬을 스쳐 지나가도 다음 탭이 바로 뜸", await until(isShown("symbols"), 1500), `${Date.now() - passedAt}ms`);
let passed = nexon.calls.slice(passedFrom).map(call => call.name); ok("남은 스킬보다 먼저 부름", passed.includes("symbol-equipment") && passed.length < 9, passed.join());
ok("스킬을 받는 동안에도 다른 탭은 새로고침할 수 있음", !await isRefreshOff() && await notice() === "" && nexon.calls.length - passedFrom < 13); await click("#tab-skills"); ok("스킬로 돌아오면 받는 중", await isRefreshOff() && await text("#panel-skills .fetched") === "불러오는 중"); await idle();
passed = nexon.calls.slice(passedFrom).map(call => call.name); ok("스킬은 한 번씩만 끝까지 받음", passed.filter(name => name !== "symbol-equipment").sort().join() === SKILLS && passed.length === 13 && await ev(groupsShown(10)) && await notice() === "", passed.join());
await show(35); nexon.answers = { "skill-6": { wait: 4000 } }; await click("#tab-skills"); await sleep(100); await click("#tab-hexa"); ok("늦는 스킬이 있어도 다음 탭이 바로 뜸", await until(isShown("hexa"), 1500)); nexon.answers = { "symbol-equipment": refuse("OPENAPI00010") }; await click("#tab-symbols"); ok("스킬을 받는 동안 다른 탭이 실패하면 불러오는 중이라고 하지 않음", await until(`document.querySelector("#notice").textContent.includes("점검")`, 1500) && await guide() === await ev(`document.querySelector("#tab-symbols").dataset.empty`), await guide()); nexon.answers = {}; await click("#tab-skills"); await idle(); ok("실패한 탭이 스킬을 멈추지 않음", await ev(groupsShown(10)) && await notice() === "", await notice());
await show(38); nexon.answers = { "skill-6": refuse("OPENAPI00007", 429) }; passedFrom = nexon.calls.length; await click("#tab-skills"); for (let i = 0; i < 50 && !nexon.calls.slice(passedFrom).some(call => call.name === "skill-6"); i++) await sleep(10); await sleep(100); nexon.answers = {}; await click("#tab-symbols"); await until(isShown("symbols"), 4000); await click("#tab-skills"); await idle();
passed = nexon.calls.slice(passedFrom).map(call => call.name); ok("거절돼 다시 부르는 스킬도 다음 탭 뒤에 섬", passed.filter(name => name === "skill-6").length === 2 && passed.indexOf("symbol-equipment") < passed.lastIndexOf("skill-6") && passed.length === 14 && await ev(groupsShown(10)) && await notice() === "", passed.join());
await show(39); await click("#tab-skills"); await sleep(300); await click("#tab-symbols"); await until(isShown("symbols")); await show(34); const leftAt = nexon.calls.length; await sleep(800); ok("스킬을 받다 캐릭터를 바꾸면 멎음", nexon.calls.length === leftAt, nexon.calls.slice(leftAt).map(call => call.name).join()); await go(39); calledNames = await calledBy(() => open("skills")); ok("돌아와 열면 빠진 스킬만", calledNames !== "" && calledNames.split(",").length < 12 && await ev(groupsShown(10)) && await notice() === "", calledNames);
const answer503 = async () => { for (const requestId of held.splice(0)) await cdp("Fetch.fulfillRequest", { requestId, responseCode: 503 }); await cdp("Fetch.disable"); };
const pauseSkill = () => cdp("Fetch.enable", { patterns: [{ urlPattern: "*/fragments/skill-groups" }] });
await show(22); await pauseSkill(); calledNames = await calledBy(async () => { const before = nexon.calls.length; await click("#tab-skills"); for (let i = 0; i < 100 && (nexon.calls.length - before < 12 || held.length === 0); i++) await sleep(50); await answer503(); await idle(); });
ok("우리 서버가 스킬을 그리지 못함", calledNames === SKILLS && await guide() === "아직 불러온 스킬이 없습니다" && (await notice()).includes("그리지 못"), `${calledNames} ${await guide()} ${await notice()}`);
await open("overview"); calledNames = await calledBy(() => open("skills")); ok("다시 열면 받아 둔 스킬을 그리기만", calledNames === "" && await ev(groupsShown(10)) && await notice() === "", calledNames);
await pauseSkill(); calledNames = await calledBy(async () => { await refresh(); await until(`document.querySelector("#refresh").ariaDisabled === "true"`); for (let i = 0; i < 100 && held.length === 0; i++) await sleep(50); await answer503(); await idle(); }); const refreshed = calledNames.split(",").length;
calledNames = await calledBy(async () => { await click("#refresh"); await idle(); }); ok("새로고침도 그리지 못한 것은 넥슨을 부르지 않음", refreshed === 12 && calledNames === "" && await notice() === "", `${refreshed} ${calledNames} ${await notice()}`);
await show(23); await cdp("Network.setBlockedURLs", { urls: [`${BASE}/fragments/skill-groups`] }); calledNames = await calledBy(async () => { for (let i = 0; i < 5; i++) { await open("skills"); await open("overview"); } await cdp("Network.setBlockedURLs", { urls: [] }); await open("skills"); });
ok("거듭 열어도 스킬은 모두 한 번씩", calledNames === SKILLS && await ev(groupsShown(10)), calledNames);
await show(24); nexon.answers = { "skill-4": { body: '{"character_skill":"-"}' } }; await open("skills"); ok("풀리지 않는 차수만 빠지고 알림", (await titles()).split("|").length === 9 && (await notice()).includes("해석하지 못"), `${await titles()} ${await notice()}`);
nexon.answers = {}; await open("overview"); calledNames = await calledBy(() => open("skills")); ok("다시 열면 풀리지 않은 차수만", calledNames === "skill-4" && await ev(groupsShown(10)), calledNames);
// 하나는 100KB 라 받아 주지만 열둘을 합치면 넘는다.
nexon.answers = { "*": { body: JSON.stringify({ character_skill: [{ skill_name: "긴 스킬", skill_level: 1, skill_description: "가".repeat(33_000) }] }) } }; await refresh(); await idle(); ok("합치면 너무 큰 응답은 나눠 그림", await notice() === "" && (await titles()).split("|").length === 11, `${await titles()} ${await notice()}`); nexon.answers = {};

// 일정
const entries = () => ev(`[...document.querySelectorAll(".bosses .entries > li")].filter(x => x.checkVisibility()).length`);
const returnToWindow = () => ev(`window.dispatchEvent(new Event("focus"))`);
await show(1); await open("scheduler"); await size(1200, 520); await idle();
const scoreOnly = () => ev(`(() => { const item = [...document.querySelectorAll("#panel-scheduler .entries li")].find(x => x.querySelector(".entry-name").textContent === "시험 점수"); return item.checkVisibility() + " " + item.closest("section").querySelector(".done-count").textContent; })()`); ok("점수만 오는 항목은 보이되 세지 않음", await scoreOnly() === "true 0 / 3 완료", await scoreOnly());
cost = await spent(async () => { await click("[data-filter=remaining]"); await click(".schedule .check input"); }); const shownEntries = await entries(); ok("거르기는 부르지 않음", cost === "0 0" && shownEntries > 0 && shownEntries < 4, `${cost} ${shownEntries}`);
await ev(`document.querySelector(".schedule").scrollTop = 90`); await nextFrame(); await refresh(); await idle(); ok("새로 받아도 고른 것과 자리가 남음", await ev(`document.querySelector("[data-filter=remaining]").ariaPressed === "true" && document.querySelector(".schedule .check input").checked && document.querySelector(".schedule").scrollTop === 90`) && await entries() === shownEntries); await size(1200, 800);
ok("문서는 밀리지 않음", await ev("document.documentElement.scrollHeight <= innerHeight"));
calledNames = await calledBy(async () => { await returnToWindow(); await sleep(300); }); ok("15분 안에 창으로 돌아오면 부르지 않음", calledNames === "", calledNames);
await later(); calledNames = await calledBy(async () => { await returnToWindow(); await returnToWindow(); await sleep(300); await idle(); }); ok("15분 뒤에 돌아오면 일정만", calledNames === "scheduler", calledNames);
await open("overview"); await later(); calledNames = await calledBy(async () => { await returnToWindow(); await sleep(300); }); ok("다른 탭을 볼 때는 부르지 않음", calledNames === "", calledNames);
const EMPTY = { scheduler: { body: JSON.stringify(sampleOf("scheduler", 0)) } }; nexon.answers = EMPTY; calledNames = await calledBy(() => open("scheduler")); ok("저절로 받은 빈 일정은 오늘 것을 지우지 않음", calledNames === "scheduler" && await entries() === shownEntries && await notice() === "", `${calledNames} ${await entries()}`);
calledNames = await calledBy(async () => { await returnToWindow(); await open("overview"); await open("scheduler"); }); ok("불러 본 지 15분 안에는 거듭 부르지 않음", calledNames === "", calledNames);
const cutOnly = () => ev(`document.querySelector("#panel-scheduler .bosses h3")?.textContent === "보스컷" && document.querySelector("#panel-scheduler .bosses").textContent.includes("이번 주 보스를 알 수 없어") && document.querySelectorAll("#panel-scheduler .boss:not([hidden])").length > 20`);
await later(24 * 60); calledNames = await calledBy(async () => { await returnToWindow(); await sleep(300); await idle(); }); ok("날이 바뀌면 빈 일정도 그대로", calledNames === "basic,scheduler,stat" && await guide() === "" && await cutOnly(), `${calledNames} ${await guide()}`); await shot("scheduler-filled-1200"); await size(360, 740); await shot("scheduler-filled-360"); ok("보스컷만 보여도 폭을 넘지 않음", await noScroll()); await size(1200, 800);
nexon.answers = { scheduler: { ...EMPTY.scheduler, wait: 600 } }; await refresh(); ok("빈 일정을 새로 받는 동안에도 보스컷", await cutOnly()); await idle(); ok("그대로 비어도 보스컷", await cutOnly());
nexon.answers = {}; await refresh(); await idle(); ok("다시 받으면 고른 대로 보임", await entries() === shownEntries, await entries()); await click("[data-filter=worth]"); nexon.answers = { stat: { body: "{}" } }; await refresh(); await idle(); ok("스탯이 풀리지 않으면 앞의 스탯으로", (await notice()).includes("해석하지 못") && await ev(`document.querySelector("[data-filter=worth]")?.ariaPressed`) === "true", await notice());
// 거르기는 모든 캐릭터가 함께 쓰고, 일정을 보다 처음 여는 캐릭터는 일정으로 연다.
const filterOf = () => ev(`document.querySelector("#panel-scheduler [data-filter][aria-pressed=true]").dataset.filter + " " + document.querySelector("#panel-scheduler .schedule-top input").checked`);
nexon.answers = {}; calledNames = await calledBy(async () => { await go(2); await idle(); }); ok("일정을 보다 처음 여는 캐릭터는 일정", calledNames === "basic,scheduler,stat" && await ev(at("scheduler", "시험2")), calledNames); ok("고른 거르기가 다른 캐릭터에도", await filterOf() === "worth true", await filterOf());
await click("[data-filter=bossMonthly]"); await go(1); ok("받아 둔 화면도 새로 고른 것으로", await filterOf() === "bossMonthly true", await filterOf()); await click("[data-filter=worth]");
const cheapHere = await potionTotal(); await click("#panel-scheduler [data-pick=none]"); await until(`document.querySelector("#panel-scheduler .potion-total").textContent === ${JSON.stringify(noTotal)}`);
cost = await spent(async () => { await go(2); await until(`document.querySelector("#panel-scheduler .potion-total").textContent === ${JSON.stringify(noTotal)}`); }); ok("받아 둔 일정으로 돌아오면 그사이 끈 물약으로 다시 셈함", cost === "0 1" && await potionTotal() === noTotal && await ev(`document.querySelectorAll("#panel-scheduler [data-potion]:checked").length`) === 0, `${cost} ${await potionTotal()}`);
await go(1); await click("#panel-scheduler [data-pick=cheap]"); ok("다녀온 뒤에도 물약을 켜면 셈이 바뀜", await until(`document.querySelector("#panel-scheduler .potion-total").textContent === ${JSON.stringify(cheapHere)}`) && cheapHere !== noTotal, await potionTotal());
nexon.answers = { stat: { body: "{}" } }; await go(7); await idle(); ok("스탯이 없으면 전체로 보이고 고른 것은 남음", await filterOf() === "all true" && await ev(`JSON.parse(localStorage["schedule-filter"]).filter`) === "worth", await filterOf());
nexon.answers = {}; await cdp("Page.reload"); await until(at("scheduler", "시험7")); await idle(); ok("F5 뒤에도 고른 거르기", await filterOf() === "worth true", await filterOf());
await click("[data-filter=all]"); await click(".schedule .check input"); await go(1); await idle(); ok("전체로 되돌리면 모두 보임", await filterOf() === "all false" && await entries() === 4, `${await filterOf()} ${await entries()}`);
await open("overview"); ok("오늘 일정은 개요에", await drawnOverview(["남은 주간 보스 1마리"])); await later(24 * 60); await open("equipment"); await open("overview"); ok("어제 일정은 개요에 없음", await until(`!document.querySelector("#panel-overview .diagnostics").textContent.includes("주간 보스")`), await text("#panel-overview .diagnostics"));
// 자정을 넘기면 만료의 남은 날과 배지를 다시 센다. 하루에 한 번씩이고 넥슨은 부르지 않는다.
await show(40); await open("expiration"); await settled(); await later(24 * 60);
cost = await spent(async () => { await returnToWindow(); await returnToWindow(); await settled(); }); ok("날이 바뀌어 창으로 돌아오면 만료를 다시 그림", cost === "0 1", cost);
cost = await spent(async () => { await open("overview"); await settled(); }); ok("개요는 열 때 다시 그림", cost === "0 1", cost); cost = await spent(async () => { for (const page of ["expiration", "overview"]) { await open(page); await returnToWindow(); } await settled(); }); ok("같은 날에는 거듭 그리지 않음", cost === "0 0", cost);
// 시각이 지나도 다시 센다. 기기의 시계가 서버보다 3분 빨라도 같다.
const turnedClock = await ev("window.name"), ends = [8, 16].map(seconds => Date.now() + seconds * 1000), petEnd = at => `${new Date(at + 9 * 3600000).toISOString().slice(0, 19)}+09:00`, petBadges = () => ev(`[...document.querySelectorAll("#panel-expiration [data-category=Pet] strong")].map(x => x.textContent).join()`), endOf = end => sleep(Math.max(0, end + 500 - Date.now()));
await ev(`void (window.name = "180000")`); nexon.answers = { "pet-equipment": { body: JSON.stringify({ pet_1_name: "하나", pet_1_date_expire: petEnd(ends[0]), pet_2_name: "둘", pet_2_date_expire: petEnd(ends[1]) }) } }; await go(38); await open("expiration"); await settled();
cost = await spent(async () => { await returnToWindow(); await settled(); }); ok("만료 시각 전에는 다시 그리지 않음", cost === "0 0" && !(await petBadges()).includes("만료됨"), `${cost} ${await petBadges()}`);
await endOf(ends[0]); cost = await spent(async () => { await returnToWindow(); await returnToWindow(); await settled(); }); ok("만료 시각이 지나 창으로 돌아오면 만료로 셈", cost === "0 1" && (await petBadges()).startsWith("만료됨,") && !(await petBadges()).endsWith("만료됨"), `${cost} ${await petBadges()}`);
await open("overview"); await open("scheduler"); await settled(); await endOf(ends[1]); cost = await spent(async () => { await returnToWindow(); await settled(); await returnToWindow(); await settled(); }); ok("일정을 보고 있어도 점검을 다시 셈", cost === "0 1" && (await text("#panel-overview .diagnostics")).includes("만료된 아이템 3개"), `${cost} ${await text("#panel-overview .diagnostics")}`);
nexon.answers = {}; await ev(`void (window.name = "${turnedClock}")`);
// 6번은 미리 개요로 열어 두어, 옮겨 갈 때 그 일정을 부르지 않게 한다.
await show(6); await show(5); await open("scheduler"); await later(); await open("overview"); nexon.answers = { scheduler: { wait: 600 } }; await click("#tab-scheduler"); await sleep(200); await go(6); nexon.answers = {};
calledNames = await calledBy(async () => { await go(5); await idle(); }); ok("받다가 옮겨 가 끊긴 일정은 돌아오면 다시 받음", calledNames === "scheduler", calledNames);
await later(); await open("overview"); await cdp("Fetch.enable", { patterns: [{ urlPattern: "*/fragments/scheduler" }] }); await click("#tab-scheduler"); for (let i = 0; i < 100 && held.length === 0; i++) await sleep(50); await click("#switcher"); await click(`${card(6)} .pick`); await until(`${screen} === "character"`); held.length = 0; await cdp("Fetch.disable"); await idle();
calledNames = await calledBy(async () => { await go(5); await idle(); }); ok("그리다가 옮겨 가도 다시 받음", calledNames === "scheduler", calledNames);

// 보스 얼굴. 홈페이지의 그림을 모두 이 그림으로 대신한다. 얼굴의 자리마다 색이 다르고 나머지는 비친다.
const POSTER = png(876, 9862, [[359, 9702, 389, 9732, 0xff0000ff], [399, 9782, 429, 9812, 0x00ff00ff], [97, 140, 317, 360, 0x0000ffff]]);
const shownFaces = `[...document.querySelectorAll(".bosses .portrait > [data-boss]")].map(x => { const face = x.querySelector("canvas"); return face ? [...new Set(new Uint32Array(face.getContext("2d").getImageData(0, 0, face.width, face.height).data.buffer))].map(color => (color & 0xffffff).toString(16)).join("+") : x.textContent; }).join()`;
const faces = () => ev(shownFaces), facesAre = expected => until(`${shownFaces} === ${JSON.stringify(expected)}`);
const poster = file => new URL(file.url).pathname.split("/").pop();
await show(1); await visit(); await until(`!!document.querySelector("#panel-overview h2")`); await idle(); await size(1200, 640); answered.length = 0; await block("maplestory/2*");
const plain = sampleOf("scheduler", 1); nexon.answers = { scheduler: { body: JSON.stringify({ ...plain, boss_contents: [plain.boss_contents[0], ...["윌", "림보", "카웅"].map(content_name => ({ ...plain.boss_contents[1], content_name }))] }) } };
await open("scheduler"); await sleep(300); ok("얼굴은 화면에 들어올 때 받음", answered.length === 0 && await faces() === "자,윌,림,카", `${answered.length} ${await faces()}`);
await click("[data-show=bosses]"); for (let i = 0; i < 100 && answered.length < 2; i++) await sleep(50); await sleep(300); ok("받지 못하면 이름의 첫 글자", answered.length === 2 && await faces() === "자,윌,림,카" && await notice() === "", `${answered.length} ${await faces()}`);
await size(1200, 800); answering = ["Fetch.fulfillRequest", { responseCode: 200, responseHeaders: [{ name: "access-control-allow-origin", value: "*" }, { name: "content-type", value: "image/png" }], body: POSTER.toString("base64") }];
answered.length = 0; await refresh(); await idle(); ok("다시 그리면 다시 받아 얼굴만 자름", await facesAre("ff,ff00,ff0000,카"), await faces());
ok("한 그림은 한 번만 받고 키를 싣지 않음", answered.map(poster).sort().join() === "3780C16A9F9A95C7.png,card_2_9bffd781cf0838c0.png" && !answered.some(({ headers }) => Object.keys(headers).some(name => /nxopen/i.test(name))), answered.map(poster).join());
await refresh(); await idle(); ok("받아 둔 얼굴은 다시 받지 않음", await facesAre("ff,ff00,ff0000,카") && answered.length === 2, `${answered.length} ${await faces()}`);
ok("얼굴은 44 이고 끝낸 보스만 흐림", await ev(`[...document.querySelectorAll(".portrait canvas")].map(x => { const r = x.getBoundingClientRect(); return [r.width, r.height, getComputedStyle(x.parentElement).opacity].join(" "); }).join()`) === "44 44 0.45,44 44 1,44 44 1");
await shot("faces-1200"); await unblock();

// 길고 많은 자료로 폭마다. 휴대폰 폭에서는 문서를 밀어도 탭 줄이 남는다.
await show(3); for (const page of ["equipment", "skills", "symbols", "hexa", "loadout", "expiration", "scheduler"]) await open(page);
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640], [844, 390]]) {
    await size(w, h);
    for (const page of ["skills", "symbols", "hexa", "loadout", "expiration", "scheduler"]) {
        await click(`#tab-${page}`); await ev("scrollTo(0, 0)"); await loaded(); ok(`${page} ${w} 가로 스크롤 없음`, await noScroll()); if (w !== 320) await shot(`${page}-${w}`);
        if (w >= 700 && h > 500) continue;
        if (w < 700) { const tiny = await smallTargets(); ok(`${page} ${w} 누르는 곳 32px`, tiny === "", tiny); }
        await ev("scrollTo(0, 400)"); await nextFrame();
        ok(`${page} ${w} 탭 줄이 남음`, await ev(`(() => { const tab = document.querySelector(".bar [aria-selected=true]"), r = tab.getBoundingClientRect(); return scrollY > 0 && r.top >= 0 && r.bottom <= (innerWidth > 700 ? 48 : 56) && tab.contains(document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2)); })()`)); if (w !== 320) await shot(`${page}-${w}-down`);
    }
}
await click("#tab-skills");
for (const [w, h] of [[390, 664], [360, 740], [360, 640]]) {
    await size(w, h); await ev(`document.querySelector(".skill").click(); scrollTo(0, 0)`); await nextFrame();
    ok(`설명이 길어도 첫 줄의 스킬이 보임 ${w}x${h}`, await ev(`(() => { const [skill, detail] = [".skill", ".skill-detail"].map(x => document.querySelector(x)), r = skill.getBoundingClientRect(); return detail.scrollHeight > detail.clientHeight && r.bottom <= detail.getBoundingClientRect().top && skill.contains(document.elementFromPoint(r.left + r.width / 2, r.bottom - 2)); })()`), await ev(`[".skill", ".skill-detail"].map(x => document.querySelector(x).getBoundingClientRect()).map(r => r.top + "~" + r.bottom).join()`)); await shot(`skills-long-${w}x${h}`);
}
await size(360, 740); await ev(`scrollTo(0, 0); document.querySelectorAll(".skill")[5].click()`); await nextFrame();
const boxes = `const box = x => x.getBoundingClientRect(), detail = box(document.querySelector(".skill-detail")), bar = box(document.querySelector("#panel-skills .experience"))`;
ok("설명 칸은 경험치 바 위", await ev(`(() => { ${boxes}; return Math.abs(detail.bottom - bar.top) < 1 && bar.bottom === innerHeight; })()`));
await ev(`[...document.querySelectorAll(".skill")].at(-1).scrollIntoView({ block: "nearest" })`); await nextFrame(); ok("마지막 스킬도 가려지지 않음", await ev(`(() => { ${boxes}; return box([...document.querySelectorAll(".skill")].at(-1)).bottom <= detail.top; })()`)); await shot("skills-360-last");
await click("#tab-symbols"); await ev("scrollTo(0, 400)"); await nextFrame(); await click("#tab-hexa"); await nextFrame(); await click("#tab-symbols"); await nextFrame(); ok("탭마다 보던 자리", await ev("scrollY") === 400, await ev("scrollY"));
await later(1); await ev("scrollTo(0, 400)"); await click("#refresh"); await nextFrame(); ok("내려 보는 중에도 알림이 보임", await ev(`(() => { const r = document.querySelector("#notice").getBoundingClientRect(); return r.top >= 47 && r.bottom < innerHeight; })()`)); await shot("notice-360");
await size(1200, 800);

// 휴대폰에서 글자만 키움
for (const w of [360, 320]) {
    await size(w, 740); await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`); await click("#tab-expiration"); await ev("scrollTo(0, 0)"); await loaded(); await shot(`expiration-${w}-large`);
    const spilled = await ev(`[...document.querySelectorAll(".expiration-bar .choice, .expiration-name")].filter(x => { const range = document.createRange(), box = x.getBoundingClientRect(); range.selectNodeContents(x); const text = range.getBoundingClientRect(); return text.right > box.right + 1 || text.bottom > box.bottom + 1 || x.matches(".expiration-name") && box.width < 100; }).map(x => x.textContent).join(" / ")`);
    ok(`글자를 키워도 만료의 필터와 이름이 읽힘 ${w}`, spilled === "" && await noScroll(), spilled);
    for (const page of ["equipment", "skills", "symbols", "hexa", "loadout", "scheduler"]) { await click(`#tab-${page}`); await ev("scrollTo(0, 0)"); await loaded(); ok(`글자를 키워도 ${page} 가로 스크롤 없음 ${w}`, await noScroll()); }
    const cutTabs = await ev(`[...document.querySelectorAll(".bar .tab-name")].filter(x => { const range = document.createRange(), box = x.closest("[role=tab]").getBoundingClientRect(); range.selectNodeContents(x); const text = range.getBoundingClientRect(); return range.getClientRects().length > 1 || text.right > box.right + 1 || text.bottom > box.bottom + 1; }).map(x => x.textContent).join()`); ok(`글자를 키워도 탭 이름이 다 보임 ${w}`, cutTabs === "", cutTabs);
    await click("#tab-overview"); await nextFrame(); ok(`글자를 키워도 개요 가로 스크롤 없음 ${w}`, await noScroll()); ok(`글자를 키워도 전투력이 배너 안 ${w}`, await ev(`(() => { const range = document.createRange(); range.selectNodeContents(document.querySelector("#panel-overview .power")); return range.getBoundingClientRect().right <= document.querySelector("#panel-overview .banner").getBoundingClientRect().right; })()`));
}
await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`); await size(1200, 800);

// 윈도우의 고대비처럼 색을 정해 둔 화면. 바탕색이 지워져도 고른 것이 다르게 보인다.
const forced = isOn => cdp("Emulation.setEmulatedMedia", { features: isOn ? [{ name: "forced-colors", value: "active" }] : [] });
await click("#tab-skills"); await forced(true); const alike = await ev(`[[".bar [aria-selected=true]", ".bar [aria-selected=false]"], [".views:not([hidden]) [aria-selected=true]", ".views:not([hidden]) [aria-selected=false]"], [".skill[aria-pressed=true]", ".skill[aria-pressed=false]"], [".skill-tools .choice[aria-pressed=true]", ".skill-tools .choice[aria-pressed=false]"]].filter(pair => { const [chosen, other] = pair.map(x => getComputedStyle(document.querySelector(x))); return chosen.forcedColorAdjust !== "none" || chosen.backgroundColor === other.backgroundColor; }).map(([chosen]) => chosen).join()`);
ok("강제 색에서도 고른 탭, 묶음, 스킬이 다름", alike === "", alike); await loaded(); await shot("skills-forced-1200");
await press("Tab", "Tab", 9); for (const w of [360, 1200]) { await size(w, 800); const buried = await ev(`["#tab-skills", ".skill-tools .choice[aria-pressed=true]", ".skill[aria-pressed=true]"].filter(x => { const chosen = document.querySelector(x); chosen.focus(); const { outlineStyle, outlineColor, outlineOffset, color, backgroundColor } = getComputedStyle(chosen); return outlineStyle !== "solid" || outlineColor !== color || outlineColor === backgroundColor || outlineOffset !== "-4px"; }).join()`); ok(`강제 색에서 고른 것의 초점 테두리가 강조색 안에 보임 ${w}`, buried === "", buried); }
await forced(false);

// 키 지우기는 한 번 더 묻는다
await click("#open-settings"); await click("#forget-key"); ok("지울지 물음", await ev(`document.querySelector("#forget-confirm").checkVisibility() && !document.querySelector("#forget-key").checkVisibility() && document.activeElement.id === "keep-key" && sessionStorage.length === 3`)); await shot("forget-confirm-1200");
await size(360, 740); ok("물을 때 360 누르는 곳 32px", await smallTargets("#key-dialog") === "" && await noScroll(), await smallTargets("#key-dialog")); await shot("forget-confirm-360"); await size(1200, 800);
await click("#keep-key"); ok("취소하면 그대로", await ev(`document.activeElement.id === "forget-key" && !document.querySelector("#forget-confirm").checkVisibility() && sessionStorage.length === 3 && ${screen} === "character"`));
await click("#forget-key"); await click("#close-key-dialog"); await sleep(50); const isSettled = await ev(`document.activeElement.id === "open-settings" && document.querySelector("#forget-confirm").hidden`); await click("#open-settings"); ok("닫으면 묻던 것을 접음", isSettled && await ev(`document.querySelector("#forget-key").checkVisibility() && !document.querySelector("#forget-confirm").checkVisibility() && document.querySelector("#key-dialog-title").textContent === "설정"`)); await loaded(); await shot("settings-1200"); await click("#close-key-dialog"); await sleep(50); await click("#switcher");
await show(2); await open("loadout"); await pressUnion(); nexon.delays["SECRET-OCID-2"] = 400; await click("#tab-hexa"); await sleep(100); await forget(); await sleep(900); ok("받는 중에 키를 지우면 멎음", await ev(`${screen} === "key-setup" && !document.querySelector(".banner") && document.querySelector("#forget-confirm").hidden`)); delete nexon.delays["SECRET-OCID-2"];
await submit(KEY); await until(`${screen} === "character"`); await idle(); await show(2); calledNames = await calledBy(() => open("loadout")); ok("키를 지우면 유니온도 지워짐", calledNames === LOADOUT && await unionParts() === "", `${calledNames} ${await unionParts()}`); await click("#switcher"); await click('#worlds [data-world=""]');
await show(34); await click("#tab-skills"); await sleep(300); await click("#tab-symbols"); await until(isShown("symbols")); await forget(); const skillsAt = skillCalls(); await sleep(1000); ok("다른 탭에서 스킬을 받는 중에 키를 지워도 멎음", skillCalls() === skillsAt && skillsAt > 0 && await ev(`${screen} === "key-setup" && document.querySelector("#key-error").textContent === "" && !document.querySelector(".banner")`), `${skillCalls() - skillsAt}`);
await submit(KEY); await until(`${screen} === "character"`); await idle(); await show(34); calledNames = await calledBy(() => open("skills")); ok("키를 다시 넣으면 스킬을 처음부터 받음", calledNames === SKILLS && await ev(groupsShown(10)), calledNames); await click("#switcher"); await click('#worlds [data-world=""]');

// 성장. 날짜별 기록은 누르기 전에는 부르지 않고, 받은 것은 이 브라우저에 남는다.
const growth = {
    part: name => `#panel-growth [data-part=${name}]`,
    status: () => text(growth.part("status")),
    notice: () => text(growth.part("notice")),
    range: days => click(`#panel-growth [data-range="${days}"]`),
    press: name => ev(`(() => { const button = document.querySelector("${growth.part(name)}"); button.focus(); button.click(); })()`),
    received: count => until(`document.querySelector("#panel-growth progress").value >= ${count}`, 20000),
    /** 멎고 다시 그리기까지 끝났는가. */
    done: ms => until(`document.querySelector("${growth.part("stop")}").hidden && !document.querySelector("#refresh").ariaDisabled`, ms),
    /** 이제부터 보인 상태와 채우기 버튼을 모은다. */
    watch: () => ev(`{ window.shown = new Set(); window.watching = new MutationObserver(() => shown.add(document.querySelector("${growth.part("status")}").textContent + "|" + !document.querySelector("${growth.part("fill")}").hidden)); watching.observe(document.querySelector("#panel-growth"), { subtree: true, childList: true, attributes: true }); }`),
    shown: () => ev("watching.disconnect(), [...shown]"),
    /** 보이는 카드의 요약. */
    summaries: () => ev(`[...document.querySelectorAll("#panel-growth .growth-summary")].filter(x => x.checkVisibility()).map(x => x.textContent.replace(/\\s/g, " ")).join("|")`),
    pressed: () => ev(`[...document.querySelectorAll("#panel-growth [aria-pressed=true]")].filter(x => x.checkVisibility()).map(x => x.textContent).join()`),
    focused: selector => ev(`document.activeElement === [...document.querySelectorAll("#panel-growth ${selector}")].find(x => x.checkVisibility())`),
};
const storedDays = () => ev(`new Promise(resolve => { const opening = indexedDB.open("maple-dock"); opening.onsuccess = () => { if (!opening.result.objectStoreNames.contains("days")) { opening.result.close(); return resolve([]); } const reading = opening.result.transaction("days").objectStore("days").getAll(); reading.onsuccess = () => { opening.result.close(); resolve(reading.result); }; }; })`);
const reopen = async () => { await visit(); await until(`!!document.querySelector("#panel-overview h2")`); await settled(); };
/** 오늘 이 키로 부른 수를 바꾼다. 이 창이 세던 수도 잊게 새로 연다. */
const setCalls = async count => { await ev(`(async () => { const { labelOfKey } = await import(${MODULES} + "nexon.js"), calls = JSON.parse(localStorage.calls); calls.counts[await labelOfKey()] = ${count}; localStorage.setItem("calls", JSON.stringify(calls)); })()`); await reopen(); };
/** 받은 것처럼 30일치를 저장소에 넣는다. */
const seedDays = (index, presets) => ev(`(async () => {
    const [{ putDay }, { shrink }, { labelOf }] = await Promise.all(["days", "records", "choices"].map(name => import(${MODULES} + name + ".js"))), label = await labelOf("SECRET-OCID-${index}");
    for (const [date, ...parts] of ${JSON.stringify(Array.from({ length: 30 }, (_, n) => [new Date(Date.parse(nexon.lastDay) - n * DAY).toISOString().slice(0, 10), ...["basic", "stat", "item-equipment"].map(name => [name, JSON.stringify(recordOf(name, n, presets))])]))}) await putDay({ label, date, received: Date.now(), ...Object.assign({}, ...parts.map(([name, body]) => shrink(name, body))) });
})()`);
// 여기부터 성장과 기록은 3분쯤 걸린다. 서버의 마지막 날은 진짜 시계로 02:00 에 바뀌므로, 사이에 걸치겠으면 지난 뒤에 시작한다.
const untilNewDay = DAY - (Date.now() + (9 - 2) * 3_600_000) % DAY;
if (untilNewDay < 6 * 60_000) { console.log(`     02:00 이 지나기를 ${Math.ceil(untilNewDay / 1000)}초 기다림`); await sleep(untilNewDay + 1000); }
await setCalls(0); await show(11); const modules = () => ours.filter(request => /\/(growth|records)\.js$/.test(request.url)).length;
ok("성장의 모듈은 탭을 열 때 받음", modules() === 0); cost = await spent(() => open("growth"));
ok("성장을 여는 것만으로는 부르지 않음", cost === "0 1" && modules() === 2 && await guide() === "저장된 과거 기록이 없습니다" && await growth.status() === "빈 날 90일, 호출 270건 이상" && await growth.pressed() === "90일", `${cost} ${modules()} ${await guide()} ${await growth.status()}`); await loaded(); await shot("growth-none-1200");
// 빈 날은 서버가 진짜 시계로 센다. 02:00 전에는 브라우저의 시계(아침 6시)보다 하루 이르다.
nexon.lastDay = (await ev(`document.querySelector("#panel-growth [data-days]").dataset.days`)).split(",")[0];
cost = await spent(() => growth.range(30)); ok("기간을 바꿔도 부르지 않음", cost === "0 0" && await growth.status() === "빈 날 30일, 호출 90건 이상", `${cost} ${await growth.status()}`);

// 오늘의 몫을 넘으면 누르기 전에 알린다.
await setCalls(870); await go(11); await open("growth"); ok("넘치는 기간에만 며칠까지 되는지 적음", /^빈 날 90일, 호출 270건 이상 · 오늘은 약 3[0-3]일까지$/.test(await growth.status()), await growth.status());
for (const [w, h] of [[1200, 800], [768, 1024], [360, 740]]) { await size(w, h); ok(`며칠까지 되는지 적어도 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`growth-limit-${w}`); }
for (const w of [360, 320]) { await size(w, 740); await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`); await sleep(100); ok(`글자를 키워도 성장 가로 스크롤 없음 ${w}`, await noScroll()); await shot(`growth-${w}-large`); await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`); }
await size(1200, 800); await growth.range(30); ok("들어가는 기간에는 적지 않음", await growth.status() === "빈 날 30일, 호출 90건 이상", await growth.status()); await setCalls(0); await go(11); await open("growth"); await growth.range(30);

// 받다가 다른 탭과 다른 캐릭터에 다녀오고, 멈추고 새로 연 뒤에 이어 받는다.
const filled = nexon.calls.length, datedCalls = () => nexon.calls.slice(filled).filter(call => call.date).map(call => `${call.date} ${call.name}`);
await growth.press("fill"); ok("채우는 동안 멈추기로 초점", await growth.focused("[data-part=stop]") && (await text(growth.part("progress-text"))).endsWith(" / 30일") && await ev(`document.querySelector("${growth.part("fill")}").hidden`)); await growth.received(2); await shot("growth-filling-1200");
ok("채우는 동안에는 누르라는 안내가 없음", await guide() === "" && await ev(`document.querySelector("#panel-growth .guide") !== null`), await guide());
const openedAt = Date.now(); await click("#tab-symbols"); ok("채우는 동안에도 다른 탭이 열림", await until(`!document.querySelector("#panel-symbols").hidden`, 3000), `${Date.now() - openedAt}ms`); await go(12); await open("growth"); ok("다른 캐릭터에는 채우는 중이라고 적음", await growth.status() === "다른 캐릭터의 기록을 채우는 중입니다." && await ev(`document.querySelector("${growth.part("fill")}").hidden && document.querySelector("${growth.part("stop")}").hidden`), await growth.status());
ok("다른 캐릭터를 채우는 동안에도 누르라는 안내가 없음", await guide() === "", await guide());
const awayDays = datedCalls().length; await sleep(1500); ok("다른 캐릭터를 보는 동안에도 이어 받음", datedCalls().length > awayDays); await go(11); await open("growth"); ok("채우는 중에 돌아오면 그때까지 받은 날을 보임", await guide() === "" && (await growth.summaries()).includes(" → ") && await ev(`!document.querySelector("${growth.part("stop")}").hidden`), `${await guide()} ${await growth.summaries()}`); await growth.press("stop"); await growth.done();
let days = await storedDays(); ok("멈추면 받은 날까지 그림", await growth.notice() === "멈췄습니다. 다시 누르면 남은 날부터 이어집니다." && days.length >= 4 && days.length < 30 && datedCalls().length - days.length * 3 <= 3 && (await growth.status()).startsWith(`빈 날 ${30 - days.length}일`) && await growth.pressed() === "30일" && await growth.focused("[data-part=fill]"), `${await growth.notice()} ${days.length} ${datedCalls().length} ${await growth.status()} ${await growth.pressed()}`); await shot("growth-stopped-1200");
ok("최근 날부터 빠짐없이", days.map(day => day.date).join() === days.map((_, n) => new Date(Date.parse(nexon.lastDay) - (days.length - 1 - n) * DAY).toISOString().slice(0, 10)).join(), days.map(day => day.date).join());
const storedText = JSON.stringify(days); ok("저장에 ocid·이름·키 없음", !/SECRET|시험11|fake-key/.test(storedText) && /^[0-9a-f]{64}$/.test(days[0].label) && days[0].item_equipment_preset_1[0].item_name === "시험 지팡이" && !("item_icon" in days[0].item_equipment_preset_1[0]), storedText.slice(0, 300));
await reopen(); await go(11); await open("growth"); await growth.range(30); ok("새로 열어도 받은 날이 남음", (await growth.status()).startsWith(`빈 날 ${30 - days.length}일`), await growth.status());
const resumed = datedCalls().length; await growth.press("fill"); await growth.watch(); await until(`document.querySelector("${growth.part("progress-text")}").textContent.startsWith("심볼·HEXA ")`, 40000); await growth.done(20000); await until(`document.querySelector("${growth.part("status")}").textContent === "이 기간의 기록이 모두 있습니다."`);
const more = datedCalls().slice(resumed); ok("이어 받으면 남은 날과 전투력이 달라진 날의 심볼만", more.length === (30 - days.length) * 3 + 18 && new Set(more).size === more.length && more.filter(call => call.includes("symbol")).length === 18 && !more.some(call => call.includes("hexa")), `${more.length} ${days.length}`);
ok("다 채우면 데스크톱 그림과 같은 요약", await growth.status() === "이 기간의 기록이 모두 있습니다." && await growth.notice() === "" && await growth.summaries() === "9800만 → 1억 911만 1103 (최고 1억 911만 1103)|Lv.250 0.5% → Lv.252 40.5%|하루 평균 +8.3%, 최고 +12.0% (기간 합계 +240.0%)" && await growth.focused("[data-range='30']"), `${await growth.status()} ${await growth.summaries()}`);
let shown = await growth.shown(); ok("다 채우고 다시 그리는 동안 채우기 버튼이 비치지 않음", shown.length > 0 && shown.every(state => state.endsWith("|false")), shown.join());
ok("차트에 스타일 위반 없이 막대의 굵기가 듦", await ev(`(() => { const [bars] = [...document.querySelectorAll("#panel-growth .bars")].filter(x => x.checkVisibility()); const width = parseFloat(getComputedStyle(bars).strokeWidth); return width > 15.9 && width <= 16; })()`), await ev(`getComputedStyle([...document.querySelectorAll("#panel-growth .bars")].find(x => x.checkVisibility())).strokeWidth`));
cost = await spent(async () => { await click("#refresh"); await idle(); }); ok("성장 15분 안의 새로고침은 알리기만", cost === "0 0" && await notice() === BRIEF, `${cost} ${await notice()}`);
calledNames = await calledBy(async () => { await refresh(); await idle(); }); ok("성장의 새로고침은 기본 정보만", calledNames === "basic" && await growth.pressed() === "30일", `${calledNames} ${await growth.pressed()}`);

// 채운 뒤에 다시 그리지 못하면 맞지 않는 상태를 적지 않고, 다시 눌러도 받은 날은 부르지 않는다.
const UNREACHABLE = "서버에 연결하지 못했습니다. 네트워크를 확인해 주세요.", STOPPED = "멈췄습니다. 다시 누르면 남은 날부터 이어집니다.";
const cutOff = (...urls) => cdp("Network.setBlockedURLs", { urls }), offline = isOffline => cdp("Network.emulateNetworkConditions", { offline: isOffline, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
const states = async () => `${await growth.status()}|${await notice()}|${await growth.notice()}|${await ev(`document.querySelector("${growth.part("stop")}").hidden && !document.querySelector("${growth.part("fill")}").hidden`)}`;
/** 이틀을 더 받는 동안 이미 받은 날을 부르지 않는가. */
const fillsRest = async index => {
    const label = await ev(`import(${MODULES} + "choices.js").then(({ labelOf }) => labelOf("SECRET-OCID-${index}"))`), saved = (await storedDays()).filter(day => day.label === label).map(day => day.date);
    const planned = (await ev(`document.querySelector("#panel-growth [data-days]").dataset.days`)).split(","), before = nexon.calls.length;
    await growth.press("fill"); await growth.received(saved.filter(date => planned.includes(date)).length + 2); await growth.press("stop"); await growth.done();
    const called = nexon.calls.slice(before).map(call => call.date); return saved.some(date => planned.includes(date)) && called.length >= 6 && !called.some(date => saved.includes(date));
};
await go(19); await open("growth"); await growth.range(30); await growth.press("fill"); await growth.received(2); await cutOff(`${BASE}/fragments/growth`); await growth.press("stop"); await growth.done();
ok("다시 그리지 못하면 옛 상태를 적지 않음", await states() === `|${UNREACHABLE}|${STOPPED}|true` && await guide() === "" && await growth.focused("[data-part=fill]"), `${await states()} ${await guide()}`); await shot("growth-old-1200");
await growth.range(90); ok("기간을 바꿔도 적지 않음", await growth.status() === "" && await growth.pressed() === "90일", await growth.status()); await growth.range(30);
await cutOff(); ok("다시 누르면 남은 날만", await fillsRest(19)); ok("그리면 상태가 돌아옴", /^빈 날 2\d일/.test(await growth.status()), await growth.status());
await growth.press("fill"); await growth.received(2); await offline(true); await growth.done(20000); ok("오프라인이 되어도 같음", await states() === `|${UNREACHABLE}|네트워크에 연결하지 못했습니다. 받은 기록은 저장했고, 남은 날부터 이어서 채울 수 있습니다.|true`, await states());
await offline(false); ok("다시 연결되면 남은 날만", await fillsRest(19));
await growth.press("fill"); await growth.received(1); await ev(`{ const { getAll } = IDBObjectStore.prototype; window.restore = () => IDBObjectStore.prototype.getAll = getAll; IDBObjectStore.prototype.getAll = () => { throw new Error("읽지 못함"); }; }`); await growth.press("stop"); await growth.done();
ok("저장소를 읽지 못해도 멈추기가 남지 않음", await states() === `|처리하지 못했습니다.|${STOPPED}|true`, await states()); await go(20); await open("history"); ok("기록을 읽지 못하면 없다고 하지 않고 오류만", await guide() === "" && await notice() === "처리하지 못했습니다.", `${await guide()} ${await notice()}`); await go(19); await idle(); await ev("void window.restore()"); await open("symbols"); await open("growth"); ok("다시 읽히면 상태가 돌아옴", /^빈 날 \d+일/.test(await growth.status()), await growth.status());

// 다른 탭의 자료를 받는 중에 멈춘다.
await go(18); await open("growth"); await growth.range(30); await growth.press("fill"); await growth.received(2); nexon.answers = { "symbol-equipment": { wait: 4000 } }; await click("#tab-symbols"); await click("#tab-growth"); await growth.watch(); await growth.press("stop");
ok("다른 탭을 받는 중에도 바로 멈춘 것으로 보임", await until(`document.querySelector("${growth.part("stop")}").hidden`, 1500) && await ev(`document.querySelector("#refresh").ariaDisabled === "true" && document.querySelector("#panel-growth progress").hidden`) && await states() === `||${STOPPED}|true` && await growth.focused("[data-part=fill]"), await states());
await growth.done(); nexon.answers = {}; shown = await growth.shown(); ok("그 뒤에 옛 상태 없이 다시 그림", /^빈 날 2\d일/.test(await growth.status()) && await growth.focused("[data-part=fill]") && shown.every(state => /^(빈 날 2\d일.*)?\|/.test(state)), `${await growth.status()} ${shown.join()}`);
// 스킬 열둘과 채우기는 부른 차례로 나가 어느 쪽도 끝없이 밀리지 않는다.
await go(21); await open("growth"); await growth.range(30); await growth.press("fill"); await growth.received(1); const mixedFrom = nexon.calls.length; await click("#tab-skills"); ok("채우는 동안에도 스킬을 다 받음", await until(groupsShown(10), 8000) && await idle()); const mixed = nexon.calls.slice(mixedFrom); ok("그동안 채우기도 이어짐", mixed.filter(call => call.date).length > 0 && mixed.filter(call => !call.date).length === 12, mixed.map(call => call.name).join());
await refresh(); await sleep(300); await click("#tab-growth"); await growth.press("stop"); ok("스킬이 줄을 서 있어도 바로 멈추고 다시 그림", await until(`document.querySelector("${growth.part("status")}").textContent.startsWith("빈 날 2")`, 1500) && await growth.notice() === STOPPED && !await isRefreshOff(), await states()); await click("#tab-skills"); await idle();
// 하루도 받기 전에 멈추면 안내가 돌아온다.
await go(31); await open("growth"); nexon.answers = { "item-equipment": { wait: 1500 } }; await growth.press("fill"); const hiddenGuide = await guide(); await growth.press("stop"); await growth.done(); nexon.answers = {}; ok("받은 것 없이 멈추면 안내가 돌아옴", hiddenGuide === "" && await guide() === "저장된 과거 기록이 없습니다" && await growth.notice() === STOPPED && await growth.focused("[data-part=fill]"), `${hiddenGuide} ${await guide()}`);

// 데스크톱 그림(프리셋_화면_캡처)과 같은 자료를 프리셋 하나, 둘, 셋으로
const POWERS = { 1: ["9800만 → 1억 911만 1103 (최고 1억 911만 1103)"], 2: ["9800만 → 1억 911만 1103 (최고 1억 911만 1103)", "6470만 3701 → 7087만 6536 (최고 7087만 6536)", "1일"], 3: ["9800만 → 1억 911만 1103 (최고 1억 911만 1103)", "6470만 3701 → 6593만 8268 (최고 6593만 8268)", "9140만 7402 → 9140만 7402 (최고 9140만 7402)", "1일"] };
/** 글에서 pattern 에 맞는 토막 가운데 두 줄로 갈라진 것. 토막이 하나도 없으면 그렇게 알린다. */
const torn = (selector, pattern) => ev(`(all => all.length ? all.filter(({ 0: word, index, box }) => { const range = document.createRange(); range.setStart(box.firstChild, index); range.setEnd(box.firstChild, index + word.length); return new Set([...range.getClientRects()].map(y => y.top)).size > 1; }).map(x => x[0]).join() : "토막 없음")([...document.querySelectorAll(${JSON.stringify(selector)})].filter(x => x.checkVisibility()).flatMap(box => [...box.textContent.matchAll(${pattern})].map(found => Object.assign(found, { box }))))`);
for (const [i, presets, calls] of [[14, 1, 201], [15, 2, 199], [16, 3, 199]]) {
    await seedDays(i, presets); await go(i); await open("growth"); const powers = (await growth.summaries()).split("|").slice(0, -2);
    ok(`프리셋 ${presets}개의 상태와 요약이 데스크톱 그림과 같음`, await growth.status() === `빈 날 60일, 호출 ${calls - 3}건 이상` && powers.join("|") === POWERS[presets].join("|"), `${await growth.status()} ${powers.join("|")}`);
    for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) {
        await size(w, h); await ev(`document.querySelector("#panel-growth .scroll").scrollTop = 0; scrollTo(0, 0)`); await loaded(); ok(`성장 ${w} 프리셋 ${presets}개 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`growth-presets${presets}-${w}`, w < 700);
        if (w < 700) { const tiny = await smallTargets(); ok(`성장 ${w} 누르는 곳 32px`, tiny === "", tiny); const broken = await torn("#panel-growth .growth-summary", /\S+/g), highest = await torn("#panel-growth .power-lines .growth-summary", /\(최고.*?\)/g); ok(`성장 ${w} 프리셋 ${presets}개 요약은 빈칸에서만 줄을 바꿈`, broken === "", broken); ok(`성장 ${w} 프리셋 ${presets}개 최고 값이 한 줄`, highest === "", highest); }
        if (presets === 1 || w === 320) continue;
        await ev(`[...document.querySelectorAll("#panel-growth [data-preset='2']")].find(x => x.checkVisibility()).click()`); await shot(`growth-presets${presets}-second-${w}`, w < 700); await ev(`[...document.querySelectorAll("#panel-growth [data-preset]")].find(x => x.checkVisibility()).click()`);
    }
    await size(1200, 800);
}
const datesOff = await ev(`Math.max(...[...document.querySelectorAll("#panel-growth .chart")].filter(x => x.checkVisibility()).map(x => Math.abs(x.lastElementChild.getBoundingClientRect().right - x.querySelector("svg").getBoundingClientRect().right)))`); ok("오른쪽 날짜가 마지막 점에 맞음", datesOff < 1, datesOff);
await ev(`[...document.querySelectorAll("#panel-growth [data-preset='3']")].find(x => x.checkVisibility()).click()`); ok("프리셋을 고르면 그 줄만", (await growth.summaries()).split("|").length === 3 && await growth.pressed() === "90일,프리셋 3", await growth.pressed()); await growth.range(0); ok("기간을 바꿔도 고른 프리셋이 남음", await growth.pressed() === "전체,프리셋 3", await growth.pressed());
await ev(`[...document.querySelectorAll("#panel-growth [data-preset='3']")].find(x => x.checkVisibility()).focus()`); await refresh(); await idle(); ok("다시 그려도 고른 것과 초점이 남음", await growth.pressed() === "전체,프리셋 3" && await growth.focused("[data-preset='3']"), await growth.pressed());
await open("symbols"); await settled(); ok("뒤로 가면 성장에서 고른 기간과 프리셋 그대로", await move("back", at("growth", "시험16")) && await growth.pressed() === "전체,프리셋 3", `${cost} ${await growth.pressed()}`);
const growthPlace = await ev("JSON.stringify(history.state)"); calledNames = await calledBy(async () => { await cdp("Page.reload"); await until(at("growth", "시험16")); await idle(); });
ok("성장에서 F5 는 받은 기록을 그대로 읽고 고른 것만 처음으로", calledNames === "basic,list" && await growth.pressed() === "90일,전체" && await growth.status() === "빈 날 60일, 호출 196건 이상" && /^\{"screen":"character","label":"[0-9a-f]{64}","page":"growth"\}$/.test(growthPlace), `${calledNames} ${await growth.pressed()} ${await growth.status()} ${growthPlace}`);
// 차트에서 그날의 값. 이날 보기를 누르기 전에는 부르지 않는다.
const chartPick = {
    chart: kind => `[...document.querySelectorAll("#panel-growth [data-chart=${kind}]")].find(x => x.checkVisibility())`,
    /** 차트 위의 줄. 이날 보기가 보이면 끝에 * 를 붙인다. */
    line: async (kind = "power") => (await ev(`(row => row.firstElementChild.textContent + (getComputedStyle(row.lastElementChild).visibility === "visible" ? "*" : ""))(${chartPick.chart(kind)}.previousElementSibling)`)).replaceAll("\u00a0", " "),
    spot: (kind, at) => ev(`(plot => { plot.scrollIntoView({ block: "nearest" }); const r = plot.getBoundingClientRect(); return { x: r.left + r.width * ${at}, y: r.top + r.height / 2 }; })(${chartPick.chart(kind)}.querySelector("svg"))`),
    mouse: async (type, kind, at) => cdp("Input.dispatchMouseEvent", { type, ...await chartPick.spot(kind, at), ...type !== "mouseMoved" && { button: "left", clickCount: 1 } }),
    click: async (kind, at) => { for (const type of ["mouseMoved", "mousePressed", "mouseReleased"]) await chartPick.mouse(type, kind, at); },
    leave: () => cdp("Input.dispatchMouseEvent", { type: "mouseMoved", x: 2, y: 2 }),
    touch: async (kind, at, dx = 0, dy = 0) => { const { x, y } = await chartPick.spot(kind, at); for (let step = 0; step <= 6; step++) { await cdp("Input.dispatchTouchEvent", { type: step ? "touchMove" : "touchStart", touchPoints: [{ x: x + dx * step / 6, y: y + dy * step / 6 }] }); await sleep(20); } await cdp("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] }); await sleep(100); },
    top: kind => ev(`${chartPick.chart(kind)}.getBoundingClientRect().top`),
};
await ev(`document.querySelector("#panel-growth .scroll").scrollTop = 0`); const restLine = await chartPick.line(), restTop = await chartPick.top("power"); ok("고르기 전에는 가장 최근 값", /^\d\d\.\d+\.\d+ · 1억 911만 1103 · 프리셋 1$/.test(restLine), restLine);
ok("차트의 최고와 최저", (await ev(`${chartPick.chart("power")}.innerText.replace(/\\s+/g, " ")`)).startsWith("최고 1억 911만 1103 ") && (await ev(`${chartPick.chart("power")}.innerText`)).includes("최저 6470만 3701"), await ev(`${chartPick.chart("power")}.innerText`));
cost = await spent(async () => { await chartPick.mouse("mouseMoved", "power", .5); }); const pointedLine = await chartPick.line(); await chartPick.leave(); ok("가리키면 그날의 값이고 벗어나면 돌아옴", cost === "0 0" && pointedLine !== restLine && !pointedLine.endsWith("*") && await chartPick.line() === restLine, `${cost} ${pointedLine} ${await chartPick.line()}`);
cost = await spent(async () => { await chartPick.click("power", .5); await chartPick.leave(); }); ok("누르면 남고 이날 보기가 나오고 밀리지 않음", cost === "0 0" && await chartPick.line() === `${pointedLine}*` && await chartPick.top("power") === restTop && await ev(`document.activeElement === ${chartPick.chart("power")}`), `${cost} ${await chartPick.line()}`);
await press("ArrowLeft", "ArrowLeft", 37); const leftLine = await chartPick.line(); await press("ArrowRight", "ArrowRight", 39); ok("화살표로 앞뒤 기록", leftLine !== `${pointedLine}*` && leftLine.endsWith("*") && await chartPick.line() === `${pointedLine}*`, leftLine);
await press("End", "End", 35); ok("끝은 가장 최근", await chartPick.line() === `${restLine}*` && await ev(`(x => x.ariaValueNow === x.ariaValueMax && x.ariaValueText.length > 0)(${chartPick.chart("power")})`)); await shot("growth-pick-focus-1200");
await chartPick.click("level", .3); await chartPick.leave(); ok("고른 날은 하나뿐", await chartPick.line() === restLine && /^\S+ · Lv\.25\d \d+\.\d%\*$/.test(await chartPick.line("level")), `${await chartPick.line()} ${await chartPick.line("level")}`); await shot("growth-pick-level-1200", true);
const levelLine = await chartPick.line("level"); await refresh(); await idle(); ok("다시 그려도 고른 날과 초점이 남음", await chartPick.line("level") === levelLine && await ev(`document.activeElement === ${chartPick.chart("level")}`), await chartPick.line("level")); await growth.range(0); ok("기간을 바꿔도 남음", await chartPick.line("level") === levelLine, await chartPick.line("level")); await growth.range(90);
await chartPick.click("level", .3); await chartPick.leave(); ok("다시 누르면 놓음", !(await chartPick.line("level")).endsWith("*"), await chartPick.line("level"));
await chartPick.click("power", .5); await chartPick.click("power", .5); const releasedLine = await chartPick.line(); await press("ArrowLeft", "ArrowLeft", 37); await press("ArrowRight", "ArrowRight", 39); await chartPick.leave(); ok("놓은 뒤에도 화살표는 보이던 날에서", releasedLine === pointedLine && await chartPick.line() === `${pointedLine}*`, `${releasedLine} ${await chartPick.line()}`);
await ev(`[...document.querySelectorAll("#panel-growth [data-preset='3']")].find(x => x.checkVisibility()).click()`); const onlyThird = await chartPick.line(); await chartPick.click("power", 0); ok("프리셋을 고르면 그 프리셋의 날만", onlyThird.endsWith("프리셋 3") && (await chartPick.line()).endsWith("프리셋 3*"), onlyThird); await shot("growth-pick-same-1200"); await ev(`[...document.querySelectorAll("#panel-growth [data-preset]")].find(x => x.checkVisibility()).click()`);
await size(360, 740); await ev(`${chartPick.chart("power")}.scrollIntoView({ block: "center" })`); await chartPick.touch("power", .5); ok("휴대폰에서 누르면 고름", (await chartPick.line()).endsWith("*") && await noScroll(), await chartPick.line()); await shot("growth-pick-360");
const pressedLine = await chartPick.line(), beforeSwipe = await ev("scrollY"); await chartPick.touch("power", .2, 0, -150); ok("차트에서 위로 밀면 화면이 움직이고 고르지 않음", await ev("scrollY") > beforeSwipe + 50 && await chartPick.line() === pressedLine, `${beforeSwipe} ${await ev("scrollY")} ${await chartPick.line()}`);
await ev(`${chartPick.chart("power")}.scrollIntoView({ block: "center" })`); await chartPick.touch("power", .2, 120); ok("옆으로 밀면 뗀 자리의 날", (await chartPick.line()).endsWith("*") && await chartPick.line() !== pressedLine && await ev("scrollX") === 0, await chartPick.line()); { const tiny = await smallTargets(); ok("이날 보기도 32px", tiny === "", tiny); }
for (const w of [360, 320]) { await size(w, 740); await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`); await ev(`${chartPick.chart("power")}.scrollIntoView({ block: "center" })`); ok(`글자를 키워도 고른 날 가로 스크롤 없음 ${w}`, await noScroll()); await shot(`growth-pick-large-${w}`); await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`); } await size(1200, 800);
const openedLine = await chartPick.line(); calledNames = await calledBy(async () => { await ev(`${chartPick.chart("power")}.previousElementSibling.lastElementChild.click()`); await until(`!document.querySelector("#panel-day").hidden && document.querySelector("#panel-day").childElementCount > 0`); await idle(); });
ok("이날 보기는 적은 대로 두 건", calledNames === "basic,stat" && openedLine.startsWith((await ev("history.state.day")).slice(2).replace(/-0?/g, ".")), `${calledNames} ${openedLine}`); ok("뒤로 가면 고른 날 그대로", await move("back", at("growth", "시험16")) && await chartPick.line() === openedLine, await chartPick.line());
await ev(`${chartPick.chart("power")}.focus()`); await press("Enter", "Enter", 13, "\r"); ok("고른 날은 차트에서 Enter 로도 엶", await until(`!document.querySelector("#panel-day").hidden`) && openedLine.startsWith((await ev("history.state.day")).slice(2).replace(/-0?/g, ".")), openedLine); await idle(); await move("back", at("growth", "시험16"));
// 빈 날을 다 채운 뒤에 심볼·HEXA 를 받는다. 몫이 그 사이에서 끝나면 빈 날은 모두 된다.
await setCalls(740); await go(16); await open("growth");
/** 오늘 left 건이 남았을 때의 상태. 이 창이 센 수보다 줄일 수는 없어 많이 남은 것부터 본다. */
const statusWith = async left => { await ev(`(async () => { const { labelOfKey } = await import(${MODULES} + "nexon.js"), calls = JSON.parse(localStorage.calls); calls.counts[await labelOfKey()] = ${970 - left}; localStorage.setItem("calls", JSON.stringify(calls)); })()`); await growth.range(30); await growth.range(90); return growth.status(); };
for (const [left, limit] of [[196, ""], [195, " · 오늘은 빈 날까지만 채울 수 있습니다"], [180, " · 오늘은 빈 날까지만 채울 수 있습니다"], [179, " · 오늘은 약 59일까지"]]) {
    const limited = await statusWith(left); ok(`${left}건이 남았을 때 어디까지 되는지`, limited === `빈 날 60일, 호출 196건 이상${limit}`, limited);
    if (left === 180) { for (const w of [1200, 360, 320]) { await size(w, 740); ok(`빈 날까지만 된다고 적어도 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`growth-days-only-${w}`); } await size(1200, 800); }
}
await setCalls(0); await go(16); await open("growth");
await size(1200, 520); ok("문서는 밀리지 않음(성장)", await ev("document.documentElement.scrollHeight <= innerHeight")); await ev(`document.querySelector("#panel-growth .scroll").scrollTop = 9999`); await shot("growth-1200-down"); await size(1200, 800);

// 기록. 성장이 받아 둔 것으로 그리고, 자료는 위의 것과 같다.
const records = {
    shown: selector => ev(`[...document.querySelectorAll("#panel-history ${selector}")].filter(x => x.checkVisibility()).map(x => x.innerText.replace(/\\s+/g, " ").trim()).join("|")`),
    count: () => ev(`[...document.querySelectorAll("#panel-history .days > li")].filter(x => x.checkVisibility()).length`),
    preset: number => click(`#panel-history [data-preset="${number}"]`),
    range: days => click(`#panel-history [data-range="${days}"]`),
    ranged: () => records.shown("[data-range][aria-pressed=true]"),
    changedOnly: () => click("#panel-history .check input"),
    chosen: () => ev(`document.querySelector("#panel-history [data-preset][aria-pressed=true]")?.textContent + " " + document.querySelector("#panel-history .check input").checked`),
};
const TOTALS = { 1: "합계 +1111만 1103", 2: "프리셋 1 합계 +1111만 1103|프리셋 2 합계 +617만 2835", 3: "프리셋 1 합계 +1111만 1103|프리셋 2 합계 +123만 4567|프리셋 3 합계 0" };
for (const [i, presets] of [[14, 1], [15, 2], [16, 3]]) {
    await go(i); cost = await spent(() => open("history")); const totals = await records.shown(".power-totals dl > :first-child"), counted = await records.shown(".day-filter p");
    ok(`기록은 받아 둔 것으로 그림(프리셋 ${presets}개)`, cost === "0 1" && totals === TOTALS[presets] && counted === `기록 30일 중 달라진 날 ${presets === 1 ? 9 : 12}일` && await records.count() === 30 && await notice() === "", `${cost} ${totals} ${counted} ${await notice()}`);
    for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) {
        await size(w, h); await ev(`document.querySelector("#panel-history .scroll").scrollTop = 0; scrollTo(0, 0)`); await loaded(); ok(`기록 ${w} 프리셋 ${presets}개 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`history-presets${presets}-${w}`, w < 700);
        if (w < 700) { const tiny = await smallTargets(); ok(`기록 ${w} 누르는 곳 32px`, tiny === "", tiny); ok(`기록 ${w} 탭이 한 줄에 겹치지 않음`, await tabsInRow()); ok(`기록 ${w} 가장 크게 오른 날의 까닭이 잘리지 않음`, await ev(`[...document.querySelectorAll("#panel-history .largest-cause")].filter(x => x.checkVisibility()).every(x => x.scrollWidth <= x.clientWidth)`)); }
        if (presets === 1 || w === 320) continue;
        await records.preset(2); await shot(`history-presets${presets}-second-${w}`, w < 700); await records.preset("");
    }
    await size(1200, 800);
}
ok("바뀐 것과 까닭이 데스크톱 그림과 같음", (await records.shown(".days > li")).split("|")[9].endsWith("Lv. 251 64.5% 1억 540만 7402 +123만 4567 (+1.2%) 시험 지팡이 ★14 → ★15 전투력은 " + await ev(`(day => [day.getUTCFullYear() - 2000, day.getUTCMonth() + 1, day.getUTCDate()].join("."))(new Date(Date.parse("${nexon.lastDay}") - 12 * ${DAY}))`) + " 기록과 비교 이날 보기 적용 프리셋 3 → 1"), (await records.shown(".days > li")).split("|")[9]);
await records.preset(2); ok("프리셋을 고르면 그 프리셋의 날만", await records.count() === 5 && await records.shown(".day-filter p") === "기록 5일 중 달라진 날 5일" && await records.shown(".power-totals dl > :first-child") === "합계 +123만 4567", `${await records.count()} ${await records.shown(".day-filter p")}`);
await records.preset(1); await records.changedOnly(); const oneChanged = await records.count(); ok("달라진 날만 보기", oneChanged > 0 && oneChanged < 27 && await records.shown(".day-filter p") === `기록 27일 중 달라진 날 ${oneChanged}일` && await ev(`[...document.querySelectorAll("#panel-history .days > li")].filter(x => x.checkVisibility()).every(x => "changed" in x.dataset)`), `${oneChanged} ${await records.shown(".day-filter p")}`);
await ev(`document.querySelector("#panel-history .check input").focus()`); calledNames = await calledBy(async () => { await refresh(); await idle(); }); ok("새로고침은 기본 정보만 받고, 다시 그려도 고른 것과 초점이 남음", calledNames === "basic" && await records.chosen() === "프리셋 1 true" && await records.count() === oneChanged && await ev(`document.activeElement === document.querySelector("#panel-history .check input")`), `${calledNames} ${await records.chosen()}`);
await open("symbols"); await settled(); ok("뒤로 가면 기록에서 고른 것 그대로", await move("back", at("history", "시험16")) && await records.chosen() === "프리셋 1 true", `${cost} ${await records.chosen()}`); await go(14); ok("한 캐릭터의 선택이 다른 캐릭터로 가지 않음", await records.chosen() === "undefined false", await records.chosen());
calledNames = await calledBy(async () => { await cdp("Page.reload"); await until(at("history", "시험14")); await idle(); }); ok("기록에서 F5", calledNames === "basic,list" && await records.count() === 30, calledNames);

// 몇 년치. 줄은 60개씩 보이고, 보낼 수 있는 크기를 넘으면 최근 날만 보낸다.
/** index 의 캐릭터에 count 일을 넣는다. 날마다 바뀌는 장비 하나의 잠재능력이 length 자다. 0 이면 아무것도 바뀌지 않는다. */
const pile = (index, count, length = 0) => ev(`(async () => {
    const [{ putDay }, { labelOf }] = await Promise.all(["days", "choices"].map(name => import(${MODULES} + name + ".js"))), label = await labelOf("SECRET-OCID-${index}");
    for (let n = 0; n < ${count}; n++) await putDay({ label, date: new Date(Date.parse("${nexon.lastDay}") - n * ${DAY}).toISOString().slice(0, 10), received: Date.now(), character_level: 270, character_exp_rate: "45.678", final_stat: [], stats: [], preset_no: 1, item_equipment_preset_1: [{ item_equipment_slot: "무기", item_name: "시험 지팡이" + (${length} ? n : ""), potential_option_1: "가".repeat(${length}) }] });
})()`);
await pile(22, 200); await go(22); await open("history"); ok("줄은 60개까지", await records.count() === 60 && await records.shown(".more-days") === "이전 기록 더 보기 (140일 남음)", `${await records.count()} ${await records.shown(".more-days")}`); await ev(`document.querySelector("#panel-history .more-days").scrollIntoView()`); await shot("history-more-1200");
await click("#panel-history .more-days"); ok("120줄을 더 보이고 새로 보인 첫 줄로 초점", await records.count() === 180 && await records.shown(".more-days") === "이전 기록 더 보기 (20일 남음)" && await ev(`document.activeElement === document.querySelectorAll("#panel-history .days > li")[60]`), `${await records.count()}`);
await refresh(); await idle(); ok("다시 그려도 보이던 줄 수와 줄에 둔 초점이 남음", await records.count() === 180 && await ev(`document.activeElement === document.querySelectorAll("#panel-history .days > li")[60]`), `${await records.count()}`); await records.changedOnly(); ok("달라진 날이 없으면 알림", await records.shown(".no-change") === "달라진 날이 없습니다." && await records.shown(".days") === "" && await records.shown(".more-days") === ""); await shot("history-no-change-1200"); await records.changedOnly(); ok("거르기를 바꾸면 60줄부터", await records.count() === 60, `${await records.count()}`);
await pile(23, 500, 2000); await go(23); await open("history"); const cutBody = posted().findLast(request => request.url.endsWith("/history")), sentDays = JSON.parse(cutBody.postData).records.days.length; console.log(`     500일 가운데 ${sentDays}일, 본문 ${Math.round(Buffer.byteLength(cutBody.postData) / 1024)}KB`);
ok("다 보낼 수 없으면 최근 날만 보내고 알림", sentDays > 300 && sentDays < 500 && await notice() === "" && (await records.shown(".history > p")) === `기록이 많아 최근 ${sentDays}일만 보입니다.` && (await records.shown(".day-filter p")).startsWith(`기록 ${sentDays}일 중`) && !(await text("#panel-history .days")).includes("첫 기록"), `${sentDays} ${await notice()} ${await records.shown(".history > p")}`); await shot("history-cut-1200");

// 90일은 모두 있고 심볼·HEXA 가 빠진 날은 그보다 앞이다.
await ev(`(async () => {
    const [{ putDay }, { labelOf }] = await Promise.all(["days", "choices"].map(name => import(${MODULES} + name + ".js"))), label = await labelOf("SECRET-OCID-29");
    for (const n of [...Array(90).keys(), 149, 150]) await putDay({ label, date: new Date(Date.parse("${nexon.lastDay}") - n * ${DAY}).toISOString().slice(0, 10), received: Date.now(), character_level: 270, character_exp_rate: "45.678", final_stat: [{ stat_name: "전투력", stat_value: n > 149 ? "1000" : "1100" }], stats: [], preset_no: 1, item_equipment_preset_1: [{ item_equipment_slot: "무기", item_name: "시험 지팡이" }] });
})()`);
await go(29); await open("history"); ok("덜 받은 날이 있으면 추이를 가리킴", (await records.shown(".power-changes")).includes("2일은 심볼·HEXA 기록을 받지 않아 원인에서 빠졌을 수 있습니다. 추이의 기록 채우기로 받습니다. 추이 열기"), await records.shown(".power-changes"));
// 가장 크게 오른 날은 91째 줄이다.
await cdp("Emulation.setFocusEmulationEnabled", { enabled: true }); await click("#panel-history [data-gain]"); ok("가장 크게 오른 날을 누르면 그 줄까지 펼치고 초점을 옮김", await records.count() === 91 && await ev(`(row => document.activeElement === row && getComputedStyle(row).backgroundColor !== "rgba(0, 0, 0, 0)" && row.getBoundingClientRect().top > 0 && row.getBoundingClientRect().bottom < innerHeight)(document.querySelectorAll("#panel-history .days > li")[90])`), `${await records.count()}`); await shot("history-gain-1200"); await cdp("Emulation.setFocusEmulationEnabled", { enabled: false });
await records.range(30); ok("기간을 고르면 그 안만 보이고 요약할 것이 없으면 알림", await records.count() === 30 && await records.shown(".power-changes") === "" && await records.shown(".day-filter p") === "기록 30일 중 달라진 날 0일" && (await text("#panel-history .history")).includes("이 기간에는 같은 프리셋에서 달라진 전투력이 없습니다."), `${await records.count()} ${await records.shown(".day-filter p")}`);
await refresh(); await idle(); ok("다시 그려도 고른 기간이 남음", await records.ranged() === "30일" && await records.count() === 30, await records.ranged()); await size(360, 740); ok("기간을 골라도 360 가로 스크롤 없음", await noScroll()); await shot("history-period-360"); await size(1200, 800); await records.range(365); ok("모든 날이 든 기간은 전체와 같음", await records.shown(".day-filter p") === "기록 92일 중 달라진 날 1일" && (await records.shown(".power-changes")).includes("합계 +100")); await records.range(0);
for (const w of [1200, 360]) { await size(w, 800); await ev(`document.querySelector("#panel-history [data-action=open-growth]").scrollIntoView({ block: "center" })`); ok(`추이 열기가 있어도 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`history-to-growth-${w}`); } await size(1200, 800);
cost = await spent(async () => { await click("#panel-history [data-action=open-growth]"); await idle(); }); ok("추이 열기는 부르지 않고, 빠진 날이 드는 가장 짧은 기간을 고름", cost === "0 1" && await ev(at("growth", "시험29")) && await growth.pressed() === "1년" && (await growth.status()).includes("호출 ") && await ev(`!document.querySelector("${growth.part("fill")}").hidden && document.activeElement.id === "tab-growth"`), `${cost} ${await growth.pressed()} ${await growth.status()} ${await ev("document.activeElement.id")}`); await shot("growth-from-history-1200");
await growth.range(0); await open("history"); await click("#panel-history [data-action=open-growth]"); await idle(); ok("빠진 날이 드는 기간을 고르고 있었으면 그대로", await growth.pressed() === "전체", await growth.pressed());

// 채우는 동안과 채운 뒤
await go(24); await open("history"); await loaded(); ok("받아 둔 것이 없으면 안내만", await guide() === "저장된 과거 기록이 없습니다" && await noScroll(), await guide()); await shot("history-none-1200");
const offCenter = await ev(`(([list, guide]) => (list.top + list.bottom - guide.top - guide.bottom) / 2)([".history", ".history .guide"].map(x => document.querySelector("#panel-history " + x).getBoundingClientRect()))`); ok("빈 기록의 안내는 가운데", Math.abs(offCenter) < 10, offCenter); await size(360, 740); await shot("history-none-360", true); await size(1200, 800);
cost = await spent(async () => { await click("#panel-history [data-action=open-growth]"); await idle(); }); ok("기록이 없어도 추이 열기는 부르지 않음", cost === "0 1" && await ev(at("growth", "시험24")) && await growth.pressed() === "90일" && await growth.status() === "빈 날 90일, 호출 270건 이상", `${cost} ${await growth.pressed()} ${await growth.status()}`);
await open("growth"); await growth.range(30); await growth.press("fill"); await growth.received(2); await open("history"); const whileFilling = await records.count(), heldDay = await ev(`(button => (button.focus(), button.dataset.day))(document.querySelector("#panel-history .days > li:nth-child(2) button"))`); await until(`document.querySelector("#panel-history .day-filter p")?.textContent.startsWith("기록 30일")`, 40000); ok("채우는 동안 열면 받은 날까지, 다 채우면 저절로 모두", whileFilling >= 2 && whileFilling < 30 && await records.count() === 30 && !(await records.shown(".power-changes")).includes("원인에서 빠졌을 수"), `${whileFilling} ${await records.count()} ${await records.shown(".power-changes")}`);
ok("저절로 다시 그려도 이날 보기에 둔 초점이 남음", await ev(`document.activeElement.checkVisibility() && document.activeElement.dataset.day`) === heldDay, heldDay);
// 가장 최근 날이 빠졌으면 알리고, 누르면 그 하루만 받는다.
const lacking = {
    text: () => text("#panel-history [data-part=lacking]"),
    /** 마지막 날을 지우고 새로 연다. */
    drop: async () => {
        await ev(`(async () => { const { labelOf } = await import(${MODULES} + "choices.js"), label = await labelOf("SECRET-OCID-24"); await new Promise(resolve => { const opening = indexedDB.open("maple-dock"); opening.onsuccess = () => { const writing = opening.result.transaction("days", "readwrite"); writing.objectStore("days").delete([label, "${nexon.lastDay}"]); writing.oncomplete = () => { opening.result.close(); resolve(); }; }; }); })()`);
        await reopen(); await go(24); return spent(() => open("history"));
    },
    press: () => ev(`(() => { const button = document.querySelector("#panel-history [data-part=receive]"); button.focus(); button.click(); return button.ariaDisabled; })()`),
    done: () => until(`document.querySelectorAll("#panel-history .days:not([hidden]) > li").length === 30`, 20000),
    focused: () => ev(`document.activeElement === document.querySelector("#panel-history [data-part=receive]") && !document.activeElement.ariaDisabled`),
};
const LACKING = /^(어제|\d+년 \d+월 \d+일 \(.\)) 기록이 없습니다$/;
cost = await lacking.drop(); ok("어제 기록이 빠졌으면 부르지 않고 알림", cost === "0 1" && LACKING.test(await lacking.text()) && / 기록 받기 · 호출 3건 이상$/.test(await text("#panel-history [data-part=receive]")) && await records.count() === 29, `${cost} ${await lacking.text()}`);
for (const [w, h] of [[1200, 800], [360, 740], [320, 640]]) { await size(w, h); ok(`빠진 날을 알려도 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`history-lacking-${w}`); if (w < 700) { const tiny = await smallTargets(); ok(`어제 기록 받기 ${w} 누르는 곳 32px`, tiny === "", tiny); } } await size(1200, 800);
nexon.answers = { stat: { ...refuse("OPENAPI00010"), wait: 400 } }; const receivingState = await lacking.press(); ok("받는 동안 버튼을 끄고 알림", receivingState === "true" && await lacking.text() === "기록을 받는 중입니다", `${receivingState} ${await lacking.text()}`); await until(`document.querySelector("#panel-history [data-part=lacking]").textContent.startsWith("넥슨")`);
await idle(); ok("받지 못하면 까닭을 알리고 다시 누를 수 있음", await lacking.text() === "넥슨 점검 중입니다." && await lacking.focused() && await records.count() === 29, await lacking.text()); await shot("history-lacking-failed-1200");
// 전투력이 달라지면 그날과 앞 기록의 심볼까지다. 더 앞의 것은 부르지 않는다.
nexon.answers = { stat: { body: JSON.stringify({ final_stat: [{ stat_name: "전투력", stat_value: "200000000" }] }) } }; calledNames = await calledBy(async () => { await lacking.press(); await lacking.done(); await idle(); }); nexon.answers = {};
ok("그 하루만 받고 기록에 머묾", calledNames === "basic,item-equipment,stat,symbol-equipment,symbol-equipment" && await ev(at("history", "시험24")) && await lacking.text() === undefined && (await records.shown(".days > li")).includes("2억 "), `${calledNames} ${await lacking.text()}`);
ok("새로 생긴 줄로 초점", await ev(`document.activeElement === document.querySelector("#panel-history .days > li") && document.activeElement.querySelector("[data-day]").dataset.day === "${nexon.lastDay}"`)); await shot("history-lacking-received-1200");
await lacking.drop(); await go(25); await open("growth"); nexon.answers = { "item-equipment": { wait: 4000 } }; await growth.press("fill"); await go(24); await lacking.press(); ok("다른 캐릭터를 채우는 동안에는 받지 않고 알림", await lacking.text() === "다른 기록을 채우는 중입니다. 끝난 뒤 다시 눌러 주세요." && await lacking.focused(), await lacking.text()); await go(25); await growth.press("stop"); await growth.done(); nexon.answers = {};
await go(24); calledNames = await calledBy(async () => { await lacking.press(); await lacking.done(); await idle(); }); ok("전투력이 그대로면 적은 3건뿐", calledNames === "basic,item-equipment,stat" && await records.count() === 30, calledNames);
await cutOff("*/fragments/history"); await go(25); await open("history"); ok("서버에 닿지 못하면 알림", await notice() === UNREACHABLE, await notice()); await cutOff(); await open("symbols"); await open("history"); ok("다시 열면 열림", await notice() === "" && await guide() === "저장된 과거 기록이 없습니다", await notice());
const historyPosts = posted().filter(request => request.url.endsWith("/history")); ok("기록 조각에 이름표와 받은 때를 보내지 않음", historyPosts.length > 8 && !historyPosts.some(request => /[0-9a-f]{64}|"label"|received/.test(request.postData)));

// 달라진 스탯과 추가옵션. 데스크톱 그림(SeedHistory)과 같은 자료다. 27번은 스탯과 추가옵션을 남기기 전에 받은 줄이다.
await ev(`(async () => {
    const [{ putDay }, { shrink }, { labelOf }] = await Promise.all(["days", "records", "choices"].map(name => import(${MODULES} + name + ".js")));
    for (const [n, parts] of ${JSON.stringify(Array.from({ length: 10 }, (_, n) => [n, ["basic", "stat", "item-equipment", ...n === 1 || n === 2 ? ["symbol-equipment"] : []].map(name => [name, JSON.stringify(changeOf(name, n))])]))}) {
        const day = Object.assign({ date: new Date(Date.parse("${nexon.lastDay}") - n * ${DAY}).toISOString().slice(0, 10), received: Date.now() }, ...parts.map(([name, body]) => shrink(name, body)));
        await putDay({ ...day, label: await labelOf("SECRET-OCID-26") });
        for (const name of ["item_equipment_preset_1", "item_equipment_preset_2"]) day[name] = day[name].map(({ item_add_option, special_ring_level, ...item }) => item);
        delete day.stats;
        await putDay({ ...day, label: await labelOf("SECRET-OCID-27") });
    }
})()`);
const stats = {
    titles: () => records.shown(".days summary"),
    toggle: row => click(`#panel-history .days:not([hidden]) > li:nth-child(${row}) summary`),
    list: row => records.shown(`.days > li:nth-child(${row}) details li`),
};
const BUFF = "조회할 때 걸려 있던 버프가 섞일 수 있어, 모두 성장한 값은 아닐 수 있습니다.", OLD = "예전에 받은 기록이라 스탯과 추가옵션을 견주지 못했고, 추가옵션은 원인에서 빠졌을 수 있습니다. 추이의 기록 채우기로 다시 받으면 보입니다.";
await go(26); await open("history"); ok("달라진 스탯은 접어 둠", (await stats.titles()).startsWith("달라진 스탯 7개|달라진 스탯 3개") && await stats.list(1) === "" && !(await records.shown(".days > li")).includes(BUFF), await stats.titles()); await shot("history-stats-closed-1200");
await stats.toggle(1); await stats.toggle(2); await until(`document.querySelectorAll("#panel-history details li").length === 10`);
ok("펼치면 데스크톱 그림과 같은 스탯", await stats.list(1) === "INT 45,360 → 49,382 +4,022|LUK 4,096 → 4,108 +12|HP 106만 9200 → 107만 1600 +2,400|마력 4,380 → 4,390 +10|보스 몬스터 데미지 318% → 319% +1%p|크리티컬 데미지 85% → 82.5% -2.5%p|방어율 무시 91.8% → 91.9% +0.1%p" && await records.shown(".days details > p") === `${BUFF}|${BUFF}` && await ev(`document.querySelectorAll("#panel-history .days .loss").length`) === 1, await stats.list(1));
const secondRow = (await records.shown(".days > li")).split("|")[1]; ok("추가옵션과 특수 반지가 바뀐 것", secondRow.includes("반지1 시험 특수 반지 추가옵션 INT +30, 올스탯 +3%, 마력 +5 → INT +45, 올스탯 +3%, 마력 +5 특수 반지 레벨 3 → 4") && secondRow.includes("심볼 시험 지역 12 → 13"), secondRow);
ok("프리셋이 다르면 견주지 않은 까닭", (await records.shown(".days > li")).split("|")[3].endsWith("앞 기록과 프리셋이 달라 스탯을 견주지 않았습니다."), (await records.shown(".days > li")).split("|")[3]);
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await ev(`document.querySelector("#panel-history .scroll").scrollTop = 0; scrollTo(0, 0)`); await loaded(); ok(`달라진 스탯 ${w} 가로 스크롤 없음`, await noScroll()); if (w < 700) { const tiny = await smallTargets(); ok(`달라진 스탯 ${w} 누르는 곳 32px`, tiny === "", tiny); await shot(`history-stats-${w}`, true);
        const covered = await ev(`(() => { const bar = document.querySelector("#panel-history .experience"); return [...document.querySelectorAll("#panel-history :is(button, summary)")].filter(x => { if (!x.checkVisibility()) return false; x.focus(); return x.getBoundingClientRect().bottom > bar.getBoundingClientRect().top; }).length; })()`); ok(`초점이 경험치 바에 가리지 않음 ${w}`, covered === 0, covered); continue; }
    await ev(`document.querySelector("#panel-history .days").scrollIntoView()`); await shot(`history-stats-${w}`);
}
await size(1200, 800); await ev(`document.querySelector("#panel-history .days > li:nth-child(2) summary").focus()`); await refresh(); await idle(); ok("다시 그려도 펼친 스탯과 초점이 남음", await until(`document.querySelectorAll("#panel-history .days:not([hidden]) details[open] li").length === 10`) && await ev(`document.activeElement === document.querySelector("#panel-history .days > li:nth-child(2) summary")`), await ev("document.activeElement.outerHTML.slice(0, 80)"));
await stats.toggle(1); ok("다시 누르면 접힘", await stats.list(1) === "" && await stats.list(2) !== "");
// 두 날 비교. 처음에는 열흘 가운데 가장 앞 날과 마지막 날이다.
const twoDays = {
    toggle: () => click("#panel-history .day-compare > summary"),
    /** 몇째 칸(0 시작, 1 끝)에서 마지막 날의 며칠 앞을 고른다. */
    pick: (at, daysAgo) => ev(`(select => { select.focus(); select.selectedIndex = ${daysAgo}; select.dispatchEvent(new Event("change", { bubbles: true })); })(document.querySelectorAll("#panel-history .day-compare select")[${at}])`),
    picked: () => ev(`[...document.querySelectorAll("#panel-history .day-compare select")].map(x => x.selectedIndex).join()`),
    shown: () => records.shown(".compared"),
    status: () => text("#panel-history [data-part=compare-status]"),
    period: (from, to) => ev(`(([from, to]) => document.querySelector("#panel-history .compared > p")?.textContent === from + " → " + to)([${from}, ${to}].map(ago => (day => [day.getUTCFullYear() - 2000, day.getUTCMonth() + 1, day.getUTCDate()].join("."))(new Date(Date.parse("${nexon.lastDay}") - ago * ${DAY}))))`),
};
const isPeriod = async (from, to) => { for (let i = 0; i < 100 && !await twoDays.period(from, to); i++) await sleep(50); return twoDays.period(from, to); };
ok("두 날 비교는 접혀 있음", await twoDays.shown() === "" && await records.shown(".day-compare > summary") === "두 날 비교");
cost = await spent(async () => { await twoDays.toggle(); await isPeriod(9, 0); }); const tenDays = await twoDays.shown(); ok("펼치면 부르지 않고 처음과 마지막을 견줌", cost === "0 1" && await twoDays.picked() === "9,0" && tenDays.includes("무기 시험 지팡이 ★17 → ★19 스타포스 17 → 19") && tenDays.includes("모자") && tenDays.includes("달라진 스탯 7개") && tenDays.includes(BUFF), `${cost} ${await twoDays.picked()} ${tenDays}`);
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) { await size(w, h); await ev(`document.querySelector("#panel-history .day-compare").scrollIntoView()`); await loaded(); ok(`두 날 비교 ${w} 가로 스크롤 없음`, await noScroll()); if (w < 700) { const tiny = await smallTargets(); ok(`두 날 비교 ${w} 누르는 곳 32px`, tiny === "", tiny); } await shot(`history-between-${w}`); } await size(1200, 800);
await twoDays.pick(0, 0); ok("같은 날은 견주지 않음", await twoDays.status() === "서로 다른 두 날을 골라 주세요." && await twoDays.shown() === "", await twoDays.status()); await twoDays.pick(1, 2); ok("시작이 늦어도 이른 날부터 견줌", await isPeriod(2, 0) && await twoDays.status() === "" && await twoDays.picked() === "0,2", await twoDays.shown());
await twoDays.pick(1, 3); await isPeriod(3, 0); const otherPreset = await twoDays.shown(); ok("프리셋이 다르거나 심볼이 없으면 적음", /프리셋이 달라\(\d → \d\) 전투력과 스탯은 견주지 않았습니다\./.test(otherPreset) && otherPreset.includes("기록이 두 날 모두 없어 견주지 않았습니다.") && !otherPreset.includes("전투력 1"), otherPreset); await shot("history-between-preset-1200");
await refresh(); await idle(); ok("다시 그려도 고른 두 날과 초점이 남음", await isPeriod(3, 0) && await twoDays.picked() === "0,3" && await ev(`document.activeElement === document.querySelectorAll("#panel-history .day-compare select")[1]`), await twoDays.picked());
await cutOff("*/fragments/history-between"); await twoDays.pick(1, 5); ok("견주지 못하면 까닭만 보임", await until(`document.querySelector("#panel-history [data-part=compare-status]").textContent === ${JSON.stringify(UNREACHABLE)}`) && await twoDays.shown() === "", await twoDays.status()); await cutOff(); await twoDays.toggle(); ok("다시 누르면 접힘(두 날 비교)", await twoDays.shown() === "");

await go(27); await open("history"); const oldRows = await records.shown(".days > li"); ok("옛 줄은 비우지 않고 스탯과 추가옵션만 견주지 않음", oldRows.includes("Lv. 252 49.5% 1억 2345만 6780 +1005만 6780 (+8.9%)") && !/추가옵션|달라진 스탯/.test(oldRows) && (await records.shown(".power-changes")).includes(`8일은 ${OLD}`), await records.shown(".power-changes")); await shot("history-old-1200"); await size(360, 740); await shot("history-old-360", true); await size(1200, 800);
await open("growth"); await growth.range(30); ok("성장은 다시 받을 날과 호출 수를 적음", await growth.status() === "빈 날 20일, 스탯·추가옵션이 없는 날 8일, 호출 82건 이상", await growth.status()); await shot("growth-old-1200-again"); for (const w of [360, 320]) { await size(w, 740); ok(`다시 받을 날을 적어도 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`growth-old-${w}-again`, true); } await size(1200, 800);
const beforeAgain = nexon.calls.length; await growth.press("fill"); await until(`document.querySelector("${growth.part("progress-text")}").textContent.startsWith("스탯·추가옵션 ")`, 40000); await shot("growth-again-1200"); await growth.done(30000); await until(`document.querySelector("${growth.part("fill")}").hidden || !document.querySelector("${growth.part("status")}").textContent.includes("스탯")`);
const again = nexon.calls.slice(beforeAgain).filter(call => call.date && Date.parse(nexon.lastDay) - Date.parse(call.date) < 10 * DAY).map(call => call.name), countOf = name => again.filter(called => called === name).length; ok("견줄 날의 스탯과 장비만 다시 받음", [again.length, countOf("stat"), countOf("item-equipment"), countOf("symbol-equipment")].join() === "22,8,8,6" && !(await growth.status()).includes("스탯"), `${again} ${await growth.status()}`);
await open("history"); ok("다시 받으면 보임", (await stats.titles()).startsWith("달라진 스탯 7개|달라진 스탯 3개") && !(await records.shown(".power-changes")).includes(OLD) && (await records.shown(".days > li")).includes("추가옵션 INT +30"), await stats.titles());

// 기록의 이날 보기. 그날의 기본 정보는 이름과 길드가 지금과 다르다.
const day = {
    bar: () => ev(`(bar => bar.checkVisibility() ? bar.querySelector("span").textContent : "")(document.querySelector("#day-bar"))`),
    dateOf: row => ev(`document.querySelector("#panel-history .days > li:nth-child(${row}) .day-date").textContent + " 기록"`),
    open: async row => { await click(`#panel-history .days:not([hidden]) > li:nth-child(${row}) button`); await idle(); },
    press: async name => { await click(`#day-bar [title="${name}"]`); await idle(); },
    latest: async () => { await click("#day-bar > :last-child"); await idle(); },
    shows: page => ev(`(panel => panel.checkVisibility() ? [panel.firstElementChild.dataset.page, panel.querySelector("h2")?.textContent, panel.querySelector(".power")?.textContent].join() : "")(document.querySelector("#panel-day"))`),
    pages: () => ev(`[...document.querySelectorAll("#character .page")].filter(x => x.checkVisibility()).map(x => x.id).join()`),
};
await go(14); await open("overview"); await settled(); const today = await ev(`document.querySelector("#panel-overview").textContent`), sidebar = await text("#switcher"), latestPower = await text("#panel-overview .power");
await open("history"); await ev(`document.querySelector("#panel-history .days > li:nth-child(10)").scrollIntoView()`); await nextFrame(); const rowScroll = await ev(`document.querySelector("#panel-history .scroll").scrollTop`), tenth = await day.dateOf(10);
await ev(`{ const push = history.pushState; window.pushed = 0; history.pushState = function (...place) { pushed++; push.apply(this, place); }; }`);
await ev(`{ const read = IDBObjectStore.prototype.getAll; window.reads = 0; IDBObjectStore.prototype.getAll = function (...range) { reads++; return read.apply(this, range); }; }`);
calledNames = await calledBy(() => day.open(10)); ok("이날 보기는 그날의 기본 정보와 스탯을 받아 개요를 엶", calledNames === "basic,stat" && nexon.calls.slice(-2).every(call => call.date) && await day.bar() === tenth && await day.shows() === "overview,옛시험14,1억 540만 7402", `${calledNames} ${await day.bar()} ${await day.shows()}`);
ok("최신 값의 화면은 숨고 탭과 초점은 개요", await day.pages() === "panel-day" && await ev(`document.activeElement.id === "tab-overview" && document.activeElement.ariaSelected === "true" && document.querySelector("#panel-day").getAttribute("aria-labelledby") === "tab-overview"`), await day.pages());
ok("그날의 화면에 점검, 요약, 조회 시각이 없음", await ev(`!document.querySelector("#panel-day :is(.diagnostics, [data-summary], .fetched)")`)); ok("사이드바와 최신 값은 그대로", await text("#switcher") === sidebar && await ev(`document.querySelector("#panel-overview").textContent`) === today, await text("#switcher"));
const dayPlace = JSON.parse(await ev("JSON.stringify(history.state)")); ok("자리에는 날짜만 더 적음", Object.keys(dayPlace).join() === "screen,label,page,day" && /^\d{4}-\d\d-\d\d$/.test(dayPlace.day) && await ev("location.pathname + location.search + location.hash") === "/", JSON.stringify(dayPlace));
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); for (const page of ["overview", "equipment"]) { await open(page); await loaded(); ok(`이날 보기 ${page} ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`day-${page}-${w}`, w < 700); if (w < 700) { const tiny = await smallTargets(); ok(`이날 보기 ${page} ${w} 누르는 곳 32px`, tiny === "", tiny); } }
}
await size(1200, 800); await open("overview"); calledNames = await calledBy(() => open("equipment")); ok("받아 둔 날의 탭을 오가도 부르지 않음", calledNames === "" && await day.shows() === "equipment,옛시험14,", `${calledNames} ${await day.shows()}`);
const pushedBefore = await ev("pushed"); await ev(`document.querySelector('#day-bar [title="앞 기록"]').focus()`); calledNames = await calledBy(() => day.press("앞 기록")); ok("앞 기록은 보던 탭에 남아 그날의 것만 받음", calledNames === "basic,item-equipment" && await day.bar() === await day.dateOf(11) && (await text("#panel-day .detail:not([hidden]) h3, #panel-day .detail:not([hidden]) h2")).includes("시험 지팡이"), `${calledNames} ${await day.bar()}`);
ok("앞뒤로 옮겨도 자리가 늘지 않고 초점은 버튼에", await ev("pushed") === pushedBefore && await ev(`document.activeElement.title`) === "앞 기록"); await ev(`document.querySelector('#panel-day .choice[data-preset="2"]').click()`); calledNames = await calledBy(() => day.press("뒤 기록")); ok("받아 둔 날로 돌아오면 부르지 않음", calledNames === "" && await day.bar() === tenth, calledNames);
ok("날을 옮겨도 고른 프리셋이 남음", (await text("#panel-day .choice[aria-pressed=true]")).startsWith("프리셋 2") && (await text("#panel-day .detail:not([hidden]) h3")).includes("사냥 지팡이"), await text("#panel-day .choice[aria-pressed=true]"));
await ev(`{ const [earlier, later] = document.querySelectorAll("#day-bar .icon"); later.click(); later.click(); later.click(); }`); await idle(); ok("거듭 누르면 마지막 날만 보임", await day.bar() === await day.dateOf(7) && await ev(`document.querySelectorAll("#panel-day > *").length`) === 1 && await notice() === "", `${await day.bar()} ${await notice()}`); ok("날을 옮겨도 저장된 기록은 한 번만 읽음", await ev("reads") === 1, `${await ev("reads")}`);
calledNames = await calledBy(() => open("symbols")); ok("다른 탭은 최신 값", await day.bar() === "" && await day.pages() === "panel-symbols" && await text("#panel-symbols h2") === "시험14", await day.pages()); await settled(); cost = await spent(() => open("equipment")); ok("장비로 돌아오면 보던 날", cost === "0 0" && await day.bar() === await day.dateOf(7), `${cost} ${await day.bar()}`);
await day.latest(); ok("최신 값 보기", await day.bar() === "" && await day.pages() === "panel-equipment" && await text("#panel-equipment h2") === "시험14" && await ev(`document.activeElement.id`) === "tab-equipment", `${await day.pages()} ${await text("#panel-equipment h2")}`); await settled();
ok("최신 장비에도 그 프리셋", (await text("#panel-equipment .choice[aria-pressed=true]")).startsWith("프리셋 2"), await text("#panel-equipment .choice[aria-pressed=true]"));
cost = await spent(() => open("overview")); ok("최신 개요는 그대로", cost === "0 0" && await text("#panel-overview .power") === latestPower && await text("#switcher") === sidebar, `${cost} ${await text("#panel-overview .power")}`);
nexon.answers = { "pet-equipment": { ...refuse("OPENAPI00009"), wait: 600 } }; await click("#fetch-rest"); await sleep(50); await click("#tab-history"); await day.open(10); const dayNotice = await notice(), dayShown = await day.bar(); nexon.answers = {}; await day.latest(); ok("나머지 받기가 받지 못한 것은 지난 하루가 아니라 최신 개요에 알림", dayShown === tenth && dayNotice === "" && (await notice()).startsWith("받지 못한 자료: 펫."), `${dayShown} ${dayNotice} ${await notice()}`);
await open("history"); await ev(`document.querySelector("#panel-history .scroll").scrollTop = ${rowScroll}`); await day.open(10); const isBack = await move("back", at("history", "시험14")); ok("뒤로 가면 기록의 보던 자리", isBack && await day.bar() === "" && await ev(`document.querySelector("#panel-history .scroll").scrollTop`) === rowScroll, `${cost} ${await ev(`document.querySelector("#panel-history .scroll").scrollTop`)} ${rowScroll}`);
ok("앞으로 가면 그날", await move("forward", `document.querySelector("#panel-day")?.checkVisibility() && document.querySelector("#day-bar span").textContent === "${tenth}"`), cost);
calledNames = await calledBy(async () => { await cdp("Page.reload"); await until(`document.querySelector("#panel-day h2")?.checkVisibility()`); await idle(); }); ok("F5 로 보던 날이 다시 열림", calledNames === "basic,list,stat" && await day.bar() === tenth && await day.shows() === "overview,옛시험14,1억 540만 7402" && await text("#switcher") === sidebar, `${calledNames} ${await day.bar()} ${await day.shows()}`);
ok("F5 뒤에도 앞뒤로 옮김", await ev(`[...document.querySelectorAll("#day-bar .icon")].every(x => !x.disabled)`)); await day.latest(); ok("F5 뒤의 최신 값", await at("overview", "시험14") && await ev(at("overview", "시험14")) && await text("#panel-overview .power") === latestPower, await text("#panel-overview .power"));
await open("history"); await day.open(1); ok("마지막 날에는 뒤 기록이 없음", await ev(`[...document.querySelectorAll("#day-bar .icon")].map(x => x.disabled).join()`) === "false,true"); await open("history"); await day.open(30); ok("첫날에는 앞 기록이 없음", await ev(`[...document.querySelectorAll("#day-bar .icon")].map(x => x.disabled).join()`) === "true,false");
await open("history"); await day.open(2); await ev(`document.querySelector('#day-bar [title="뒤 기록"]').focus()`); await day.press("뒤 기록"); ok("더 갈 날이 없으면 초점은 옆 버튼으로", await day.bar() === await day.dateOf(1) && await ev(`document.activeElement.title`) === "앞 기록", await ev(`document.activeElement.outerHTML.slice(0, 80)`));
nexon.answers = Object.fromEntries(["basic", "stat", "item-equipment"].map(name => [name, { wait: 600 }]));
await open("history"); calledNames = await calledBy(async () => { await click("#panel-history .days > li:nth-child(15) button"); for (const page of ["overview", "overview", "equipment", "history", "overview"]) { await sleep(50); await click(`#tab-${page}`); } await idle(); });
ok("그날을 받는 동안 탭을 오가도 거듭 부르지 않음", calledNames === "basic,stat" && await day.bar() === await day.dateOf(15) && (await day.shows()).startsWith("overview,옛시험14,"), `${calledNames} ${await day.shows()}`);
await open("history"); calledNames = await calledBy(async () => { await click("#panel-history .days > li:nth-child(16) button"); await sleep(50); await click("#tab-equipment"); await idle(); }); ok("받는 동안 장비로 옮기면 모자란 것만 더 받음", calledNames === "basic,item-equipment,stat" && await day.shows() === "equipment,옛시험14,", `${calledNames} ${await day.shows()}`);
for (const [row, code] of [[17, "OPENAPI00009"], [18, "OPENAPI00004"]]) {
    nexon.answers = { stat: refuse(code) }; await open("history"); await day.open(row); ok(`서버에 그날의 스탯만 없어도 비어 온 것과 같음(${code})`, await text("#panel-day .guide h2") === "이날의 값은 서버가 비워 보냈습니다" && await text("#panel-day .banner h2") === "옛시험14" && await notice() === "", `${await notice()} ${await day.shows()}`);
    await open("history"); calledNames = await calledBy(() => day.open(row)); ok("다시 열어도 부르지 않음", calledNames === "", calledNames);
}
nexon.answers = { stat: { body: JSON.stringify({ final_stat: null }) } }; await open("history"); await day.open(20); ok("그날의 값이 비어 오면 안내", await text("#panel-day .guide h2") === "이날의 값은 서버가 비워 보냈습니다" && await text("#panel-day .banner h2") === "옛시험14" && await noScroll(), await day.shows()); await shot("day-empty-1200");
nexon.answers = { stat: { status: 500, body: "{}" } }; await open("history"); await day.open(21); ok("받지 못하면 알리고 최신 값을 대신 보이지 않음", await notice() !== "" && await day.pages() === "" && await day.bar() === await day.dateOf(21), `${await notice()} ${await day.pages()}`); nexon.answers = {}; calledNames = await calledBy(async () => { await refresh(); await idle(); }); ok("새로고침하면 빠진 것만 다시 받음", calledNames === "stat" && await notice() === "" && await day.shows().then(shown => shown.startsWith("overview,옛시험14,")), `${calledNames} ${await notice()} ${await day.shows()}`);
await go(15); ok("다른 캐릭터에는 최신 값", await day.bar() === "" && await day.pages() !== "panel-day", await day.pages()); await go(14); ok("돌아온 캐릭터도 최신 값", await day.bar() === "" && await ev(`!document.querySelector("#panel-day > *")`) && await text("#switcher") === sidebar, await day.pages());
const arrows = () => ev(`[...document.querySelectorAll("#day-bar .icon")].map(x => x.disabled).join()`);
await go(33); await open("growth"); await growth.range(30); await growth.press("fill"); await growth.received(2); await open("history"); await day.open(await records.count()); const firstArrows = await arrows(); await sleep(1500); await growth.press("stop"); ok("지난 하루를 보는 동안 채운 날로도 옮김", firstArrows === "true,false" && await until(`!document.querySelector('#day-bar [title="앞 기록"]').disabled`), `${firstArrows} ${await arrows()}`);
// 성장의 멈추기 버튼은 성장 탭이 보일 때만 고쳐진다.
await day.latest(); await open("growth"); await growth.done();

// 하루 횟수, 거절된 키, 키 지우기, 30일
await setCalls(970); await go(16); await open("growth"); await growth.press("fill"); await growth.done(); ok("970건이면 까닭을 알리고 멈춤", await growth.notice() === "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 채울 수 있습니다.", await growth.notice()); calledNames = await calledBy(() => open("symbols")); ok("그래도 다른 탭은 열림", calledNames === "symbol-equipment" && await ev(`!document.querySelector("#panel-symbols").hidden`), calledNames); await setCalls(0); await go(16); await open("growth");
nexon.answers = { stat: refuse("OPENAPI00010") }; await growth.press("fill"); await growth.done(); ok("점검이면 까닭을 알리고 멈춤", await growth.notice() === "넥슨 점검 중입니다. 받은 기록은 저장했고, 남은 날부터 이어서 채울 수 있습니다.", await growth.notice()); nexon.answers = {};
const keptDays = (await storedDays()).length; nexon.mode = "OPENAPI00005"; await growth.press("fill"); ok("채우다 키가 거절되면 입력으로 가고 기록은 남음", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.includes("올바르지")`) && keptDays > 100 && (await storedDays()).length === keptDays, `${keptDays}`); nexon.mode = "ok";
await ev(`new Promise(resolve => { const opening = indexedDB.open("maple-dock"); opening.onsuccess = () => { const store = opening.result.transaction("days", "readwrite").objectStore("days"); store.getAll().onsuccess = ({ target }) => target.result.slice(0, 10).forEach(day => store.put({ ...day, received: day.received - 31 * ${DAY} })); store.transaction.oncomplete = () => { opening.result.close(); resolve(); }; }; })`);
await cdp("Page.reload"); await until("document.readyState === 'complete'"); await sleep(300); ok("키가 없어도 열면 30일이 지난 줄이 사라짐", (await storedDays()).length === keptDays - 10, `${(await storedDays()).length}`);
await submit(KEY); await until(`${screen} === "character"`); await idle(); await go(17); await open("growth"); await growth.press("fill"); await growth.received(1); await forget(); await sleep(1000); const erasedCalls = nexon.calls.length; await sleep(800);
ok("채우는 중에 키를 지우면 멎고 기록이 모두 지워짐", nexon.calls.length === erasedCalls && (await storedDays()).length === 0 && await ev(`!document.querySelector("#panel-growth *")`), `${(await storedDays()).length}`);
// 성장을 열지 않아 growth.js 가 없어도 멈춘다.
await submit(KEY); await until(`${screen} === "character"`); await seedDays(24, 1); await lacking.drop(); nexon.answers = { stat: { wait: 600 } }; const lackingState = await lacking.press(); await sleep(100); await forget(); await sleep(1500); nexon.answers = {};
ok("기록 탭에서 받는 중에 키를 지워도 멎고 남지 않음", lackingState === "true" && (await storedDays()).length === 0 && await ev(`${screen} === "key-setup" && !performance.getEntriesByType("resource").some(x => x.name.endsWith("/growth.js"))`), `${lackingState} ${(await storedDays()).length}`);
await submit(KEY); await until(`${screen} === "character"`); await cutOff("*/days.js"); await reopen(); await forget();
const NOT_ERASED = `document.querySelector("#key-error").textContent === "날짜별 기록을 지우지 못했습니다. 키를 다시 넣고 한 번 더 지워 주세요."`; ok("날짜별 기록을 지우지 못하면 알림", await until(NOT_ERASED) && await ev("sessionStorage.length === 0")); await cutOff();

// 저장소를 여는 데 실패하면(window.failing 번) 다음에 다시 연다. 새로 연 화면의 첫 번은 30일이 지난 줄을 지우려고 여는 것이다.
await submit(KEY); await until(`${screen} === "character"`); await seedDays(20, 1);
const failing = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `{ window.failing = 1; const { open } = IDBFactory.prototype; IDBFactory.prototype.open = function (...values) { if (window.failing === 0) return open.apply(this, values); window.failing--; const request = { error: new DOMException("열지 못함", "UnknownError") }; setTimeout(() => request.onerror()); return request; }; }` });
await reopen(); await until("window.failing === 0"); await go(20); await open("growth"); ok("한 번 열지 못했어도 저장된 날을 읽음", (await growth.status()).startsWith("빈 날 60일"), await growth.status());
await reopen(); await until("window.failing === 0"); await ev("void (window.failing = 1)"); await forget(); const isTold = await until(NOT_ERASED); await ev("void (window.failing = 0)"); ok("열지 못해 지우지 못하면 알림", isTold && (await storedDays()).length === 30, `${(await storedDays()).length}`);
await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier: failing.identifier }); await submit(KEY); await until(`${screen} === "character"`); await forget(); await sleep(300); ok("다시 지우면 지워짐", (await storedDays()).length === 0 && await text("#key-error") === "", await text("#key-error"));
// 전체 기간을 모두 받은 뒤에도 본문이 상한 안이다.
await submit(KEY); await until(`${screen} === "character"`); await go(21); await open("growth");
const whole = await ev(`(async () => {
    const [{ putDay }, { labelOf }] = await Promise.all(["days", "choices"].map(name => import(${MODULES} + name + ".js"))), label = await labelOf("SECRET-OCID-21"), dates = document.querySelector("#panel-growth [data-days]").dataset.days.split(",");
    for (const [n, date] of dates.entries()) await putDay({ label, date, received: Date.now(), character_level: 270, character_exp_rate: "45.678", final_stat: [{ stat_name: "전투력", stat_value: String(123456789 + n) }], stats: [], preset_no: 1, symbol: [], character_hexa_core_equipment: [], character_hexa_stat_core: [] });
    return dates.length;
})()`);
await reopen(); await go(21); await open("growth"); await growth.range(0); const wholeBody = posted().findLast(request => request.url.endsWith("/growth")); console.log(`     전체 ${whole}일의 성장 본문 ${Math.round(wholeBody.postData.length / 1024)}K자`);
ok("전체 기간의 기록을 압축해 보내 모두 그림", whole > 1000 && JSON.parse(wholeBody.postData).days.length === whole && wholeBody.headers["Content-Encoding"] === "gzip" && await growth.status() === "이 기간의 기록이 모두 있습니다." && await notice() === "", `${whole} ${await growth.status()} ${await notice()}`); await forget();
// 다음 레벨 예상. 285레벨에서 21일은 1%p, 마지막 7일은 2%p 씩 올랐다.
await submit(KEY); await until(`${screen} === "character"`); await go(11); await open("growth");
const seedLevels = (count, from) => ev(`(async () => {
    const [{ putDay }, { labelOf }] = await Promise.all(["days", "choices"].map(name => import(${MODULES} + name + ".js"))), label = await labelOf("SECRET-OCID-11");
    for (let n = ${from}; n < ${count}; n++) { const at = 28 - n; await putDay({ label, date: new Date(Date.parse("${nexon.lastDay}") - n * ${DAY}).toISOString().slice(0, 10), received: Date.now(), character_level: 285, character_exp_rate: (10 + Math.min(at, 21) + Math.max(at - 21, 0) * 2) + ".000", final_stat: [{ stat_name: "전투력", stat_value: "98000000" }], stats: [], preset_no: 1, symbol: [], character_hexa_core_equipment: [], character_hexa_stat_core: [] }); }
})()`);
const forecast = () => ev(`[...document.querySelectorAll("#panel-growth p.muted.number")].filter(x => x.checkVisibility()).map(x => x.textContent).join("|")`);
await seedLevels(7, 0); await reopen(); await go(11); await open("growth"); ok("7일치로는 다음 레벨을 예상하지 않음", (await growth.summaries()) !== "" && await forecast() === "", await forecast());
await seedLevels(29, 7); await reopen(); await go(11); await open("growth");
for (const days of [30, 365, 0, 90]) { await growth.range(days); ok(`다음 레벨 예상은 기간 ${days} 에서도 같음`, await forecast() === "최근 속도면 28~44일 뒤 Lv.286", await forecast()); }
for (const [w, h] of [[1200, 800], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await loaded(); ok(`다음 레벨 예상 ${w} 한 줄`, await noScroll() && await ev(`(x => x.getBoundingClientRect().height < 24 && x.scrollWidth <= x.clientWidth)([...document.querySelectorAll("#panel-growth p.muted.number")].find(x => x.checkVisibility()))`)); await shot(`growth-forecast-${w}`, w < 700);
}
await size(1200, 800); await forget();
await submit(KEY); await until(`${screen} === "character"`); await reopen(); await go(20); await open("growth"); await cdp("Storage.clearDataForOrigin", { origin: BASE, storageTypes: "indexeddb" }); await sleep(200); await go(21); await open("growth"); ok("사이트 데이터를 지워도 성장이 열림", await growth.status() === "빈 날 90일, 호출 270건 이상" && await notice() === "", `${await growth.status()} ${await notice()}`);
ok("다른 창이 같은 날에 더해 둔 것은 남김", await ev(`(async () => { const { putDay, readDay } = await import(${MODULES} + "days.js"), day = { label: "시험", date: "2026-12-20", received: Date.now() }; await putDay({ ...day, symbol: [] }); await putDay({ ...day, character_level: 270 }); const saved = await readDay(day.label, day.date); return saved.symbol.length === 0 && saved.character_level === 270; })()`));
await ev(`import(${MODULES} + "days.js").then(({ putDay }) => Promise.all([1, -1].map(days => putDay({ label: "시험", date: "2026-12-1" + (days + 1), received: Date.now() + days * ${DAY}, character_level: 270 }))))`); await reopen(); await sleep(300); ok("받은 때가 앞날인 줄은 열 때 지움", (await storedDays()).map(day => day.date).join() === "2026-12-10,2026-12-20", (await storedDays()).map(day => day.date).join());

// 전날 기록은 02:00 부터 나온다. 다음 날 00:30 에 열고 01:59 와 02:00 뒤에 다시 연다.
const clock = await ev("window.name"); await later(await ev("(24.5 * 3600000 - (Date.now() + 9 * 3600000) % 86400000) / 60000")); await go(20); await open("growth"); await open("symbols"); await settled(); await later(89);
cost = await spent(() => open("growth")); ok("02:00 전에는 다시 읽지 않음", cost === "0 0", cost); await open("symbols"); await later(1); cost = await spent(() => open("growth")); ok("02:00 이 지나면 다시 읽음", cost === "0 1", cost); await ev(`void (window.name = "${clock}")`); await reopen();
await forget();

// 저장소를 쓰지 못하면 이 창에만 두고 알린다. 서버에 없는 날은 건너뛴다.
const noDatabase = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `Object.defineProperty(window, "indexedDB", { get() { throw new DOMException("막힘", "SecurityError"); } });` }); await submit(KEY); await until(`${screen} === "character"`); await reopen(); await go(18); await open("growth"); await growth.range(30); await growth.press("fill"); await growth.received(1); await growth.press("stop"); await growth.done(); ok("저장하지 못하면 알림", await growth.notice() === "멈췄습니다. 다시 누르면 남은 날부터 이어집니다. 이 브라우저에 기록을 저장하지 못했습니다. 창을 닫으면 사라집니다." && /^빈 날 2[0-9]일/.test(await growth.status()), `${await growth.notice()} ${await growth.status()}`);
await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier: noDatabase.identifier }); await setCalls(0);
const growthPosts = posted().filter(request => request.url.endsWith("/growth")); ok("성장 조각에 이름표와 장비를 보내지 않음", growthPosts.length > 5 && !growthPosts.some(request => /[0-9a-f]{64}|item_name|"label"|received/.test(request.postData)));
await click("#switcher"); await click('#worlds [data-world=""]');

// 강화 통계. 계정의 이력이라 캐릭터와 상관없고, 누르기 전에는 부르지 않는다.
nexon.lastDay = await ev("new Date(Date.now() + (9 - 2 - 24) * 3600000).toISOString().slice(0, 10)");
const history = {
    status: () => text("#enhancement [data-part=status]"),
    notice: () => text("#enhancement [data-part=notice]"),
    done: ms => until(`document.querySelector("#enhancement [data-part=fetching]").hidden`, ms),
    /** 사람이 누른 것처럼 초점도 옮긴다. */
    press: name => ev(`(() => { const button = document.querySelector("#enhancement [data-part=${name}]"); button.focus(); button.click(); })()`),
    more: name => ev(`(() => { const button = document.querySelector("#enhancement [data-more=${name}]"); button.focus(); button.click(); })()`),
    fetch: () => history.press("fetch"),
    received: count => until(`document.querySelector("#enhancement progress").value >= ${count}`, 20000),
    pick: name => ev(`(() => { const list = document.querySelector("#enhancement select"); list.selectedIndex = [...list.options].findIndex(x => x.text === "${name}"); list.dispatchEvent(new Event("change", { bubbles: true })); })()`),
    totals: () => ev(`[...document.querySelectorAll("#enhancement .enhancement-totals > div")].map(x => [...x.children].slice(1).map(y => y.textContent).join(" ")).join("|")`),
    rows: name => ev(`[...document.querySelectorAll("#enhancement [data-rows=${name}] tr")].map(x => [...x.children].map(y => y.textContent).join(" ")).join("|")`),
    bars: () => ev(`[...document.querySelectorAll(".day-bars li")].map(x => [...x.querySelectorAll("i")].map(y => Math.round(y.getBoundingClientRect().height)).join("+")).join()`),
};
const focused = selector => ev(`document.activeElement === document.querySelector("#enhancement ${selector}")`);
const showEnhancement = async () => { await click("#open-enhancement"); await until(`document.activeElement === document.querySelector("#enhancement h2")`); };
await settled(); cost = await spent(showEnhancement);
ok("강화 통계를 여는 것만으로는 부르지 않음", cost === "0 0" && await ev(`${screen} === "enhancement"`) && await focused("h2") && await guide() === "받아 둔 강화 이력이 없습니다" && await history.status() === "호출 21건 이상", `${cost} ${await guide()} ${await history.status()}`);
ok("도구 줄만 골라짐", await ev(`[...document.querySelectorAll("aside [aria-current]")].map(x => x.id).join()`) === "open-enhancement"); await loaded(); await shot("enhancement-none-1200");
const firstDay = nexon.calls.length, postsBefore = posted().length; await history.fetch();
ok("이력을 받는 동안에는 누르라는 안내가 없음", await guide() === "", await guide());
ok("받는 동안 멈추기로 초점", await focused("[data-part=stop]") && await ev(`document.querySelector("#enhancement progress").max`) === 21 && (await text("#enhancement [data-part=progress-text]")).endsWith(" / 21건")); await history.received(4); await shot("enhancement-fetching-1200"); await history.done(15000);
const week = nexon.calls.slice(firstDay); ok("7일 21건을 최근 날부터", week.length === 21 && [0, 3, 6, 9, 12, 15, 18].every((at, n) => week.slice(at, at + 3).map(call => call.name).sort().join() === "cube,potential,starforce" && week.slice(at, at + 3).every(call => Date.parse(nexon.lastDay) - Date.parse(call.date) === n * DAY)), JSON.stringify(week.map(call => [call.name, call.date])));
ok("이력도 1150ms 에 다섯 건까지", week.every((call, i) => !week[i + 5] || week[i + 5].at - call.at > 1000)); ok("이력을 우리 서버로 보내지 않음", posted().length === postsBefore);
ok("다 받으면 고른 기간으로 초점", await history.status() === "이 기간의 이력이 모두 있습니다." && await focused("[data-days='7']") && await ev(`document.querySelector("#enhancement [data-part=fetch]").hidden`), await history.status());
ok("숫자 넷이 데스크톱 그림과 같음", await history.totals() === "47 성공 27회 · 57.4%|1 시도의 2.1%|25 등급 상승 2회|5 7일 중", await history.totals());
ok("표가 데스크톱 그림과 같음", await history.rows("starforce") === "18 → 19성 2 1보통 0~1 50.0% 1보통 0~1|17 → 18성 20 10보통 0~7 50.0% 0보통 0~4|16 → 17성 6 2보통 0~4 33.3% 0보통 0~1|15 → 16성 7 6보통 0~5 85.7% 0보통 0~1|14 → 15성 4 2 50.0% 0|13 → 14성 4 4 100.0% 0|12 → 13성 4 2 50.0% 0" && await history.rows("potential") === "블랙 큐브유니크에서 18 1보통 0~2 5.6%|화이트 에디셔널 큐브에픽에서 7 1보통 0~1 14.3%", `${await history.rows("starforce")} / ${await history.rows("potential")}`);
const usedOn = daysAgo => new Date(Date.parse(nexon.lastDay) - daysAgo * DAY).toISOString().slice(2, 10).split("-").map(Number).join("."), gearOfOne = `시험 모자시험하나 · 잠재 유니크  12 ${usedOn(1)}|이름이 조금 긴 시험 장갑시험하나 · 잠재 유니크  6 ${usedOn(1)}`, gearOfTwo = `시험 무기시험둘 · 에디셔널 에픽  7 ${usedOn(3)}`;
ok("장비별 표가 데스크톱 그림과 같음", await history.rows("gear") === `${gearOfOne}|${gearOfTwo}` && await text("#enhancement [data-more=gear]") === "", await history.rows("gear"));
ok("장비별 스타포스", await history.rows("star-gear") === `시험 모자시험하나 38 1 18성 · ${usedOn(0)}|시험 모자시험둘 9 0 16성 · ${usedOn(2)}`, await history.rows("star-gear"));
ok("등급 상승 보장에 쌓은 횟수", await history.rows("guarantees") === `블랙 큐브시험하나 · 유니크에서 12 107 ${usedOn(1)}|화이트 에디셔널 큐브시험둘 · 에픽에서 7 76 ${usedOn(3)}`, await history.rows("guarantees"));
ok("보통의 근거를 적음", (await text("#enhancement [data-part=usual-note]")).startsWith("보통은 넥슨이 공개한 확률로") && await ev(`document.querySelector("#enhancement [data-part=usual-note]").checkVisibility()`));
ok("이름은 본문 서체, 숫자는 숫자 서체", await ev(`[".potential-table", ".owner-table"].every(x => { const [name, count] = [...document.querySelector(x + " tbody tr").children].map(y => getComputedStyle(y).fontFamily); return name === getComputedStyle(document.body).fontFamily && count !== name; })`));
await forced(true); ok("강제 색에서도 막대와 색 표시가 제 색", await ev(`[...document.querySelectorAll(".day-bars i, .rate-bar, #enhancement progress")].every(x => getComputedStyle(x).forcedColorAdjust === "none") && getComputedStyle(document.querySelector(".legend span"), "::before").forcedColorAdjust === "none"`)); await shot("enhancement-forced-1200"); await forced(false);
ok("날마다의 막대. 쉰 날은 0", await history.bars() === "0+0,0+56,0+0,18+0,0+23,46+0,0+41", await history.bars());
// 막대를 누르면 그날만 본다.
const oneDay = {
    row: () => ev(`(row => row.hidden ? "" : row.innerText.replace(/\\s+/g, " ").trim())(document.querySelector("#enhancement .day-axis + div"))`),
    text: daysAgo => { const day = new Date(Date.parse(nexon.lastDay) - daysAgo * DAY); return `${day.getUTCMonth() + 1}월 ${day.getUTCDate()}일만 보는 중`; },
    press: async (at, dx = 0) => { const [x, y] = await ev(`(bar => { bar.scrollIntoView({ block: "center" }); const r = bar.getBoundingClientRect(); return [r.left + r.width / 2 + ${dx}, r.top + 20]; })(document.querySelectorAll(".day-bars li")[${at}])`); for (const type of ["mousePressed", "mouseReleased"]) await cdp("Input.dispatchMouseEvent", { type, x, y, button: "left", clickCount: 1 }); },
    step: name => ev(`(button => (button.focus(), button.click()))(document.querySelector('#enhancement [aria-label="${name}"]'))`),
    focused: () => ev(`document.activeElement.textContent || document.activeElement.ariaLabel`),
};
const wholeTotals = await history.totals(), wholeBars = await history.bars(); cost = await spent(() => oneDay.press(4)); ok("막대를 누르면 그날의 숫자만", cost === "0 0" && await oneDay.row() === `${oneDay.text(2)} 기간 전체로` && await ev(`[...document.querySelectorAll("#enhancement .enhancement-totals > div")].filter(x => x.checkVisibility()).map(x => x.children[1].textContent).join()`) === "9,0,0" && await history.bars() === wholeBars, `${cost} ${await oneDay.row()} ${await history.totals()} ${await history.bars()}`);
ok("그날의 별과 그날의 표만", await history.rows("star-gear") === "시험 모자시험둘 9 0 -" && await history.rows("gear") === "" && await ev(`["gear", "guarantees", "characters"].every(x => document.querySelector("#enhancement [data-part=" + x + "]").hidden) && document.querySelector("#enhancement .star-gear-table th:last-child").textContent === "별" && document.querySelectorAll(".day-bars [aria-pressed=true]").length === 1`), await history.rows("star-gear")); await shot("enhancement-day-1200");
await oneDay.step("앞서 강화한 날"); ok("앞서 강화한 날로 옮기고 초점은 남음", (await oneDay.row()).startsWith(oneDay.text(3)) && await oneDay.focused() === "앞서 강화한 날" && (await history.rows("potential")).startsWith("화이트"), await oneDay.row()); await oneDay.step("앞서 강화한 날"); await oneDay.step("앞서 강화한 날"); ok("더 없으면 그대로", (await oneDay.row()).startsWith(oneDay.text(5)) && await ev(`document.activeElement.ariaDisabled === "true"`), await oneDay.row());
await history.pick("시험둘"); ok("그날 강화하지 않은 캐릭터를 고르면 기간 전체", await oneDay.row() === "" && (await history.totals()).startsWith("9 "), `${await oneDay.row()} ${await history.totals()}`); await history.pick("모든 캐릭터");
for (const w of [360, 320]) { await size(w, 740); await oneDay.press(6); ok(`하루만 보아도 ${w} 가로 스크롤 없음`, (await oneDay.row()).startsWith(oneDay.text(0)) && await noScroll() && await smallTargets() === "", `${await oneDay.row()} ${await smallTargets()}`); await shot(`enhancement-day-${w}`, true); await oneDay.press(6); ok(`다시 누르면 기간 전체 ${w}`, await oneDay.row() === "" && await history.totals() === wholeTotals); } await size(1200, 800);
await oneDay.press(0); ok("강화하지 않은 날은 고르지 않음", await oneDay.row() === "", await oneDay.row());
await ev(`document.querySelector(".day-bars [tabindex='0']").focus()`); await press("ArrowLeft", "ArrowLeft", 37); await press("Enter", "Enter", 13, "\r"); ok("화살표와 Enter 로 고르고 초점이 남음", (await oneDay.row()).startsWith(oneDay.text(1)) && (await oneDay.focused()).includes("큐브·재설정 18회"), `${await oneDay.row()} ${await oneDay.focused()}`); await shot("enhancement-day-focus-1200"); { const late = await leaning(); ok("하루만 보는 줄도 character.css 없이 같음", late === "", late); }
await click("#enhancement [data-days='30']"); ok("기간을 바꿔도 그날이 있으면 남음", (await oneDay.row()).startsWith(oneDay.text(1))); await click("#enhancement [data-days='7']"); await ev(`(button => (button.focus(), button.click()))(document.querySelector("#enhancement .day-axis + div > button:last-child"))`); ok("기간 전체로 돌아가면 그날의 막대로 초점", await oneDay.row() === "" && await history.totals() === wholeTotals && (await oneDay.focused()).includes("큐브·재설정 18회"), `${await oneDay.row()} ${await oneDay.focused()}`); await ev("document.activeElement.blur()");
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await ev(`document.querySelector("#enhancement .tool-body").scrollTop = 0; scrollTo(0, 0)`); ok(`강화 통계 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`enhancement-${w}`, w < 700);
    if (w === 1200 || w === 360) { const late = await leaning(); ok(`강화 통계 ${w} 는 character.css 없이도 같음`, late === "", late); }
    ok(`강화 통계 ${w} 마지막 시도의 별과 날짜를 나눌지`, await ev(`[...document.querySelectorAll("#enhancement [data-rows=star-gear] td:last-child")].map(x => { const [star, day] = [...x.querySelectorAll("[data-text]")].map(y => y.getBoundingClientRect()); return day.top >= star.bottom - 4; }).join()`) === (w < 400 ? "true,true" : "false,false"));
    ok(`강화 통계 ${w} 표를 나란히 둘지`, await ev(`(() => { const [a, b] = [...document.querySelectorAll(".enhancement-tables > section")].map(x => x.getBoundingClientRect().top); return a === b; })()`) === (w === 1200));
    if (w < 700) { const tiny = await smallTargets(); ok(`강화 통계 ${w} 누르는 곳 32px`, tiny === "" && await ev(`document.querySelector("#enhancement select").offsetHeight`) >= 32, tiny); }
    if (w < 700) { const broken = await ev(`(() => { const top = (node, at) => { const range = document.createRange(); range.setStart(node, at); range.setEnd(node, at + 1); return range.getBoundingClientRect().top; }; return [...[...document.querySelectorAll(".potential-table tbody th span:first-child")].flatMap(({ firstChild }) => [...firstChild.data.matchAll(/\\S+/g)].filter(({ 0: word, index }) => top(firstChild, index) !== top(firstChild, index + word.length - 1)).map(([word]) => word)), ...[...document.querySelectorAll(".owner-table tbody th")].filter(x => x.scrollWidth > x.clientWidth).map(x => x.textContent)].join(); })()`); ok(`강화 통계 ${w} 이름이 끊기거나 잘리지 않음`, broken === "", broken); }
}
// 휴대폰에서 글자를 키우거나 세 자리 범위가 와도 숫자 가운데서 줄이 바뀌지 않는다. 107 이 10 과 7 로 나뉘면 10 으로 읽힌다.
const splitNumbers = () => ev(`(() => { const top = (node, at) => { const range = document.createRange(); range.setStart(node, at); range.setEnd(node, at + 1); return range.getBoundingClientRect().top; }, walker = document.createTreeWalker(document.querySelector("#enhancement [data-part=statistics]"), NodeFilter.SHOW_TEXT), split = []; let seen = 0; while (walker.nextNode()) { const node = walker.currentNode; if (node.parentElement.checkVisibility()) for (const { 0: number, index } of node.data.matchAll(/\\d[\\d,.]*[\\d%]/g)) { seen++; if (Math.abs(top(node, index) - top(node, index + number.length - 1)) > 4) split.push(number); } } return seen > 50 ? split.join() : "센 숫자 " + seen; })()`);
/** 카드의 오른쪽 끝을 넘는 표와 그 폭. */
const wideTables = () => ev(`[...document.querySelectorAll("#enhancement .panel table")].filter(x => x.checkVisibility()).map(x => [x.classList[1], Math.round(x.getBoundingClientRect().right - x.closest(".panel").getBoundingClientRect().right)]).filter(([, over]) => over > 0).join(" ")`);
const enlarge = percent => ev(`void document.documentElement.style.setProperty("text-size-adjust", "${percent}%")`);
const breaks = await ev(`[...document.querySelectorAll("#enhancement .usual")].filter(x => x.textContent).map(x => x.innerHTML.replace(/\\d+/g, "0")).filter((x, i, all) => all.indexOf(x) === i).join()`); ok("범위는 ~ 뒤에서만 줄을 바꿀 수 있음", breaks === "보통 <span>0~<wbr>0</span>", breaks);
await ev(`for (const { firstChild, lastChild } of document.querySelectorAll(".starforce-table tbody tr:first-child .usual span")) [firstChild.data, lastChild.data] = ["108~", "144"]`);
for (const [w, percent] of [[360, 100], [360, 110], [360, 150], [360, 175], [360, 200], [320, 100], [320, 150]]) { await size(w, 740); await enlarge(percent); await sleep(100); const split = await splitNumbers(); ok(`강화 통계 ${w} 글자 ${percent}% 에서 숫자가 나뉘지 않음`, split === "" && await noScroll(), split); if (w === 360 && percent === 100) ok("휴대폰에서도 세 자리 범위가 한 줄", await ev(`[...document.querySelectorAll("#enhancement .usual span")].every(x => x.getBoundingClientRect().height < 1.8 * parseFloat(getComputedStyle(x).fontSize))`)); const wide = await wideTables(); ok(`강화 통계 ${w} 글자 ${percent}% 에서 표가 카드를 넘지 않음`, wide === "", wide); await shot(`enhancement-${w}-${percent}`, true); }
await enlarge(100); await size(1200, 800); await click("#enhancement [data-days='7']");
await size(1200, 520); ok("문서는 밀리지 않음(강화 통계)", await ev("document.documentElement.scrollHeight <= innerHeight")); await ev(`document.querySelector("#enhancement .tool-body").scrollTop = 9999`); await shot("enhancement-1200-down"); await size(1200, 800);
const owners = await history.rows("characters"); cost = await spent(() => history.pick("시험둘")); ok("캐릭터를 고르면 그 캐릭터의 수, 캐릭터별은 전체", cost === "0 0" && await history.totals() === "9 성공 5회 · 55.6%|0 시도의 0.0%|7 등급 상승 1회|2 7일 중" && owners === "시험하나 38 1 18|시험둘 9 0 7" && await history.rows("characters") === owners, `${await history.totals()} ${owners}`); ok("장비별은 고른 캐릭터의 것만", await history.rows("gear") === gearOfTwo, await history.rows("gear"));

// 소울 잠재능력은 켠 때만 받고, 끄면 부르지 않되 받은 것은 남는다.
const soulChoice = () => ev(`(() => { const box = document.querySelector("#enhancement [data-part=soul]"); return [box.checked, box.ariaDisabled, JSON.parse(localStorage.choices ?? "{}").includesSoul === true].join(); })()`);
await history.pick("모든 캐릭터"); ok("소울 잠재능력은 처음에 꺼져 있음", await soulChoice() === "false,false,false" && await ev(`document.querySelector("#enhancement [data-part=soul]").checkVisibility()`), await soulChoice());
cost = await spent(() => history.press("soul")); ok("켜면 받은 날에는 그것만 더 듦", cost === "0 0" && await history.status() === "호출 7건 이상" && await soulChoice() === "true,false,true", `${cost} ${await history.status()} ${await soulChoice()}`);
const soulFrom = nexon.calls.length; nexon.answers = { "soul-potential": { wait: 300 } }; await history.fetch(); await history.press("soul"); ok("받는 동안에는 바뀌지 않고 초점은 남음", await soulChoice() === "true,true,true" && await focused("[data-part=soul]"), await soulChoice()); await history.done(15000); nexon.answers = {};
const souls = nexon.calls.slice(soulFrom); ok("소울 잠재능력 7건을 최근 날부터", souls.length === 7 && souls.every((call, n) => call.name === "soul-potential" && Date.parse(nexon.lastDay) - Date.parse(call.date) === n * DAY), JSON.stringify(souls.map(call => [call.name, call.date])));
ok("성공이고 등급도 오른 것만 셈", await history.rows("potential") === "블랙 큐브유니크에서 18 1보통 0~2 5.6%|화이트 에디셔널 큐브에픽에서 7 1보통 0~1 14.3%|소울 잠재능력 재설정에픽에서 4 1 25.0%" && (await history.rows("gear")).includes("시험 무기시험하나 · 소울 유니크"), `${await history.rows("potential")} / ${await history.rows("gear")}`);
ok("모르는 결과는 온 글 그대로", (await text("#enhancement [data-part=unknown]")).endsWith(" 받은 글: 모르는 결과 2회"), await text("#enhancement [data-part=unknown]"));
for (const w of [1200, 360, 320]) { await size(w, 800); ok(`소울 잠재능력까지 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`enhancement-soul-${w}`, w < 700); if (w < 700) { const tiny = await smallTargets(); ok(`고르는 칸 ${w} 누르는 곳 32px`, tiny === "", tiny); } } await size(1200, 800);
await ev(`(() => { const other = window.open("/notices"), saved = JSON.parse(localStorage.choices); other.localStorage.setItem("choices", JSON.stringify({ ...saved, includesSoul: false })); other.close(); })()`); ok("다른 창에서 끈 것을 따라감", await until(`!document.querySelector("#enhancement [data-part=soul]").checked`));
await history.press("soul"); await history.press("soul"); ok("꺼도 받은 것은 남음", await soulChoice() === "false,false,false" && await history.status() === "이 기간의 이력이 모두 있습니다." && (await history.rows("potential")).endsWith("소울 잠재능력 재설정에픽에서 4 1 25.0%") && nexon.calls.length === soulFrom + 7, `${await soulChoice()} ${await history.status()}`);

// 30일을 받다가 다른 화면에 다녀오고, 멈췄다가 이어 받는다.
await history.pick("모든 캐릭터"); cost = await spent(() => click("#enhancement [data-days='30']")); ok("30일은 69건 더", cost === "0 0" && await history.status() === "호출 69건 이상", await history.status());
const month = nexon.calls.length, monthly = () => nexon.calls.slice(month).filter(call => call.date).length; await history.fetch(); await history.received(3);
const asked = Date.now(); ok("받는 중에도 캐릭터가 열림", await go(24) && Date.now() - asked < 3000 && await ev(`!document.querySelector("#open-enhancement").ariaCurrent`), `${Date.now() - asked}ms`); await open("equipment"); ok("다른 탭도 열림", await ev(`!document.querySelector("#panel-equipment").hidden`));
const away = monthly(); await sleep(1500); ok("다른 화면에서도 이어서 받음", monthly() > away); await showEnhancement(); await history.press("stop"); await history.done();
const kept = 69 - Number((await history.status()).match(/\d+/)?.[0]); ok("멈추면 받은 데까지 남음", (await history.notice()).startsWith("멈췄습니다.") && kept >= 6 && kept < 69 && monthly() - kept <= 3 && await focused("[data-part=fetch]"), `${await history.notice()} ${kept} ${monthly()}`); await shot("enhancement-stopped-1200");
const stopped = monthly(); await sleep(800); ok("멈춘 뒤에는 부르지 않음", monthly() === stopped); await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); ok("불러오기를 눌러도 화면 그대로", await ev(`${screen} === "enhancement"`));
await history.fetch(); ok("이어 받으면 남은 것만", await history.done(30000) && monthly() - stopped === 69 - kept && await history.notice() === "", `${monthly() - stopped} ${69 - kept}`);
ok("주문서로 올린 것은 뺌", await text("#enhancement [data-part=scroll-notice]") === "주문서나 특수 재화를 쓴 1회는 표에서 뺐습니다." && (await history.totals()).startsWith("48 ") && (await history.rows("characters")).endsWith("|시험셋 1 0 0"), await history.totals());
await size(360, 740); await oneDay.press(9); ok("이어지는 시도는 그날의 처음과 마지막 별", await history.rows("star-gear") === "시험 모자시험셋 1 0 10성 → 17성" && await noScroll(), await history.rows("star-gear")); await shot("enhancement-day-stars-360", true); await oneDay.press(9); await size(1200, 800);
await click("#enhancement [data-days='90']"); ok("90일은 180건 더", await history.status() === "호출 180건 이상" && await ev(`document.querySelectorAll(".day-bars li").length`) === 90); await size(360, 740); ok("90일 막대도 360 에 들어감", await noScroll() && await ev(`Math.min(...[...document.querySelectorAll(".day-bars i")].map(x => x.getBoundingClientRect().width)) > 2`)); await shot("enhancement-90-360", true); await oneDay.press(83, 2); ok("90일의 좁은 칸은 가까운 날을 눌러도 됨", (await oneDay.row()).startsWith(oneDay.text(5)), await oneDay.row()); await shot("enhancement-90-day-360", true); await oneDay.press(84); ok("그 날을 다시 누르면 기간 전체", await oneDay.row() === "", await oneDay.row()); await size(1200, 800);
const barTips = () => ev(`[...document.querySelectorAll(".day-bars li")].map(x => (x.classList.contains("unreceived") ? "- " : "") + x.title.split(" · ").slice(1).join(" · "))`);
let tips = await barTips(); ok("받지 않은 날을 강화하지 않은 날이라고 하지 않음", / 90일 중 30일 받음$/.test(await history.totals()) && await text("#enhancement [data-part=unreceived]") === "받지 않은 날 60일" && tips.slice(0, 60).every(tip => tip === "- 받지 않음") && tips.slice(60).every(tip => !tip.includes("받지 않음")) && tips.slice(60).includes("강화 없음"), `${await history.totals()} ${tips.join()}`); await shot("enhancement-90-1200"); await forced(true); await shot("enhancement-90-forced-1200"); await forced(false);
await history.press("soul"); tips = await barTips(); ok("소울 잠재능력만 받지 않은 날은 따로 적음", / 90일 중 30일 받음 · 소울 잠재능력은 7일 받음$/.test(await history.totals()) && tips[60].endsWith("소울 잠재능력은 받지 않음") && !tips[60].startsWith("-") && !tips[89].includes("받지 않음"), `${await history.totals()} ${tips.slice(60).join()}`); await size(360, 740); ok("기간의 글이 길어도 360 가로 스크롤 없음", await noScroll()); await shot("enhancement-soul-90-360", true); await size(1200, 800); await history.press("soul");

// 잠깐의 오류는 넘기고, 풀리지 않는 오류와 거절된 키에는 멈춘다.
nexon.answers = { cube: refuse("OPENAPI00001", 500) }; await history.fetch(); await sleep(1000); nexon.answers = {}; ok("잠깐의 오류는 다시 불러 넘김", await history.received(3) && await history.notice() === "");
nexon.answers = { potential: refuse("OPENAPI00010") }; await history.done(); ok("점검이면 멈추고 받은 날을 남김", await history.notice() === "넥슨 점검 중입니다. 받은 날까지는 남아 있습니다." && (await history.totals()).startsWith("48 "), await history.notice()); nexon.answers = {};
await history.press("soul"); await history.fetch(); await history.received(1); await forget(); const forgotten = nexon.calls.length; await sleep(800); ok("받는 중에 키를 지우면 멎고 이력도 비움", nexon.calls.length === forgotten && await ev(`${screen} === "key-setup" && !document.querySelector("#enhancement tr[class], .day-bars li, #enhancement tbody tr") && document.querySelector("#enhancement select").options.length === 1`));
await submit(KEY); await until(`${screen} === "character"`); await idle(); await showEnhancement(); ok("다음 키에서 앞의 이력과 고른 것이 보이지 않음", await guide() === "받아 둔 강화 이력이 없습니다" && await history.notice() === "" && await soulChoice() === "false,false,false", await soulChoice());
nexon.answers = { starforce: { wait: 1500 }, cube: { wait: 1500 }, potential: { wait: 1500 } }; await history.fetch(); const hiddenMissing = await guide(); await history.press("stop"); await history.done(); nexon.answers = {}; ok("받은 이력 없이 멈추면 안내가 돌아옴", hiddenMissing === "" && await guide() === "받아 둔 강화 이력이 없습니다" && (await history.notice()).startsWith("멈췄습니다."), `${hiddenMissing} ${await guide()}`);
nexon.answers = { starforce: refuse("OPENAPI00010"), cube: refuse("OPENAPI00010"), potential: refuse("OPENAPI00010") }; await history.fetch(); await history.done(); nexon.answers = {}; ok("하루도 받지 못했으면 남아 있다고 하지 않음", await history.notice() === "넥슨 점검 중입니다." && await guide() === "받아 둔 강화 이력이 없습니다", `${await history.notice()} ${await guide()}`); await shot("enhancement-failed-1200");
// 확률표를 받지 못하면 견주는 것만 비운다.
await block("official-odds*"); await reopen(); await idle(); await showEnhancement(); await history.fetch(); await history.done(15000);
ok("확률표를 받지 못해도 횟수는 보임", (await history.rows("starforce")).startsWith("18 → 19성 2 1 50.0% 1|") && (await history.rows("guarantees")).includes(" 12 - ") && !await ev(`document.querySelector("#enhancement [data-part=usual-note]").checkVisibility()`), `${await history.rows("starforce")} / ${await history.rows("guarantees")}`);
await unblock(); await forget(); await submit(KEY); await until(`${screen} === "character"`); await reopen(); await idle(); await showEnhancement();
// 등급 상승 보장은 월드에 쌓인다. 목록이 없으면 월드를 몰라 이름으로 두고, 나중에 오면 바로 묶는다.
nexon.list = characters.map((character, i) => i === 1 ? { ...character, character_name: "시험둘" } : character); nexon.failing = "list"; await cdp("Page.reload"); await until(`${screen} === "enhancement" && document.querySelector("#library-error")?.textContent !== "" && !document.querySelector("#sync").ariaDisabled`);
await history.fetch(); await history.done(15000); const guaranteePlaces = async () => (await history.rows("guarantees")).split("|").map(row => row.match(/큐브(\S+)/)?.[1]).join(), nameless = await guaranteePlaces(); nexon.failing = undefined; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`);
ok("목록이 나중에 와도 등급 상승 보장을 월드로 묶음", nameless === "시험하나,시험둘" && await guaranteePlaces() === "시험하나,스카니아" && await ev(`${screen} === "enhancement"`), `${nameless} / ${await guaranteePlaces()}`); nexon.list = characters; await reopen(); await idle(); await showEnhancement();
// 하루 횟수는 키마다 센다.
const otherKey = async key => { await forget(); await submit(key); await until(`${screen} === "character"`); await idle(); await showEnhancement(); return history.status(); };
await setCalls(970); await showEnhancement(); ok("몫을 다 썼으면 누르기 전에 적음", await history.status() === "호출 21건 이상 · 오늘 몫은 다 썼습니다", await history.status()); for (const w of [1200, 360]) { await size(w, 800); ok(`몫을 적어도 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`enhancement-limit-${w}`); } await size(1200, 800);
let status = await otherKey("another-fake-key"); ok("다른 키는 처음부터 셈", status === "호출 21건 이상", status); status = await otherKey(KEY); ok("같은 키를 다시 넣으면 이어서 셈", status === "호출 21건 이상 · 오늘 몫은 다 썼습니다", status);
const storedCalls = await ev("localStorage.calls"); ok("횟수에는 되돌릴 수 없는 이름표만", /^\{"date":"[\d-]+","counts":\{("[0-9a-f]{64}":\d+,?){2}\}\}$/.test(storedCalls), storedCalls); await setCalls(0); await showEnhancement();
// 다른 이력은 몫 안에 다 들고 소울 잠재능력에서 넘치면 그것이 며칠까지 되는지 적고, 적은 만큼 받는다.
const leftCalls = () => ev(`(async () => { const { leftToday } = await import(${MODULES} + "nexon.js"); return leftToday(); })()`);
await setCalls(940); await showEnhancement(); await history.press("soul"); const soulDays = await leftCalls() - 21; ok("소울 잠재능력이 며칠까지 되는지 적음", soulDays > 0 && soulDays < 7 && await history.status() === `호출 28건 이상 · 오늘 소울 잠재능력은 약 ${soulDays}일까지`, `${soulDays} ${await history.status()}`);
for (const w of [1200, 360, 320]) { await size(w, 800); ok(`소울 잠재능력의 몫을 적어도 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`enhancement-soul-limit-${w}`); } await size(1200, 800);
const limitedFrom = nexon.calls.length; await history.fetch(); await history.done(20000); const limited = nexon.calls.slice(limitedFrom).filter(call => call.date).map(call => call.name); ok("적은 만큼 받고 멈춤", limited.length === 21 + soulDays && limited.slice(21).every(name => name === "soul-potential") && await history.status() === `호출 ${7 - soulDays}건 이상 · 오늘 몫은 다 썼습니다`, `${limited.length} ${await history.status()} ${await history.notice()}`);
await setCalls(0); await showEnhancement(); await ev(`(async () => { const { labelOfKey } = await import(${MODULES} + "nexon.js"), calls = JSON.parse(localStorage.calls); calls.counts[await labelOfKey()] = 949; localStorage.setItem("calls", JSON.stringify(calls)); })()`); await history.press("soul"); await history.press("soul"); ok("소울 잠재능력의 몫이 남지 않으면 받지 못한다고 적음", await history.status() === "호출 28건 이상 · 오늘 소울 잠재능력은 받지 못합니다", await history.status());
await setCalls(0); await showEnhancement(); await history.press("soul");
// 창의 타이머가 늦어도(가린 창) 차례는 Worker 가 알린다. CSP 가 Worker 를 막아도 여기서 드러난다.
await ev(`{ const real = window.unhurried = window.setTimeout; window.setTimeout = (act, ms, ...values) => real(act, Math.max(ms, 3000), ...values); }`); await click("#enhancement [data-days='7']"); await history.fetch(); ok("창의 타이머가 늦어도 제때 받음", await history.done(10000) && await history.status() === "이 기간의 이력이 모두 있습니다.", await history.status());
await forget(); await submit(KEY); await until(`${screen} === "character"`); await idle(); await showEnhancement(); await ev("void (window.setTimeout = window.unhurried)");
nexon.answers = { starforce: { body: '{"count":0,"starforce_history":[]}' }, cube: { body: '{"count":0,"next_cursor":""}' } }; await click("#enhancement [data-days='7']"); await history.fetch(); await history.done(15000); ok("강화하지 않은 기간", await guide() === "이 기간에는 강화하지 않았습니다", await guide()); await shot("enhancement-idle-1200");
await click("#enhancement [data-days='30']"); ok("받은 날에 강화하지 않았으면 받아 둔 것이 없다고 하지 않음", await guide() === "받은 7일에는 강화하지 않았습니다", await guide()); await shot("enhancement-idle-30-1200");
nexon.answers = { cube: { body: "{}" } }; await click("#enhancement [data-days='30']"); await history.fetch(); await history.done(); ok("풀리지 않는 응답은 0건으로 세지 않음", (await history.notice()).startsWith("응답을 해석하지 못했습니다.") && await history.status() === "호출 67건 이상", `${await history.notice()} ${await history.status()}`);
nexon.answers = { cube: { body: JSON.stringify({ count: 1, cube_history: Array.from({ length: 70 }, (_, n) => ({ ...historyOf("cube", new Date(Date.parse(nexon.lastDay) - 7 * DAY).toISOString().slice(0, 10), 1).cube_history[0], id: `${n}`, cube_type: HTML_NAME, character_name: [HTML_NAME, LONG_NAME][n % 2], target_item: n < 2 ? [HTML_NAME, LONG_NAME.repeat(2)][n] : `시험 장비 ${n}` })) }) } }; await history.fetch(); await history.done();
ok("이력의 HTML 도 글자", (await history.rows("potential")).startsWith(HTML_NAME) && await ev(`!document.querySelector("#enhancement b, #enhancement [data-rows] img")`), await history.rows("potential")); nexon.answers = {};
const gearCount = () => ev(`document.querySelectorAll("#enhancement [data-rows=gear] tr").length`), moreGear = () => text("#enhancement [data-more=gear]");
ok("장비는 60줄부터 보이고 이름의 HTML 도 글자", await gearCount() === 60 && await moreGear() === "장비 더 보기 (10개 남음)" && (await history.rows("gear")).startsWith(HTML_NAME), `${await gearCount()} ${await moreGear()}`);
for (const w of [1200, 360, 320]) { await size(w, 800); ok(`장비 이름이 길어도 ${w} 가로 스크롤 없음`, await noScroll()); await ev(`document.querySelector("#enhancement [data-part=gear]").scrollIntoView()`); await shot(`enhancement-gear-${w}`); if (w < 700) { const tiny = await smallTargets(); ok(`장비 더 보기 ${w} 누르는 곳 32px`, tiny === "", tiny); } }
await size(1200, 800); await history.more("gear"); ok("더 보기를 누르면 새로 보인 첫 줄로 초점", await gearCount() === 70 && await moreGear() === "" && await focused("[data-rows=gear] tr:nth-child(61)"));
// 켜 둔 채 날이 바뀐다. 02:00 부터 새 날의 것을 받을 수 있다.
const axisEnd = () => text("#enhancement [data-part=last-day]"), endBefore = await axisEnd();
cost = await spent(returnToWindow); ok("같은 날에 돌아오면 강화 통계를 그대로 둠", cost === "0 0" && await history.notice() !== "" && await axisEnd() === endBefore, `${cost} ${await history.notice()}`);
await later(24 * 60); cost = await spent(async () => { await returnToWindow(); await returnToWindow(); }); const endAfter = await axisEnd();
ok("날이 바뀐 뒤 돌아오면 부르지 않고 새 날까지 다시 셈", cost === "0 0" && endBefore === usedOn(0) && endAfter === usedOn(-1) && await history.notice() === "", `${cost} ${endBefore} ${endAfter} ${await history.notice()}`);
ok("펼친 장비와 초점은 그대로", await gearCount() === 70 && await focused("[data-rows=gear] tr:nth-child(61)"), await gearCount());
nexon.answers = { starforce: { wait: 1500 }, cube: { wait: 1500 }, potential: { wait: 1500 } }; await history.fetch(); await later(24 * 60); await returnToWindow(); ok("받는 중에는 날이 바뀌어도 다시 세지 않음", await axisEnd() === endAfter && await focused("[data-part=stop]"), await axisEnd()); await history.press("stop"); await history.done(); nexon.answers = {};
await click("#enhancement [data-days='7']"); await history.fetch(); await history.done(15000); const allReceived = await history.status(); await later(24 * 60); cost = await spent(returnToWindow);
ok("다 받아 둔 채 날이 바뀌면 받기 버튼이 돌아옴", allReceived === "이 기간의 이력이 모두 있습니다." && cost === "0 0" && await history.status() === "호출 3건 이상" && await ev(`document.querySelector("#enhancement [data-part=fetch]").checkVisibility()`), `${allReceived} ${cost} ${await history.status()}`);
await click("#enhancement [data-days='90']"); ok("기간을 바꾸면 처음부터", await gearCount() === 60); await click("#enhancement [data-days='30']");
const historyClock = await ev("window.name"); await ev(`(() => { const row = document.querySelector("#enhancement [data-rows=gear] tr"); row.tabIndex = -1; row.focus(); })()`); const wasOnGear = await focused("[data-rows=gear] tr"); await later(40 * 24 * 60); await returnToWindow();
ok("받은 날이 모두 기간에서 빠지면 초점은 제목으로", wasOnGear && await guide() === "받아 둔 강화 이력이 없습니다" && await focused("h2"), `${wasOnGear} ${await guide()}`); await ev(`void (window.name = "${historyClock}")`); await click("#enhancement [data-days='30']");
for (const w of [1200, 360, 320]) {
    await size(w, 800); const [width, inset] = await ev(`(() => { const [list, arrow] = [...document.querySelector("#enhancement .select").children].map(x => x.getBoundingClientRect()); return [list.width, list.right - arrow.right]; })()`);
    ok(`이름이 길어도 화살표가 고르는 칸 안에 ${w}`, width === 240 && inset === 8, `${width} ${inset}`);
}
await size(1200, 800);
nexon.mode = "OPENAPI00005"; await history.fetch(); ok("이력을 받다 키가 거절되면 입력으로", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.includes("올바르지") && !document.querySelector("#enhancement tbody tr")`));

// 목록이 없어도 쓴다
nexon.mode = "500"; await submit(KEY); await until(`${screen} === "list-failed"`); await showEnhancement(); await click("#sync"); ok("목록을 받지 못해도 화면 그대로", await until(`document.querySelector("#library-error").textContent.includes("HTTP 500")`) && await ev(`${screen} === "enhancement"`));
ok("키가 거절돼 끝났어도 안내가 돌아와 있음", await guide() === "받아 둔 강화 이력이 없습니다", await guide());
nexon.mode = "ok"; await click("#sync"); ok("처음 받은 목록도 화면을 바꾸지 않음", await until(`!document.querySelector("#sync").ariaDisabled && !document.querySelector("#switcher").hidden`) && await ev(`${screen} === "enhancement"`)); await click("#switcher"); ok("전환 버튼으로 고르기", await ev(`${screen} === "picker" && !document.querySelector("#open-enhancement").ariaCurrent`)); await click('#worlds [data-world=""]');

// 소식. 캐릭터와 상관없고, 누르기 전에는 부르지 않는다.
const news = {
    notice: () => ev(`document.querySelector("#news-notice").checkVisibility() ? document.querySelector("#news-notice").textContent : ""`),
    /** 카드마다 줄이나, 줄이 없을 때의 글. */
    cards: () => ev(`[...document.querySelectorAll("#news-cards section")].map(x => x.querySelectorAll("li").length || x.querySelector("p").textContent).join("|")`),
    badges: () => ev(`[...document.querySelectorAll("#news-cards section:first-child li")].map(x => x.querySelector("strong")?.textContent ?? "").join("|")`),
    done: () => until(`document.querySelector("#news-cards").checkVisibility() && !document.querySelector("#refresh-news").ariaDisabled`),
    open: async () => { await click("#open-news"); await until(`document.activeElement === document.querySelector("#news h2")`); await news.done(); },
    refresh: async () => { await click("#refresh-news"); await news.done(); },
};
const NEWS_FAILED = "받지 못한 소식이 있습니다. 잠시 뒤 다시 시도해 주세요.", NOT_RECEIVED = "받지 못했습니다";
nexon.calls.length = 0; cost = await spent(news.open);
ok("소식을 여는 데 넥슨 세 건, 우리 서버 한 건", cost === "3 1" && nexon.calls.map(call => call.name).join() === "notice-event,notice-update,notice" && await ev(`${screen} === "news"`) && await news.notice() === "", cost);
ok("소식 줄만 골라짐", await ev(`[...document.querySelectorAll("aside [aria-current]")].map(x => x.id).join()`) === "open-news");
ok("끝나는 날이 가까운 차례와 배지", await news.badges() === "D-1|D-5|시작 전|D-40||끝남" && await news.cards() === "6|10|4", `${await news.badges()} ${await news.cards()}`);
ok("제목의 HTML 은 글자", await ev(`!document.querySelector("#news b") && document.querySelector("#news").textContent.includes("<b>굵게</b>")`));
ok("넥슨의 글만 새 창으로 열림", await ev(`(() => { const links = [...document.querySelectorAll("#news a")]; return links.length === 20 && links.every(x => new URL(x.href).host === "maplestory.nexon.com" && x.target === "_blank" && x.relList.contains("noopener") && x.relList.contains("noreferrer")); })()`));
ok("조회 시각", /^\d+월 \d+일 \d\d:\d\d 조회$/.test(await text("#news-time")), await text("#news-time"));
ok("우리 서버에 캐릭터와 계정을 보내지 않음", posted().filter(request => request.url.endsWith("/news")).every(request => Object.keys(JSON.parse(request.postData)).every(name => name === "seen" || name.startsWith("notice"))));
// 새 글. 처음 연 사람에게는 없고, 지난번에 본 것보다 뒤에 등록된 것만 창을 새로 열 때까지 적는다.
const fresh = () => ev(`[...document.querySelectorAll("#news-cards section")].map(x => [x.querySelector("h3 span")?.textContent, x.querySelectorAll(".news-title b").length].join(" ")).join("|")`);
const seenNews = () => ev(`(seen => JSON.stringify(seen, Object.keys(seen).sort()))(JSON.parse(localStorage.getItem("news-seen")))`);
/** 며칠 앞까지 본 것으로 하고 창을 새로 연다. 소식을 보고 있었으면 소식이 열린다. */
const reopenNews = async daysAgo => { if (daysAgo) await ev(`localStorage.setItem("news-seen", JSON.stringify({ "notice-event": new Date(Date.now() - ${daysAgo} * 86400000).toISOString(), notice: new Date(Date.now() - ${daysAgo} * 86400000).toISOString() }))`); await cdp("Page.reload"); await until(`${screen} === "news" && document.querySelectorAll("#news-cards li").length === 20 && !document.querySelector("#sync").ariaDisabled`); await news.done(); };
const firstSeen = await seenNews(); ok("처음 열면 새 글이 없고 본 시각만 남김", await fresh() === " 0| 0| 0" && Object.keys(JSON.parse(firstSeen)).join() === "notice,notice-event,notice-update", `${await fresh()} ${firstSeen}`);
await reopenNews(3); ok("지난번에 연 뒤의 글에 새 글을 적음", /^새 글 ([23]) \1\| 0\|새 글 ([23]) \2$/.test(await fresh()) && await seenNews() === firstSeen, `${await fresh()} ${await seenNews()}`); const freshNow = await fresh();
await click("#switcher"); await news.open(); ok("다른 화면에 다녀와도 새 글이 남음", await fresh() === freshNow, await fresh());
for (const [w, h] of [[1200, 800], [360, 740]]) { await size(w, h); await loaded(); ok(`새 글 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`news-new-${w}`, w < 700); } await size(1200, 800);
nexon.answers = { "notice-event": { body: '{"event_notice":[]}' }, notice: refuse("OPENAPI00009") }; await cdp("Page.reload"); await until(`${screen} === "news" && document.querySelector("#news-cards").childElementCount > 0`); await news.done(); ok("새로 열면 새 글이 없고, 비었거나 받지 못한 목록은 본 시각을 바꾸지 않음", await fresh() === " 0| 0| 0" && await seenNews() === firstSeen, `${await fresh()} ${await seenNews()}`); nexon.answers = {}; await reopenNews();
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [352, 740], [320, 640]]) {
    await size(w, h); await ev(`document.querySelector("#news-cards").scrollTop = 0; scrollTo(0, 0)`); ok(`소식 ${w} 가로 스크롤 없음`, await noScroll()); await loaded(); if (w > 352) await shot(`news-${w}`, w < 700);
    if (w === 1200 || w === 360) { const late = await leaning(); ok(`소식 ${w} 는 character.css 없이도 같음`, late === "", late); }
    ok(`소식 ${w} 카드 둘을 나란히 둘지`, await ev(`(() => { const [, a, b] = [...document.querySelectorAll("#news-cards section")].map(x => x.getBoundingClientRect().top); return a === b; })()`) === (w >= 1040));
    if (w < 700) { const tiny = await smallTargets(); ok(`소식 ${w} 누르는 곳 32px`, tiny === "", tiny); }
}
await size(1200, 520); ok("문서는 밀리지 않음(소식)", await ev("document.documentElement.scrollHeight <= innerHeight")); await ev(`document.querySelector("#news-cards").scrollTop = 9999`); await shot("news-1200-down"); await size(1200, 800);
cost = await spent(news.refresh); ok("15분 안의 새로고침은 부르지 않고 알림", cost === "0 0" && await news.notice() === "받은 지 15분이 안 돼 다시 부르지 않았습니다.", `${cost} ${await news.notice()}`);
cost = await spent(async () => { await returnToWindow(); await sleep(300); }); ok("같은 날에 돌아오면 소식을 그대로 둠", cost === "0 0" && await news.notice() !== "", `${cost} ${await news.notice()}`);
await click("#switcher"); cost = await spent(news.open); ok("15분 안에 다시 열면 그대로", cost === "0 0" && await news.notice() === "" && await news.cards() === "6|10|4", cost);
await later(); nexon.answers = { "notice-event": refuse("OPENAPI00009") }; cost = await spent(news.refresh); ok("하나를 받지 못해도 앞서 받은 것이 남음", cost === "3 1" && await news.notice() === NEWS_FAILED && await news.cards() === "6|10|4", `${cost} ${await news.notice()} ${await news.cards()}`);
nexon.answers = { "notice-event": { body: '{"events":[]}' } }; cost = await spent(news.refresh); ok("형식이 다르면 앞서 받은 것으로 되돌림", cost === "1 2" && await news.notice() === NEWS_FAILED && await news.cards() === "6|10|4", `${cost} ${await news.cards()}`);
nexon.answers = { "notice-event": { body: '{"event_notice":[]}' } }; cost = await spent(news.refresh); ok("비었을 때만 없다고 함", cost === "1 1" && await news.notice() === "" && await news.cards() === "진행 중인 이벤트 공지가 없습니다|10|4", `${cost} ${await news.cards()}`); nexon.answers = {};
await later(); nexon.mode = "OPENAPI00010"; const newsBefore = nexon.calls.length; await news.refresh(); ok("점검이면 나머지를 그만두고 보던 것이 남음", nexon.calls.length - newsBefore <= 3 && await news.notice() === "넥슨 점검 중입니다." && (await news.cards()).endsWith("|10|4"), `${nexon.calls.length - newsBefore} ${await news.notice()}`); nexon.mode = "ok";
// 처음부터 받지 못했을 때
await forget(); ok("키를 지우면 소식도 지워짐", await ev(`localStorage.getItem("news-seen") === null && !document.querySelector("#news-cards").firstElementChild && document.querySelector("#news-time").textContent === ""`)); nexon.answers = { "notice-event": { body: "{}" }, "notice-update": refuse("OPENAPI00004") }; await submit(KEY); await until(`${screen} === "character"`); await idle();
await news.open(); ok("받지 못한 카드에만 적음", await news.cards() === `${NOT_RECEIVED}|${NOT_RECEIVED}|4` && await news.notice() === NEWS_FAILED, `${await news.cards()} ${await news.notice()}`); await loaded(); await shot("news-failed-1200");
nexon.answers = {}; await click("#switcher"); nexon.calls.length = 0; await news.open(); ok("다시 열면 받지 못한 것만 받음", nexon.calls.map(call => call.name).join() === "notice-event,notice-update" && await news.cards() === "6|10|4", nexon.calls.map(call => call.name).join());
await cdp("Page.reload"); ok("소식에서 F5", await until(`${screen} === "news" && document.activeElement === document.querySelector("#news h2") && document.querySelectorAll("#news-cards li").length === 20 && !document.querySelector("#sync").ariaDisabled`));
await click("#switcher"); ok("뒤로 가면 소식", await move("back", `${screen} === "news"`), cost); await click("#switcher");
await later(); await ev(`document.querySelector("#open-news").click(); document.querySelector("#refresh-news").click(); document.querySelector("#open-news").click()`); nexon.calls.length = 0; await news.done(); ok("받는 동안 또 눌러도 한 번만", nexon.calls.length <= 3, nexon.calls.length);
const newsClock = await ev("window.name"); await later(await ev("(23 * 60 + 55) - ((Date.now() + 9 * 3600000) % 86400000) / 60000")); await news.refresh(); await click("#switcher"); await later(10); cost = await spent(news.open); ok("날이 바뀐 뒤에 열면 부르지 않고 다시 그림", cost === "0 1", cost);
const newsLink = await ev(`(() => { const link = window.oldLink = document.querySelectorAll("#news-cards a")[3]; link.focus(); return link.href; })()`); await later(24 * 60);
await ev(`Object.defineProperty(document, "hidden", { configurable: true, value: true })`); cost = await spent(async () => { await returnToWindow(); await sleep(300); }); ok("가려진 동안에는 다시 그리지 않음", cost === "0 0", cost); await ev("delete document.hidden");
cost = await spent(async () => { await returnToWindow(); await ev(`document.dispatchEvent(new Event("visibilitychange"))`); await until("!window.oldLink.isConnected"); await news.done(); await returnToWindow(); await sleep(300); });
ok("날이 바뀐 뒤 돌아오면 15분이 지났어도 넥슨 없이 한 번만 다시 그리고 초점은 그 글에 남음", cost === "0 1" && await ev(`document.activeElement.href`) === newsLink && await news.notice() === "", `${cost} ${await ev("document.activeElement.outerHTML.slice(0, 80)")}`);
await later(24 * 60); await hold("fragments/news"); nexon.calls.length = 0; await returnToWindow(); for (let i = 0; i < 100 && held.length === 0; i++) await sleep(50); const wasRedrawing = held.length === 1 && nexon.calls.length === 0; await click("#refresh-news"); const isAsking = await text("#refresh-news") === "불러오는 중"; for (let i = 0; i < 100 && held.length < 2; i++) await sleep(50);
held.length = 0; await unblock(); await news.done(); ok("날이 바뀌어 다시 그리는 동안에도 새로고침은 받음", wasRedrawing && isAsking && nexon.calls.length === 3 && await news.notice() === "" && await news.cards() === "6|10|4", `${wasRedrawing} ${isAsking} ${nexon.calls.length} ${await news.notice()}`);
const failDrawing = async responseCode => { await later(); await block("fragments/news", ["Fetch.fulfillRequest", { responseCode }]); await news.refresh(); await unblock(); const told = await news.notice(); return [told, await spent(async () => { await returnToWindow(); await sleep(500); }), await news.notice()].join("|"); };
let redrawn = await failDrawing(400); ok("풀리지 않는 응답이면 같은 날에 돌아와도 까닭이 남음", redrawn === "응답을 해석하지 못했습니다.|0 0|응답을 해석하지 못했습니다.", redrawn);
redrawn = await failDrawing(503); ok("받아 두고 그리지 못한 것은 돌아오면 그림", redrawn === "화면을 그리지 못했습니다. 잠시 뒤 다시 시도해 주세요.|0 1|", redrawn);
await later(); nexon.answers = { notice: { wait: 500 } }; await ev(`document.querySelector("#refresh-news").focus()`); nexon.calls.length = 0; await enter(); await enter(); const isNewsKept = await isHolding("refresh-news"); await news.done();
ok("소식의 새로고침을 키보드로 눌러도 초점이 남고 한 번만 부름", isNewsKept === true && nexon.calls.length === 3 && await ev("document.activeElement.id") === "refresh-news", `${isNewsKept} ${nexon.calls.length}`); nexon.answers = {};
// 받는 동안 키를 지운다. 늦게 온 것이 화면에 남지 않는다.
await later(); nexon.answers = { notice: { wait: 800 } }; await click("#refresh-news"); await sleep(100); ok("받는 동안의 버튼", await text("#refresh-news") === "불러오는 중"); await forget(); await sleep(1200); ok("받는 동안 키를 지우면 버림", await ev(`${screen} === "key-setup" && !document.querySelector("#news-cards").firstElementChild`)); nexon.answers = {}; await ev(`void (window.name = "${newsClock}")`);
await submit(KEY); await until(`${screen} === "character"`); await idle(); nexon.answers = { "notice-event": refuse("OPENAPI00005") }; await click("#open-news"); ok("소식을 받다 키가 거절되면 입력으로", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.includes("올바르지")`)); nexon.answers = {};
await submit(KEY); await until(`${screen} === "character"`); await idle(); await click("#switcher"); await click('#worlds [data-world=""]');

// 매물 추옵 계산. 게임의 설명 창처럼 그린 그림을 붙여넣어 진짜 인식기로 읽는다.
const listing = {
    open: async () => { await click("#open-listing"); await until(`document.activeElement === document.querySelector("#listing h2")`); },
    main: () => ev(`[...document.querySelectorAll("#listing [data-main][aria-pressed=true]")].map(x => x.textContent).join()`),
    grade: () => ev(`[...document.querySelectorAll(".listing-result p")].map(x => x.textContent).join("|")`),
    status: () => text(".listing-status"),
    values: () => ev(`[...document.querySelectorAll("#listing .tool-fields:not([hidden]) input")].map(x => x.value).join()`),
    type: values => ev(`(() => { for (const [name, value] of Object.entries(${JSON.stringify(values)})) { const input = document.querySelector("#listing [data-name=" + name + "]"); input.value = value; input.dispatchEvent(new Event("input", { bubbles: true })); } })()`),
    shows: title => until(`document.querySelector(".listing-grade")?.textContent === "${title}" && !document.querySelector("#listing form").ariaBusy`, 60000),
    /** 그림이 없으면 글을 붙여넣는다. */
    paste: (selector, image) => ev(`(() => { const clipboardData = new DataTransfer(); ${image ? `clipboardData.items.add(new File([window.${image}], "listing.png", { type: "image/png" }))` : `clipboardData.setData("text/plain", "글")`}; return document.querySelector("${selector}").dispatchEvent(new ClipboardEvent("paste", { clipboardData, bubbles: true, cancelable: true })); })()`),
};
const NOT_IMAGE = "클립보드에 그림이 없습니다. 장비 설명 창을 캡처해 복사한 뒤 다시 붙여넣어 주세요.";
await click(`${card(0)} .pick`); await until(at("overview", "시험0")); await click("#tab-equipment"); await until(at("equipment", "시험0")); await settled(); ok("장비 탭에는 매물 계산이 없음", await ev(`!document.querySelector("#panel-equipment").textContent.includes("매물")`));
cost = await spent(listing.open); ok("여는 것만으로는 부르지 않고 보던 캐릭터의 주스탯", cost === "0 0" && await ev(`${screen} === "listing"`) && await listing.main() === "LUK" && await listing.grade() === "", `${cost} ${await listing.main()}`);
ok("매물 계산 줄만 골라짐", await ev(`[...document.querySelectorAll("aside [aria-current]")].map(x => x.id).join()`) === "open-listing"); await loaded(); await shot("listing-empty-1200");
ok("웹 옥션은 새 탭의 링크", await ev(`(() => { const link = document.querySelector("#open-auction"); return [link.href, link.target, link.rel, link.title, link.innerText, link.checkVisibility()].join("|"); })()`) === "https://auction.maplestory.nexon.com/|_blank|noopener noreferrer|새 탭에서 열립니다|웹 옥션 열기|true");
const beforeListing = ours.length, callsBeforeListing = nexon.calls.length;
await listing.type({ stat: 60, power: 5, allStat: 1 }); ok("적은 값의 급", await listing.shows("추가옵션 90급") && await listing.grade() === "추가옵션 90급|LUK 1 = 1급, 공격력 1 = 4급, 올스탯 1% = 10급", await listing.grade());
await click("#listing [data-main=int]"); ok("주스탯을 바꾸면 이름과 기준도 바뀜", await until(`document.querySelector(".listing-result").textContent.includes("INT 1 = 1급, 마력 1 = 4급")`) && await ev(`[...document.querySelectorAll("#listing .tool-fields:not([hidden]) label")].map(x => x.textContent.trim()).join("|")`) === "추가 INT|추가 마력|추가 올스탯 %" && await listing.values() === "60,5,1", await listing.grade());
await listing.type({ stat: "육십" }); ok("숫자가 아니면 알림", await listing.grade() === "" && await text(".listing-result") === "추가 INT 칸에는 숫자만 적어 주세요.", await text(".listing-result"));
await click("#listing [data-kind=weapon]"); await listing.type({ level: 200, basic: 283, added: 136 }); ok("무기는 추로 셈", await listing.shows("추가옵션 2추")); await listing.type({ added: 135 }); ok("표에 없는 무기", await until(`document.querySelector(".listing-result").textContent.includes("표에 없는 값입니다")`)); await listing.type({ added: 0 }); ok("추가옵션이 없는 무기", await until(`document.querySelector(".listing-result").textContent === "마력 추가옵션이 없습니다."`), await listing.grade()); await listing.type({ added: "" }); ok("추가옵션을 적기 전에는 없다고 하지 않음", await until(`document.querySelector(".listing-result").textContent.includes("표에 없는 값입니다")`), await listing.grade()); await click("#listing [data-main=luk]");
await ev(`(async () => {
    await document.fonts.load("16px Maplestory", "올스탯");
    const canvas = Object.assign(document.createElement("canvas"), { width: 380, height: 140 }), context = canvas.getContext("2d");
    const paint = (text, x, y, color) => { context.fillStyle = color; context.fillText(text, x, y); return x + context.measureText(text).width; };
    const draw = rows => {
        context.fillStyle = "#2b2f36"; context.fillRect(0, 0, 380, 140); context.font = "16px Maplestory, sans-serif";
        for (const [row, [plain, star, scroll, added]] of rows.entries()) {
            let x = 16; const y = 36 + row * 32;
            for (const [text, color] of [[plain, "#fff"], [star, "#fc0"], [scroll, "#a99cff"], [added, "#45e0a8"], [")", "#fff"]]) x = paint(text, x, y, color);
        }
        return new Promise(resolve => canvas.toBlob(resolve));
    };
    window.tooltipImage = await draw([["LUK   +168 (40", " +45", " +35", " +48"], ["올스탯   +6% (0%", "", "", " +6%"], ["공격력   +19 (10", "", " +4", " +5"]]);
    // 요구 레벨이 잘린 무기.
    window.weaponImage = await draw([["LUK   +168 (40", " +45", " +35", " +48"], ["공격력   +296 (143", " +45", " +64", " +44"]]);
})()`);
// 인식기의 요청은 Worker 가 보내 붙잡을 수 없다. 글자 자료의 주소를 없는 곳으로 바꾼다.
await ev(`{ const { postMessage } = Worker.prototype; window.reconnect = () => Worker.prototype.postMessage = postMessage; Worker.prototype.postMessage = function (message) { if (message?.action === "loadLanguage") message.payload.options.langPath = "/none"; postMessage.call(this, message); }; }`);
await listing.paste("#listing h2", "tooltipImage"); ok("글자 자료를 받지 못하면 알림", await until(`document.querySelector(".listing-status").textContent.startsWith("캡처를 읽지 못했습니다.") && !document.querySelector("#listing form").ariaBusy`, 20000), await listing.status()); await ev("void window.reconnect()");
ok("그림은 화면의 붙여넣기를 막고 받음", await listing.paste("#open-news", "tooltipImage") === false); ok("초점이 밖에 있어도 붙여넣은 캡처를 읽음", await listing.shows("추가옵션 128급") && await listing.values() === "48,5,6" && await ev(`document.querySelector("#listing canvas").width`) === 380, `${await listing.status()} ${await listing.values()}`);
await loaded(); await shot("listing-1200");
await click("#listing [data-main=str]"); ok("읽은 뒤에 주스탯을 바꾸면 그 값으로 다시 채움", await listing.shows("추가옵션 80급") && await listing.values() === "0,5,6" && (await listing.status()).endsWith("찾지 못한 옵션은 0으로 두었습니다(추가 STR)."), `${await listing.values()} ${await listing.status()}`);
await click("#listing [data-main=luk]"); ok("되돌리면 다시 그 값", await listing.shows("추가옵션 128급") && await listing.values() === "48,5,6", await listing.values());
// 사람이 고친 칸은 주스탯을 바꿔도 남고, 새 캡처를 넣으면 처음부터다.
const marked = () => ev(`[...document.querySelectorAll("#listing .tool-fields:not([hidden]) [data-doubt]")].map(x => x.dataset.name).join()`);
await listing.type({ allStat: 7 }); await click("#listing [data-main=str]"); ok("고친 칸은 주스탯을 바꿔도 남음", await listing.shows("추가옵션 90급") && await listing.values() === "0,5,7", await listing.values()); await click("#listing [data-main=luk]"); ok("되돌려도 고친 값", await listing.shows("추가옵션 138급") && await listing.values() === "48,5,7", await listing.values());
await listing.paste("#listing h2", "weaponImage"); ok("무기 캡처에서 레벨을 읽지 못하면 그 칸을 짚음", await until(`document.querySelector(".listing-status").textContent.includes("요구 레벨을 읽지 못했습니다.")`, 60000) && await listing.values() === ",143,44" && (await marked()).split(",").includes("level"), `${await listing.status()} ${await listing.values()} ${await marked()}`); await loaded(); await shot("listing-no-level-1200");
await listing.type({ level: 160 }); ok("적으면 급이 나오고 표시가 사라짐", await listing.shows("추가옵션 3추") && !(await marked()).includes("level"), await listing.grade()); await click("#listing [data-main=dex]"); ok("적은 레벨도 남음", await listing.shows("추가옵션 3추") && await listing.values() === "160,143,44" && !(await marked()).includes("level") && !(await listing.status()).includes("요구 레벨"), `${await listing.values()} ${await listing.status()}`);
await click("#listing [data-main=luk]"); await click("#listing [data-kind=gear]"); await listing.paste("#listing h2", "weaponImage"); await listing.type({ stat: 48 }); await until(`!document.querySelector("#listing form").ariaBusy`, 60000); ok("읽는 동안 다른 종류의 칸에 적어도 읽은 값이 보임", await listing.values() === ",143,44" && (await listing.status()).startsWith("요구 레벨을 읽지 못했습니다."), `${await listing.values()} ${await listing.status()}`);
await listing.paste("#listing h2", "tooltipImage"); ok("새 캡처를 넣으면 처음부터", await listing.shows("추가옵션 128급") && await listing.values() === "48,5,6", await listing.values());
await click("#listing [data-kind=gear]"); const keptNote = await listing.status(); await click("#listing [data-kind=weapon]"); ok("장비 종류를 바꾸면 앞의 안내를 비움", keptNote.startsWith("읽은 값이 캡처와 같은지") && await listing.status() === "", await listing.status()); await click("#listing [data-kind=gear]"); await listing.shows("추가옵션 128급");
ok("칸에 글을 붙여넣는 것은 그대로", await listing.paste("#listing [data-name=stat]") === true && await listing.status() !== NOT_IMAGE); await listing.paste("#listing h2"); ok("그림이 없으면 알림", await listing.status() === NOT_IMAGE, await listing.status());
// 창 없는 Chrome 의 클립보드는 컴퓨터의 것과 따로다.
await cdp("Emulation.setFocusEmulationEnabled", { enabled: true }); const allow = setting => Promise.all(["clipboard-read", "clipboard-write"].map(name => cdp("Browser.setPermission", { origin: new URL(BASE).origin, permission: { name, allowWithoutSanitization: false }, setting })));
await allow("granted"); await ev(`navigator.clipboard.writeText("글")`); await listing.type({ stat: 1 }); await listing.paste("#listing [data-name=stat]"); await click("#listing [data-act=paste]"); ok("붙여넣기 버튼: 글만 있으면 알림", await until(`document.querySelector(".listing-status").textContent === "${NOT_IMAGE}"`), await listing.status());
const copied = await ev(`navigator.clipboard.write([new ClipboardItem({ "image/png": window.tooltipImage })]).then(() => "ok", error => error.message)`); await click("#listing [data-act=paste]"); ok("붙여넣기 버튼으로 읽음", await until(`document.querySelector(".listing-status").textContent.startsWith("캡처를 읽는 중")`) && await listing.shows("추가옵션 128급") && await listing.values() === "48,5,6", `${copied} ${await listing.status()} ${await listing.values()}`);
await allow("denied"); await click("#listing [data-act=paste]"); ok("붙여넣기 버튼: 막혔으면 알림", await until(`document.querySelector(".listing-status").textContent.startsWith("브라우저가 클립보드를 읽지 못하게 막았습니다.")`) && await listing.values() === "48,5,6", await listing.status()); await allow("prompt");
await ev(`Object.defineProperty(navigator.clipboard, "read", { configurable: true, value: undefined })`); await click("#listing [data-act=paste]"); ok("붙여넣기 버튼: 읽을 줄 모르는 브라우저", (await listing.status()).startsWith("이 브라우저에서는 붙여넣기 버튼을 쓸 수 없습니다."), await listing.status()); await ev("delete navigator.clipboard.read");
await cdp("Emulation.setFocusEmulationEnabled", { enabled: false });
await ev(`window.brokenImage = new Blob(["그림이 아님"], { type: "image/png" })`); await listing.paste("#listing h2", "brokenImage"); ok("그림을 풀지 못하면 알리고 앞의 것을 비움", await until(`document.querySelector(".listing-status").textContent.startsWith("캡처를 읽지 못했습니다.")`) && await listing.values() === ",," && await listing.grade() === "" && await ev(`document.querySelector("#listing canvas").hidden`), await listing.status());
await listing.paste("#listing h2", "tooltipImage"); await listing.shows("추가옵션 128급");
const sentForListing = ours.slice(beforeListing); ok("캡처는 보내지 않고 숫자만 보냄", sentForListing.every(request => request.method === "GET" || (request.url.endsWith("/fragments/listing") && request.postData.length < 200)) && nexon.calls.length === callsBeforeListing, sentForListing.map(request => `${request.method} ${request.url}`).join("\n"));
for (const [w, h] of [[1040, 680], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await ev(`document.querySelector("#listing .tool-body").scrollTop = 0; scrollTo(0, 0)`); ok(`매물 계산 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`listing-${w}`, w < 700);
    if (w === 1040 || w === 360) { const late = await leaning(); ok(`매물 계산 ${w} 는 character.css 없이도 같음`, late === "", late); }
    if (w < 700) { const tiny = await smallTargets(); ok(`매물 계산 ${w} 누르는 곳 32px`, tiny === "", tiny); }
    if (w === 360) ok("좁으면 급이 캡처보다 먼저 첫 화면에 보임", await ev(`(() => { const [grade, capture] = [".listing-grade", "canvas"].map(x => document.querySelector("#listing " + x).getBoundingClientRect()); return grade.bottom <= innerHeight && grade.bottom < capture.top && capture.height <= 480; })()`));
}
await cdp("Emulation.setTouchEmulationEnabled", { enabled: true }); await listing.open(); ok("터치 기기에는 Ctrl+V 를 알리지 않음", await ev(`matchMedia("(hover: none)").matches && !document.querySelector("#listing").innerText.includes("Ctrl") && document.querySelector("#listing").innerText.includes("붙여넣기를 누르거나 캡처를 고르세요.")`)); await cdp("Emulation.setTouchEmulationEnabled", { enabled: false });
await size(1200, 800); await click("#open-news"); await until(`${screen} === "news"`); await listing.paste("#news h2", "tooltipImage"); await sleep(200); ok("다른 화면에서는 붙여넣기를 받지 않음", await ev(`!document.querySelector("#listing form").ariaBusy`)); await news.done();
ok("뒤로 가면 매물 계산이 그대로", await move("back", `${screen} === "listing"`) && await listing.grade() !== "" && await listing.values() === "48,5,6", cost);
await click("#switcher"); await click(`${card(1)} .pick`); await until(at("overview", "시험1")); await settled(); await listing.open(); ok("다른 캐릭터를 보고 오면 그 주스탯으로", await listing.main() === "INT" && await listing.shows("추가옵션 60급") && await listing.values() === "0,0,6", `${await listing.main()} ${await listing.values()}`);
await click("#switcher"); await click(`${card(5)} .pick`); await until(at("overview", "시험5")); await settled(); await listing.open(); ok("셀 기준이 없는 직업이면 고른 것을 둠", await listing.main() === "INT", await listing.main());
await cdp("Page.reload"); ok("매물 계산에서 F5 는 목록이 온 뒤 주스탯을 맞춤", await until(`${screen} === "listing" && document.activeElement === document.querySelector("#listing h2") && !document.querySelector("#sync").ariaDisabled && document.querySelector("#listing [data-main=luk]").ariaPressed === "true"`), await listing.main());
await listing.type({ stat: 60 }); await listing.shows("추가옵션 60급"); await forget(); ok("키를 지우면 적은 것도 지움", await ev(`${screen} === "key-setup"`) && await listing.grade() === "" && await ev(`[...document.querySelectorAll("#listing input")].every(x => x.value === "")`) && await listing.main() === "STR", `${await listing.grade()} ${await listing.main()}`);
nexon.mode = "500"; await submit(KEY); await until(`${screen} === "list-failed"`); await listing.open(); await listing.type({ stat: 10 }); ok("목록을 받지 못해도 셈", await listing.shows("추가옵션 10급")); nexon.mode = "ok"; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled && !document.querySelector("#switcher").hidden`);
await click("#switcher"); await click('#worlds [data-world=""]');

// 허수딜 기록. 적는 동안에는 넥슨을 부르지 않고, 저장하거나 스탯 받기를 누를 때 스탯과 장비 가운데 없는 것만 부른다. 기록은 이 브라우저에만 둔다.
const dummy = {
    is: `${screen} === "dummy-damage" && document.activeElement === document.querySelector("#dummy-damage h2")`,
    open: async () => { await click("#open-dummy-damage"); await until(dummy.is); },
    part: name => `#dummy-damage [data-part=${name}]`,
    name: () => ev(`document.querySelector("#dummy-damage select").selectedOptions[0]?.textContent ?? ""`),
    pick: name => ev(`(() => { const select = document.querySelector("#dummy-damage select"); select.value = [...select.options].find(x => x.textContent.startsWith("${name} ")).value; select.dispatchEvent(new Event("change", { bubbles: true })); })()`),
    type: values => ev(`(() => { for (const [name, value] of Object.entries(${JSON.stringify(values)})) { const input = document.querySelector("#dummy-damage [data-name=" + name + "]"); input.value = value; input.dispatchEvent(new Event("input", { bubbles: true })); } })()`),
    values: () => ev(`[...document.querySelectorAll("#dummy-damage [data-name]")].map(x => x.value).join("|")`),
    potions: () => ev(`[...document.querySelectorAll("#dummy-damage [data-potion]:checked")].map(x => x.dataset.potion).join()`),
    gains: () => ev(`[...document.querySelectorAll("#dummy-damage .potion:has(:checked)")].map(x => x.querySelector(".potion-name").textContent + " " + (x.querySelector("strong")?.textContent ?? "")).join("|")`),
    total: () => text(dummy.part("total")),
    notice: () => text("#dummy-damage .potion-notice"),
    receive: "#dummy-damage [data-act=receive]",
    receives: () => ev(`(() => { const button = document.querySelector("#dummy-damage [data-act=receive]"); return !button || button.hidden ? "" : button.textContent; })()`),
    result: () => ev(`[...document.querySelectorAll(".dummy-result p")].map(x => x.textContent).join("|")`),
    shows: start => until(`[...document.querySelectorAll(".dummy-result p")].map(x => x.textContent).join("|").startsWith(${JSON.stringify(start)})`),
    status: () => text(dummy.part("status")),
    save: async () => { await click(dummy.part("save")); await until(`!document.querySelector("${dummy.part("save")}").ariaDisabled`); },
    saved: async () => JSON.parse(await ev("localStorage.dummies ?? null") ?? "{}"),
    line: () => text("#panel-overview .dps p"),
    lineIs: start => until(`document.querySelector("#panel-overview .dps p")?.textContent.startsWith(${JSON.stringify(start)})`),
    help: () => text("#dps-tip"),
};
const beforeDummy = ours.length;
await click(`${card(0)} .pick`); await until(at("overview", "시험0")); await settled(); await click("#panel-overview .help");
cost = await spent(async () => { await click("#dps-tip [data-act=write-dummy]"); await until(`${dummy.is} && !!document.querySelector("#dummy-damage [data-potion]")`); }); ok("도움말의 허수딜 적기로 보던 캐릭터의 기록을 엶", cost === "0 1" && await dummy.name() === "시험0 · 스카니아 Lv.290" && await dummy.values() === "|" && await dummy.result() === "" && await text(dummy.part("empty")) === "피해량과 시간을 적으면 DPS가 나옵니다." && !await helpOpen(), `${cost} ${await dummy.name()} ${await dummy.values()}`);
ok("허수딜 줄만 골라짐", await ev(`[...document.querySelectorAll("aside [aria-current]")].map(x => x.id).join()`) === "open-dummy-damage"); ok("저장한 것이 없으면 지우기와 개요 보기가 없음", await ev(`document.querySelector("${dummy.part("remove")}").hidden && document.querySelector("${dummy.part("overview")}").hidden`));
ok("고를 캐릭터는 모두", await ev(`document.querySelector("#dummy-damage select").options.length`) === characters.length); ok("물약은 접어 두고 처음에는 흙도핑", await ev(`!document.querySelector("#dummy-damage details[open]")`) && await dummy.potions() === "seiram,extreme,red-star", await dummy.potions()); await loaded(); await shot("dummy-empty-1200"); await click("#dummy-potions summary");
await dummy.save(); ok("비었으면 저장하지 않음", await dummy.status() === "총 피해량과 측정 시간을 적어 주세요." && Object.keys(await dummy.saved()).length === 0, await dummy.status());
await dummy.type({ damage: "많이", time: "2분" }); ok("못 알아들으면 알림", await dummy.shows("2분|총 피해량을 알아듣지 못했습니다.")); await dummy.save(); ok("못 읽는 것은 저장하지 않음", await dummy.status() === "적은 것을 확인해 주세요." && Object.keys(await dummy.saved()).length === 0);
nexon.calls.length = 0; await dummy.type({ damage: "1조 2,345억 6789만", time: "2분" }); ok("적으면 노도핑과 도핑한 값이 바로 나옴", await dummy.shows("1조 2345억 6789만 · 2분|노도핑 DPS|102.9억|도핑 적용 1") && /노도핑보다 \+\d+\.\d%\)\|장비에서 읽은 공격력% \d+%$/.test(await dummy.result()), await dummy.result());
ok("고쳐 적으면 앞의 알림이 사라짐", await dummy.status() === ""); ok("켠 물약마다 늘리는 정도", /^세이람의 영약 \+\d+\.\d%\|익스트림 레드·블루 \+5\.\d%\|반짝이는 빨간별 \+5\.\d%$/.test(await dummy.gains()), await dummy.gains());
await click("#dummy-damage [data-potion=boss-killer]"); ok("함께 쓸 수 없는 물약은 꺼지고 값이 바뀜", await dummy.potions() === "seiram,extreme,boss-killer" && await until(`document.querySelector(".dummy-result").textContent.includes(document.querySelector("${dummy.part("total")}").textContent)`), await dummy.potions()); ok("저절로 꺼진 물약과 까닭을 알림", await dummy.notice() === "함께 먹을 수 없어 꺼졌습니다: 반짝이는 빨간별", await dummy.notice()); ok("켠 물약은 일정 탭과 나눠 씀", await ev("localStorage.potions") === '["seiram","extreme","boss-killer"]');
await click("#dummy-damage [data-potion=penetration]"); ok("고급 비약은 셋 가운데 하나만", await dummy.potions() === "seiram,extreme,penetration", await dummy.potions()); ok("방무 물약은 수련장의 방어율로 셈함", await until(`document.querySelector("#dummy-damage .potion:has([data-potion=penetration]) strong")?.textContent === "+12.3%"`), await dummy.gains()); await loaded(); await shot("dummy-open-1200"); await click("#dummy-damage [data-pick=none]"); ok("모두 끄면 노도핑만", await until(`document.querySelectorAll(".dummy-result p").length === 3 && document.querySelector("${dummy.part("total")}").textContent === ""`) && await dummy.notice() === "", await dummy.result()); await click("#dummy-damage [data-pick=cheap]"); await dummy.save();
const [entryLabel, entry] = Object.entries(await dummy.saved())[0]; ok("이름표로, 적은 것과 측정일과 그때의 스탯을 저장", /^[0-9a-f]{64}$/.test(entryLabel) && entry.damage === "1조 2,345억 6789만" && entry.date === await ev("new Date(Date.now() + 9 * 3600000).toISOString().slice(0, 10)") && entry.state.power === 12345678 && Object.keys(entry).sort().join() === "damage,date,state,time", JSON.stringify(entry));
ok("개요에서 받은 스탯과 장비가 있으면 부르지 않음", nexon.calls.length === 0 && await dummy.status() === "저장했습니다.", `${nexon.calls.length} ${await dummy.status()}`); await loaded(); await shot("dummy-1200");
const dummyDate = entry.date.replace(/^\d+-0?(\d+)-0?(\d+)$/, "$1월 $2일"), dayText = `${dummyDate} 측정`;
// 앞의 시험이 브라우저의 시계를 돌려 서버와 해가 다를 수 있다. 그때는 해도 적는다.
const lineText = `내 허수딜 102.9억 · ${Number(entry.date.slice(0, 4)) === new Date(Date.now() + 9 * 3600000).getUTCFullYear() ? "" : `${entry.date.slice(0, 4)}년 `}${dayText}`;
await click("#dummy-potions summary"); cost = await spent(async () => { await click(dummy.part("overview")); await until(at("overview", "시험0")); await dummy.lineIs("내 허수딜"); }); ok("개요 보기를 누르면 개요에 허수딜", await dummy.line() === lineText && cost.startsWith("0 "), `${await dummy.line()} ${cost}`);
await settled(); await click("#panel-overview .help"); ok("도움말에 실전 예상 DPS 와 고치기", (await dummy.help()).includes("실전 예상 DPS 약") && /도핑 적용 [\d.,]+억 \(노도핑보다 \+/.test(await dummy.help()) && (await dummy.help()).endsWith("허수딜 고치기") && !(await dummy.help()).includes("고쳤습니다"), await dummy.help()); await sleep(100); await shot("overview-dummy-1200"); await press("Escape", "Escape", 27); ok("글자를 가리지 않음(허수딜)", await overlaps());
cost = await spent(async () => { await click("#tab-equipment"); await until(at("equipment", "시험0")); await settled(); await click("#tab-overview"); await settled(); }); ok("그대로면 개요를 다시 그리지 않음", !ours.slice(-2).some(({ url }) => url.endsWith("/dummy-damage")) && await dummy.line() === lineText, cost);
// 측정한 뒤 전투력이 달라졌다. 1234만 5678 ÷ 1000만 의 1.1648 제곱이 1.278 이다.
await ev(`localStorage.setItem("dummies", JSON.stringify({ [${JSON.stringify(entryLabel)}]: ${JSON.stringify({ ...entry, state: { ...entry.state, power: 10_000_000 } })} }))`); await ev(`window.dispatchEvent(new Event("focus"))`);
ok("전투력이 달라졌으면 고친 값과 까닭", await dummy.lineIs("내 허수딜 131.5억") && (await dummy.help()).includes("잰 값은 102.9억이고, 그 뒤 전투력이 달라져(1000만 → 1234만 5678) 그만큼 고쳤습니다. 20% 이상 달라졌으니"), `${await dummy.line()} ${await dummy.help()}`);
await dummy.open(); ok("다른 데서 고친 기록으로 채움", await dummy.values() === "1조 2,345억 6789만|2분" && await dummy.status() === `${dummyDate}에 측정한 기록이 저장되어 있습니다.`, `${await dummy.values()} ${await dummy.status()}`);
await dummy.save(); ok("그대로 다시 저장하면 그때의 전투력을 둠", Object.values(await dummy.saved())[0].state.power === 10_000_000); await dummy.type({ damage: "1조" }); await dummy.save(); ok("피해량을 고치면 지금의 전투력", Object.values(await dummy.saved())[0].state.power === 12_345_678);
for (const [w, h] of [[1040, 680], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await ev(`document.querySelector("#dummy-damage .tool-body").scrollTop = 0; scrollTo(0, 0)`); ok(`허수딜 기록 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`dummy-${w}`, w < 700);
    if (w === 360) { await click("#dummy-potions summary"); await click("#dummy-form summary"); await shot("dummy-open-360", true); const tiny = await smallTargets(); ok("펼친 물약 칸도 32px", tiny === "" && await noScroll(), tiny); await click("#dummy-potions summary"); }
    if (w < 700) { const tiny = await smallTargets(); ok(`허수딜 기록 ${w} 누르는 곳 32px`, tiny === "", tiny); }
}
await dummy.type({ damage: "1234조 5678억", time: "119초" }); await dummy.save(); await move("back", at("overview", "시험0")); await dummy.lineIs("내 허수딜 10.37조"); await settled();
for (const [w, h] of [[320, 640], [360, 740]]) { await size(w, h); await sleep(200); ok(`긴 허수딜도 ${w} 에 들어감`, await overlaps() && await noScroll() && await ev(`(() => { const p = document.querySelector("#panel-overview .help").getBoundingClientRect(); return p.right <= document.querySelector("#panel-overview .banner").getBoundingClientRect().right - 8; })()`), await dummy.line()); }
await click("#panel-overview .help"); await sleep(100); ok("허수딜 도움말 360 화면 안", await ev(`(() => { const r = document.querySelector("#dps-tip").getBoundingClientRect(); return r.left >= 0 && r.right <= innerWidth && r.bottom <= innerHeight; })()`) && await noScroll()); const tinyHelp = await smallTargets(); ok("도움말의 버튼 32px", tinyHelp === "", tinyHelp); await loaded(); await shot("overview-dummy-360"); await press("Escape", "Escape", 27); await size(1200, 800);
// 스탯을 받은 적이 없는 캐릭터.
await dummy.open(); nexon.calls.length = 0; await dummy.pick("시험9"); ok("다른 캐릭터를 고르면 빈 칸", await dummy.values() === "|" && nexon.calls.length === 0); await dummy.type({ damage: "12조", time: "1:40" }); ok("스탯이 없으면 도핑을 셈하지 못한다고 함", await until(`document.querySelector(".dummy-result")?.textContent.includes("스탯이 없어 도핑을 계산하지 못했습니다. 저장하면")`), await dummy.result());
await dummy.save(); ok("저장할 때 스탯과 장비만 부름", nexon.calls.map(call => call.name).join() === "stat,item-equipment" && await dummy.status() === "저장했습니다." && await dummy.shows("12조 · 1분 40초|노도핑 DPS|1,200억|도핑 적용 1,"), `${nexon.calls.map(call => call.name)} ${await dummy.status()}`);
await dummy.type({ damage: "13조" }); await dummy.save(); ok("다시 저장해도 더 부르지 않음", nexon.calls.length === 2); await click("#switcher"); await click('#worlds [data-world=""]'); await click(`${card(9)} .pick`); await until(at("overview", "시험9")); await settled(); ok("받은 스탯은 개요에서도 씀", nexon.calls.map(call => call.name).join() === "stat,item-equipment,basic" && (await dummy.line()).startsWith("내 허수딜 1,300억"), `${nexon.calls.map(call => call.name)} ${await dummy.line()}`);
await dummy.open(); await dummy.pick("시험10"); nexon.answers = { "stat 10": { status: 500, body: "<html>" } }; await dummy.type({ damage: "12조", time: "120" }); await dummy.save(); ok("스탯을 받지 못해도 저장하고 알림", (await dummy.status()).startsWith("저장했습니다. 전투력은 함께 저장하지 못했습니다.") && Object.values(await dummy.saved()).some(record => record.damage === "12조" && !record.state), await dummy.status()); nexon.answers = {};
await until(`document.querySelector("${dummy.receive}")?.hidden === false`); nexon.answers = { "item-equipment 10": { status: 500, body: "<html>" } }; await click(dummy.receive); ok("스탯만 받아도 스탯을 받지 못한 까닭은 지움", await until(`document.querySelector("${dummy.receive}").textContent === "장비 받기 · 호출 1건"`) && await dummy.status() === "저장했습니다. 전투력은 함께 저장하지 못했습니다." && (await text(dummy.part("lack"))).startsWith("장비를 받지 못했습니다."), `${await dummy.status()} ${await dummy.receives()}`); nexon.answers = {};
await click(dummy.receive); ok("그 뒤에 받으면 까닭은 지우고 전투력이 없다는 말은 남김", await until(`document.querySelector("${dummy.part("status")}").textContent === "저장했습니다. 전투력은 함께 저장하지 못했습니다."`) && await until(`document.querySelector("${dummy.receive}")?.hidden !== false`), `${await dummy.status()} ${await dummy.receives()}`);
await dummy.save(); ok("다시 저장하면 전투력을 채움", await dummy.status() === "저장했습니다." && Object.values(await dummy.saved()).every(record => record.state?.power === 12_345_678), await dummy.status());
// 피해량이 없어도 스탯만 받으면 칸마다의 숫자가 나온다. 둘 다 받은 뒤에는 저장해도 부르지 않는다.
nexon.calls.length = 0; await dummy.pick("시험11"); await until(`document.querySelector("${dummy.receive}")?.hidden === false`); await click("#dummy-potions summary"); ok("고르기만 해서는 부르지 않고 몇 건을 부를지 적음", nexon.calls.length === 0 && await dummy.receives() === "스탯 받기 · 호출 2건" && await dummy.total() === "", await dummy.receives()); await loaded(); await shot("dummy-nostat-1200");
nexon.answers = { "stat 11": { status: 500, body: "<html>" } }; await click(dummy.receive); ok("스탯을 받지 못하면 장비는 부르지 않고 버튼 옆에 알림", await until(`document.querySelector("${dummy.part("lack")}").textContent.startsWith("스탯을 받지 못했습니다.")`) && !nexon.calls.some(call => call.name === "item-equipment") && await dummy.receives() === "스탯 받기 · 호출 2건", await text(dummy.part("lack")));
nexon.calls.length = 0; nexon.answers = { "item-equipment 11": { status: 500, body: "<html>" } }; await ev(`document.querySelector("${dummy.receive}").focus()`); await click(dummy.receive); ok("장비만 받지 못하면 80%로 가정하고 장비만 다시 받게 함", await until(`document.querySelector("${dummy.receive}")?.textContent === "장비 받기 · 호출 1건"`) && (await text(dummy.part("lack"))).startsWith("장비를 받지 못했습니다.") && (await text("#dummy-damage .potion-note")).includes("공격력% 80%로 가정") && /^\+\d/.test(await dummy.total()) && await ev(`document.activeElement.matches("${dummy.receive}")`), await text("#dummy-damage .potion-note"));
nexon.calls.length = 0; nexon.answers = {}; await click(dummy.receive); ok("다 받으면 버튼이 사라지고 장비에서 읽은 값으로 셈함", await until(`document.querySelector("#dummy-damage .potion-note").textContent.includes("장비에서 읽은 공격력%")`) && await dummy.receives() === "" && nexon.calls.map(call => call.name).join() === "item-equipment" && await text(dummy.part("lack")) === "" && await ev(`document.activeElement.matches("#dummy-potions summary")`), `${nexon.calls.map(call => call.name)} ${await dummy.receives()}`);
nexon.calls.length = 0; await dummy.type({ damage: "12조", time: "120" }); await dummy.save(); ok("받아 둔 뒤에는 저장해도 부르지 않고 공격력%도 저장", nexon.calls.length === 0 && await dummy.status() === "저장했습니다." && Object.values(await dummy.saved()).some(record => typeof record.state?.damage.attackPercent?.value === "number"), await dummy.status()); await click(dummy.part("remove"));
// 셈하지 못하면 앞의 숫자를 지운다. 두면 누구의 것인지, 무엇을 켠 것인지 알 수 없다.
const dummyNumbers = async () => [await dummy.total(), await dummy.gains(), await text("#dummy-damage .potion-note"), await dummy.receives()].join("/"), isFailed = `document.querySelector("${dummy.part("result")}").textContent.startsWith("서버에 연결하지 못했습니다.")`;
const isNumbered = async () => /^\+[\d.]+%\/.+장비에서 읽은 공격력% [\d.]+%\/$/.test(await dummyNumbers()), wasNumbered = await isNumbered(); await block("fragments/dummy-damage"); await click("#dummy-damage [data-pick=none]"); await until(isFailed); ok("서버에 닿지 않으면 켠 물약의 합계를 지움", wasNumbered && await dummyNumbers() === "///" && await text("#dummy-damage .potion:has([data-potion=honor]) [data-live]") === "공마 60", await dummyNumbers());
await unblock(); await click("#dummy-damage [data-pick=cheap]"); ok("다시 닿으면 숫자가 돌아옴", await until(`document.querySelector("${dummy.part("total")}").textContent !== ""`) && await isNumbered(), await dummyNumbers());
await block("fragments/dummy-damage"); await dummy.pick("시험12"); await until(isFailed); ok("그때 다른 캐릭터를 골라도 앞 캐릭터의 숫자가 남지 않음", (await dummy.name()).startsWith("시험12 ") && await dummyNumbers() === "/세이람의 영약 |익스트림 레드·블루 |반짝이는 빨간별 //" && await dummy.potions() === "seiram,extreme,red-star", await dummyNumbers()); await loaded(); await shot("dummy-failed-1200"); await unblock(); await dummy.pick("시험11"); await until(`document.querySelector("${dummy.part("total")}").textContent !== ""`);
ok("물약 그림이 모두 보임", await ev(`(() => { for (const image of document.querySelectorAll("#dummy-damage .potion img")) image.loading = "eager"; })()`) === undefined && await until(`[...document.querySelectorAll("#dummy-damage .potion img")].length === 17 && [...document.querySelectorAll("#dummy-damage .potion img")].every(x => x.naturalWidth > 0)`));
await ev(`document.querySelector("#dummy-damage .potion:has([data-potion=blue-star]) img").src = "/potion/none.png"`); ok("그림을 받지 못하면 이름의 첫 글자", await until(`(() => { const art = document.querySelector("#dummy-damage .potion:has([data-potion=blue-star]) .potion-art"); return !art.querySelector("img") && art.innerText.trim() === "파"; })()`)); await click("#dummy-potions summary"); await dummy.pick("시험10");
await click(dummy.part("remove")); ok("지우면 기록만 사라지고 적은 것은 남음", await dummy.status() === "기록을 지웠습니다." && await dummy.values() === "12조|120" && Object.keys(await dummy.saved()).length === 2 && await ev(`document.querySelector("${dummy.part("remove")}").hidden && document.activeElement === document.querySelector("${dummy.part("save")}")`), await dummy.status());
// 잘못 지운 것은 그대로 되살리고, 새로 잰 값을 저장할 때는 오래된 스탯과 장비를 다시 받는다.
const dummyClock = await ev("window.name"), tenthLabel = await ev(`import(${MODULES} + "choices.js").then(({ labelOf }) => labelOf("SECRET-OCID-10"))`), tenthRecord = async () => (await dummy.saved())[tenthLabel], calledNow = () => nexon.calls.map(call => call.name).join();
await dummy.save(); const oldRecord = await tenthRecord(); Object.assign(oldRecord, { date: "2025-11-02", state: { ...oldRecord.state, power: 10_000_000 } }); await ev(`localStorage.setItem("dummies", ${JSON.stringify(JSON.stringify({ ...await dummy.saved(), [tenthLabel]: oldRecord }))})`); await dummy.pick("시험9"); await dummy.pick("시험10"); ok("지난해에 잰 기록에는 해를 적음", await dummy.status() === "2025년 11월 2일에 측정한 기록이 저장되어 있습니다.", await dummy.status());
await click(dummy.part("remove")); const isGone = await tenthRecord() === undefined; await dummy.save(); ok("지운 것을 그대로 다시 저장하면 잰 날과 그때의 전투력이 돌아옴", isGone && JSON.stringify(await tenthRecord()) === JSON.stringify(oldRecord), JSON.stringify(await tenthRecord()));
await later(); nexon.calls.length = 0; await dummy.save(); ok("같은 측정이면 15분이 지나도 부르지 않음", nexon.calls.length === 0 && (await tenthRecord()).state.power === 10_000_000, calledNow());
const strongStat = JSON.parse(fixture("stat")); strongStat.final_stat.find(x => x.stat_name === "전투력").stat_value = "20000000"; nexon.answers = { "stat 10": { body: JSON.stringify(strongStat) } };
await dummy.type({ damage: "15조" }); await dummy.save(); ok("새로 잰 값이면 15분이 지난 스탯과 장비를 다시 받음", calledNow() === "stat,item-equipment" && (await tenthRecord()).state.power === 20_000_000 && await dummy.status() === "저장했습니다.", `${calledNow()} ${JSON.stringify((await tenthRecord()).state?.power)}`);
const lastTime = `지난번(2025년 11월 2일)보다 +${((15 / 12 - 1) * 100).toFixed(1)}%, 전투력은 +100.0%`, tenthBefore = async () => (await dummy.saved())[`${tenthLabel} before`]; ok("지난번에 잰 것과 견줌", await until(`document.querySelector(".dummy-result")?.textContent.includes(${JSON.stringify(lastTime)})`), await dummy.result());
for (const w of [1200, 360]) { await size(w, 800); ok(`견준 줄이 폭에 들어감 ${w}`, await noScroll()); await ev(`document.querySelector(".dummy-result").scrollIntoView({ block: "center" })`); await shot(`dummy-change-${w}`); } await size(1200, 800);
await click(dummy.part("remove")); const isBeforeGone = await tenthBefore() === undefined; await dummy.save(); ok("지우면 지난번 것도 지우고, 그대로 되살리면 함께 돌아옴", isBeforeGone && JSON.stringify(await tenthBefore()) === JSON.stringify(oldRecord), JSON.stringify(await tenthBefore()));
await dummy.type({ time: "3분" }); ok("저장하기 전에는 견주지 않음", await dummy.shows("15조 · 3분") && !(await dummy.result()).includes("지난번")); await dummy.save(); ok("시간이 다르면 견줄 수 없다고 적고, 같은 날 고쳐 적어도 지난번 것은 그대로", await until(`document.querySelector(".dummy-result")?.textContent.includes("지난번(2025년 11월 2일)과는 측정 시간이 달라 견줄 수 없습니다.")`) && JSON.stringify(await tenthBefore()) === JSON.stringify(oldRecord), await dummy.result()); await dummy.type({ time: oldRecord.time });
await later(); nexon.answers = { "item-equipment 10": { status: 500, body: "<html>" } }; await dummy.type({ damage: "155조" }); await dummy.save(); ok("장비만 다시 받지 못하면 전에 받은 공격력%로 셈했다고 알림", (await dummy.status()).startsWith("저장했습니다. 장비를 새로 받지 못해 전에 받은 공격력%로 계산했습니다.") && await until(`document.querySelector("#dummy-damage .potion-note").textContent.includes("장비에서 읽은 공격력%")`), await dummy.status());
await later(); nexon.answers = { "stat 10": { status: 500, body: "<html>" } }; await dummy.type({ damage: "16조" }); await dummy.save(); ok("다시 받지 못하면 옛 전투력을 저장하지 않음", (await dummy.status()).startsWith("저장했습니다. 전투력은 함께 저장하지 못했습니다.") && (await tenthRecord()).damage === "16조" && !(await tenthRecord()).state, await dummy.status());
nexon.answers = { stat: { wait: 600 } }; await dummy.type({ damage: "17조" }); await click(dummy.part("save")); await sleep(200); await dummy.type({ damage: "18조" }); await until(`!document.querySelector("${dummy.part("save")}").ariaDisabled`);
ok("저장하는 동안 고친 값은 저장하지 않았다고 알림", await dummy.status() === "저장하는 동안 고친 값은 저장하지 않았습니다. 다시 저장해 주세요." && (await tenthRecord()).damage === "17조" && await dummy.values() === "18조|120", `${await dummy.status()} ${(await tenthRecord()).damage}`);
nexon.answers = {}; await dummy.save(); ok("다시 저장하면 고친 값", await dummy.status() === "저장했습니다." && (await tenthRecord()).damage === "18조", await dummy.status()); await click(dummy.part("remove")); await ev(`void (window.name = "${dummyClock}")`);
// 다른 창에서 고치거나 지운다.
await dummy.pick("시험9"); await ev(`(() => { const other = window.open("/notices"), saved = JSON.parse(localStorage.dummies); for (const record of Object.values(saved)) record.time = "3분"; other.localStorage.setItem("dummies", JSON.stringify(saved)); other.close(); })()`); ok("다른 창에서 고친 것을 따라감", await until(`document.querySelector("#dummy-damage [data-name=time]").value === "3분"`), await dummy.values()); await ev(`(() => { const other = window.open("/notices"); other.localStorage.setItem("potions", '["honor"]'); other.close(); })()`); ok("다른 창에서 켠 물약도 따라감", await until(`document.querySelector("#dummy-damage .potion:has([data-potion=honor]) :checked") !== null`) && await dummy.potions() === "honor", await dummy.gains()); await click("#dummy-potions summary"); await click("#dummy-damage [data-pick=cheap]"); await click("#dummy-potions summary");
// 개요가 조각을 기다리는 사이에 옮겨 온다.
await click("#switcher"); await click('#worlds [data-world=""]'); await hold("fragments/overview"); await click(`${card(14)} .pick`); await isHeld(); await dummy.open(); await dummy.type({ damage: "12조" }); await until(`!!document.querySelector("#dummy-damage .dummy-result")`); const wasLacking = await dummy.receives(); await release();
ok("개요가 스탯을 받는 사이에 열어도 받는 대로 버튼이 바뀌고 적던 것은 남음", wasLacking === "스탯 받기 · 호출 2건" && await until(`document.querySelector("${dummy.receive}")?.textContent === "장비 받기 · 호출 1건"`) && (await dummy.name()).startsWith("시험14 ") && await dummy.values() === "12조|", `${wasLacking} ${await dummy.receives()} ${await dummy.name()} ${await dummy.values()}`);
await ev(`localStorage.setItem("dummies", '{"${entryLabel}":{"damage":1}}')`); await click("#switcher"); await click(`${card(0)} .pick`); await until(at("overview", "시험0")); ok("깨진 기록이면 실전 예상 DPS", await dummy.lineIs("실전 예상 DPS 약"), await dummy.line()); await settled();
await dummy.open(); await dummy.type({ damage: "12조", time: "2분" }); await dummy.save(); await cdp("Page.reload"); ok("허수딜 기록에서 F5", await until(`${dummy.is} && !document.querySelector("#sync").ariaDisabled`)); await dummy.pick("시험0"); ok("기록은 F5 에도 남음", await dummy.values() === "12조|2분", await dummy.values());
const dummyPosts = ours.slice(beforeDummy).filter(({ url }) => url.endsWith("/fragments/dummy-damage")).map(({ postData }) => postData); ok("우리 서버에 키, 이름, 식별자, 이름표를 보내지 않음", dummyPosts.length > 0 && dummyPosts.every(body => !/SECRET|시험\d|fake-key/.test(body) && !body.includes(entryLabel)));
await dummy.pick("시험8"); nexon.answers = { "item-equipment 8": { status: 500, body: "<html>" } }; await dummy.type({ damage: "12조", time: "2분" }); await dummy.save(); const assumed = await dummy.status(); await until(`document.querySelector("${dummy.receive}")?.hidden === false`); await click(dummy.receive); await until(`document.querySelector("${dummy.part("lack")}").textContent !== ""`); const lacked = await text(dummy.part("lack")); nexon.answers = {};
await click("#switcher"); await click('#worlds [data-world=""]'); await click(`${card(8)} .pick`); await until(at("overview", "시험8")); await settled(); await click("#tab-equipment"); await until(at("equipment", "시험8")); await settled(); nexon.calls.length = 0;
await dummy.open(); ok("장비 탭에서 받아 둔 장비가 있으면 버튼 없이 바로 셈함", await until(`document.querySelector("#dummy-damage .potion-note").textContent.includes("장비에서 읽은 공격력%")`) && (await dummy.name()).startsWith("시험8 ") && await dummy.receives() === "", await dummy.name()); ok("다른 탭에서 받은 뒤에도 받지 못한 까닭을 지움", assumed.startsWith("저장했습니다. 장비의 공격력%는 받지 못해 가정한 값으로 계산했습니다.") && await dummy.status() === "저장했습니다.", `${assumed} / ${await dummy.status()}`); ok("받기 버튼 옆의 까닭도 지움", lacked.startsWith("장비를 받지 못했습니다.") && await text(dummy.part("lack")) === "", `${lacked} / ${await text(dummy.part("lack"))}`); await dummy.type({ damage: "12조", time: "2분" }); await dummy.save(); ok("그때는 저장해도 부르지 않음", nexon.calls.length === 0 && await dummy.status() === "저장했습니다.", nexon.calls.map(call => call.name).join()); await click(dummy.part("remove"));
nexon.answers = { "stat 12": refuse("OPENAPI00005") }; await dummy.pick("시험12"); await dummy.type({ damage: "12조", time: "2분" }); await click(dummy.part("save")); ok("저장하다 키가 거절되면 입력으로", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.includes("올바르지")`)); nexon.answers = {}; ok("거절된 것만으로는 기록을 지우지 않음", Object.keys(await dummy.saved()).length === 1);
await submit(KEY); await until(`["character", "picker"].includes(${screen})`); await idle(); await dummy.open(); await dummy.type({ damage: "9조" }); ok("키 지우기의 글에 허수딜 기록과 일정에서 고른 것", /허수딜 기록, 일정과 .*에서 고른 것도 지워지고/.test(await text("#forget-question")), await text("#forget-question")); const hadPotions = await ev(`localStorage.setItem("symbols", "{}"), "potions" in localStorage`); await forget(); ok("키를 지우면 기록과 적은 것도 지움", await ev(`${screen} === "key-setup" && !("dummies" in localStorage)`) && await dummy.values() === "|" && await dummy.name() === "", await dummy.values()); ok("켠 물약과 심볼에 적은 수도 지움", hadPotions && await ev(`!("potions" in localStorage || "symbols" in localStorage)`));
await submit(KEY); await until(`["character", "picker"].includes(${screen})`); await idle(); await click("#switcher"); await click('#worlds [data-world=""]');

// 캐릭터 비교. 고르기만 해서는 부르지 않고, 누르면 없는 것만 부른다
await go(11); await open("overview"); await idle(); const comparing = {
    button: () => ev(`(() => { const button = document.querySelector("#compare form > button"); return button.hidden ? "" : button.textContent; })()`),
    status: () => text("#compare [data-part=status]"),
    picked: () => ev(`[...document.querySelectorAll("#compare select")].map(x => x.selectedOptions[0]?.textContent.split(" · ")[0]).join()`),
    pick: (at, name) => ev(`(() => { const select = document.querySelectorAll("#compare select")[${at}]; select.value = [...select.options].find(x => x.textContent.startsWith("${name} ·")).value; select.dispatchEvent(new Event("change", { bubbles: true })); })()`),
    row: name => ev(`(() => { const row = [...document.querySelectorAll("#compare tbody tr")].find(x => x.querySelector("th").textContent === "${name}"); return row && [...row.querySelectorAll("td")].map(x => x.textContent).join("|"); })()`),
    isDrawn: `document.querySelectorAll("#compare table").length === 3`,
    /** 닉네임 칸에서 Enter 를 누른다. */
    ask: async name => { await ev(`(() => { const input = document.querySelector("#compare input"); input.value = ${JSON.stringify(name)}; input.focus(); })()`); await press("Enter", "Enter", 13, "\r"); await sleep(50); },
    find: async name => { await comparing.ask(name); await until(`!document.querySelector("#compare fieldset button").ariaDisabled`); await sleep(100); },
    finder: () => ev(`["button", "input", ".error"].map(x => document.querySelector("#compare fieldset " + x)).map(x => x.value || x.textContent).join("|")`),
};
const strongPair = JSON.parse(fixture("stat")); strongPair.final_stat.find(x => x.stat_name === "전투력").stat_value = "24691356"; 
// 10번은 모자가 높고, 장갑이 낮고, 망토가 없다.
const otherGear = JSON.parse(fixture("item-equipment").replaceAll("https://example.com/icon", "https://open.api.nexon.com/static/maplestory/item/icon/A")); for (const key of Object.keys(otherGear).filter(key => Array.isArray(otherGear[key]))) otherGear[key] = otherGear[key].filter(x => x.item_equipment_slot !== "망토").map(x => ({ ...x, ...{ 모자: { item_name: "이름이 아주아주 길게 지어진 시험용 마법사 모자", starforce: "22", potential_option_grade: "레전드리" }, 장갑: { starforce: "1" } }[x.item_equipment_slot] }));
nexon.answers = { "stat 10": { body: JSON.stringify(strongPair) }, "item-equipment 10": { body: JSON.stringify(otherGear) } };
calledNames = await calledBy(async () => { await click("#open-compare"); await until(`${screen} === "compare"`); await comparing.pick(1, "시험10"); await sleep(200); });
ok("보던 캐릭터가 왼쪽이고 고르기만 하면 부르지 않음", calledNames === "" && await comparing.picked() === "시험11,시험10" && await comparing.button() === "비교하기 · 호출 5건", `${calledNames} ${await comparing.picked()} ${await comparing.button()}`); await shot("compare-before-1200");
calledNames = await calledBy(async () => { await click("#compare form > button"); await until(comparing.isDrawn); });
ok("없는 것만 불러 나란히 보임", calledNames === "basic,hexamatrix,hexamatrix,item-equipment,stat" && await comparing.button() === "" && await comparing.row("전투력") === "1234만 5678|2469만 1356 (더 높음)" && await text("#compare .compare-headline") === "시험10의 전투력이 2배 높습니다", `${calledNames} ${await comparing.row("전투력")} ${await text("#compare .compare-headline")}`);
for (const [w, h] of [[1200, 800], [360, 740], [320, 640]]) { await size(w, h); await loaded(); const tiny = await smallTargets("main"); ok(`캐릭터 비교 ${w}`, await noScroll() && (w > 700 ? await ev("document.documentElement.scrollHeight <= innerHeight") : tiny === ""), tiny); await shot(`compare-${w}`); await ev(`document.querySelector(".compare-gear").scrollIntoView()`); await shot(`compare-gear-${w}`); await ev(`document.querySelector(".compare-result").scrollIntoView()`); } await size(1200, 800);
ok("낮은 부위를 결론의 바로 아래에 적음", await ev(`[...document.querySelectorAll(".compare-headline ~ p")].map(x => x.textContent).join("|")`).then(line => /^시험10 쪽이 낮은 부위 \d+곳: .*장갑, 망토/.test(line)), await ev(`document.querySelector(".compare-summary").textContent`));
const gearLine = name => ev(`[...document.querySelectorAll(".compare-gear li")].find(x => x.querySelector(".gear-place").textContent === "${name}").textContent.replaceAll(/\\s+/g, " ").trim()`); ok("부위, 왼쪽, 오른쪽의 차례로 읽힘", /^모자시험11: 시험용 모자 1 ?★11 ?잠재 유니크.*시험10: 이름이 아주아주 길게 지어진 시험용 마법사 모자 ?★22 \(더 높음\) ?잠재 레전드리 \(더 높음\)/.test(await gearLine("모자")) && (await gearLine("망토")).endsWith("시험10: 비어 있음"), `${await gearLine("모자")} / ${await gearLine("망토")}`);
ok("부위별 장비의 세로줄이 위의 표와 맞음", await ev(`(() => { const edges = (row, [a, b, c]) => [a.getBoundingClientRect().right, b.getBoundingClientRect().left, b.getBoundingClientRect().right, c.getBoundingClientRect().left].map(Math.round).join(); const row = document.querySelector("#compare tbody tr").children, [place, left, right] = document.querySelector(".compare-gear li").children; return edges(0, row) === edges(0, [left, place, right]); })()`));
await comparing.pick(1, "시험11"); ok("같은 캐릭터면 까닭을 적음", await comparing.status() === "서로 다른 캐릭터를 골라 주세요" && await comparing.button() === "" && !await ev(comparing.isDrawn), await comparing.status());
cost = await spent(async () => { await comparing.pick(1, "시험10"); await until(comparing.isDrawn); }); ok("받아 둔 둘은 다시 부르지 않음", cost === "0 1", cost);
calledNames = await calledBy(() => go(10)); ok("비교하며 받은 것은 캐릭터를 열 때도 씀", calledNames === "", calledNames);
nexon.answers = { "stat 12": refuse("OPENAPI00007", 429) }; await click("#open-compare"); await comparing.pick(1, "시험12"); await click("#compare form > button"); ok("받지 못하면 까닭을 알리고 남은 것만 다시 부를 수 있음", await until(`document.querySelector("#compare [data-part=status]").textContent !== ""`) && await comparing.button() === "비교하기 · 호출 3건" && await comparing.status() === "다 받지 못했습니다. 넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요.", `${await comparing.status()} ${await comparing.button()}`);
ok("받은 것만으로 비교하고 없는 값은 비움", await until(comparing.isDrawn) && (await comparing.row("전투력")).endsWith("|-"), await comparing.row("전투력"));
nexon.answers = {}; await click("#compare form > button"); const isComplete = 'document.querySelector("#compare form > button").hidden && document.querySelector("#compare [data-part=status]").textContent === ""'; ok("다시 누르면 이어서 받음", await until(isComplete) && await until(`${comparing.isDrawn} && !document.querySelector("#compare tbody tr").textContent.includes("-")`), await comparing.status());
ok("공격력을 쓰는 직업과 마력을 쓰는 직업은 견주지 않음", /^공격력 [\d,]+\|마력 [\d,]+$/.test(await comparing.row("공격력·마력")), await comparing.row("공격력·마력"));
nexon.answers = { "stat 13": refuse("OPENAPI00009") }; await comparing.pick(1, "시험13"); await click("#compare form > button"); await until(comparing.isDrawn); ok("한 자료만 없으면 나머지를 마저 받아 비교함", await comparing.button() === "비교하기 · 호출 1건" && (await comparing.row("전투력")).endsWith("|-") && await comparing.row("스킬 코어") !== "-|-" && (await comparing.status()).startsWith("다 받지 못했습니다. 데이터가"), `${await comparing.button()} ${await comparing.row("스킬 코어")} ${await comparing.status()}`);
ok("견준 값을 받은 때를 이름 아래에 적음", await ev(`[...document.querySelectorAll("#compare .fetched")].map(x => /^\\d+월 \\d+일 \\d\\d:\\d\\d 조회$/.test(x.textContent)).join()`) === "true,true"); nexon.answers = {};
// 받은 지 오래된 것은 버튼에 몇 건인지 적고, 누를 때만 새로 받는다.
const compareClock = await ev("window.name"), isCompareButton = label => `(x => !x.hidden && x.textContent === "${label}" && !x.ariaDisabled)(document.querySelector("#compare form > button"))`, comparedAt = () => ev(`[...document.querySelector("#compare thead").querySelectorAll(".fetched")].map(x => x.textContent).join("|")`), saysOtherDays = () => ev(`[...document.querySelectorAll("#compare .compare-result p")].some(x => x.checkVisibility() && x.textContent === "조회한 날이 다릅니다")`);
await comparing.pick(1, "시험12"); await until(comparing.isDrawn); const freshButton = await comparing.button(), firstAt = await comparedAt(); cost = await spent(async () => { await later(); await returnToWindow(); await sleep(200); });
ok("켜 둔 채 15분이 지나면 버튼이 생기고 부르지는 않음", freshButton === "" && cost === "0 0" && await comparing.button() === "새로고침 · 호출 8건" && await comparing.status() === "" && !await ev(`document.querySelector("#compare form > button").matches(".primary")`), `${freshButton} ${cost} ${await comparing.button()}`); await shot("compare-stale-1200");
characters[12].character_level++; nexon.answers = { "stat 12": { body: JSON.stringify(strongPair) }, "hexamatrix 12": { body: '{"character_hexa_core_equipment":7}' }, "item-equipment 12": refuse("OPENAPI00009") }; const firstCores = await comparing.row("스킬 코어");
calledNames = await calledBy(async () => { await click("#compare form > button"); await until(isCompareButton("새로고침 · 호출 2건")); await until(`document.querySelector("#compare tbody tr").lastElementChild.textContent.startsWith("2469만 1356")`); });
ok("누르면 오래된 것을 새로 받고, 받지 못한 것과 풀리지 않은 것은 먼저 있던 값이 남음", calledNames === "basic,basic,hexamatrix,hexamatrix,item-equipment,item-equipment,stat,stat" && await comparing.button() === "새로고침 · 호출 2건" && (await comparing.status()).startsWith("다 받지 못했습니다. ") && (await comparing.row("전투력")).includes("|2469만 1356") && await comparing.row("스킬 코어") === firstCores && !(await comparing.row("스타포스 합계")).includes("-"), `${calledNames} / ${await comparing.button()} / ${await comparing.status()} / ${await comparing.row("전투력")} / ${await comparing.row("스킬 코어")} ${firstCores}`);
nexon.answers = {}; await ev(`document.querySelector("#compare form > button").focus()`); calledNames = await calledBy(async () => { await click("#compare form > button"); await until(`document.querySelector("#compare form > button").hidden`); }); ok("다시 누르면 그 둘만 받고 버튼이 사라짐", calledNames === "hexamatrix,item-equipment" && await comparing.status() === "" && await comparedAt() !== firstAt && await ev(`document.activeElement === document.querySelectorAll("#compare select")[1]`), `${calledNames} ${await comparedAt()} ${firstAt}`);
ok("새 레벨이 고르는 칸과 표에도", await ev(`document.querySelectorAll("#compare select")[1].selectedOptions[0].textContent`) === `시험12 · 스카니아 Lv.${characters[12].character_level}` && (await comparing.row("레벨")).startsWith(`${characters[10].character_level} (더 높음)|${characters[12].character_level}`), await comparing.row("레벨"));
calledNames = await calledBy(() => go(12)); ok("새로 받은 것은 캐릭터 화면에서도 씀", calledNames === "" && (await text(".page:not([hidden]) .experience")).startsWith(`Lv. ${characters[12].character_level}`) && await text(".switcher-subtitle") === `스카니아 · Lv.${characters[12].character_level}`, `${calledNames} ${await text(".page:not([hidden]) .experience")} ${await text(".switcher-subtitle")}`);
await later(); await open("overview"); await refresh(); await idle(); await settled(); await click("#open-compare"); await until(comparing.isDrawn); ok("다른 화면에서 새로 받은 것은 세지 않음", await comparing.picked() === "시험12,시험10" && await comparing.button() === "새로고침 · 호출 5건", `${await comparing.picked()} ${await comparing.button()}`);
nexon.answers = { "basic 12": { wait: 600 }, hexamatrix: { wait: 600 } }; await click("#compare form > button"); await sleep(100); const isKeptDrawn = await ev(comparing.isDrawn) && await comparing.button() === "불러오는 중"; await comparing.pick(1, "시험11"); await until(`!document.querySelector("#compare form > button").ariaDisabled`, 15000); await until(comparing.isDrawn); ok("새로 받는 사이 다른 캐릭터를 고르면 그 둘의 화면", isKeptDrawn && await comparing.picked() === "시험12,시험11" && await comparing.status() === "" && /^새로고침 · 호출 \d건$/.test(await comparing.button()), `${isKeptDrawn} ${await comparing.status()} ${await comparing.button()}`);
nexon.answers = {}; cost = await spent(async () => { await comparing.pick(1, "시험10"); await until(comparing.isDrawn); await sleep(200); }); ok("누를 때의 둘은 끝까지 받음", cost === "0 1" && await comparing.button() === "", `${cost} ${await comparing.button()}`);
await hold("fragments/compare"); await comparing.pick(1, "시험11"); await isHeld(); await comparing.pick(1, "시험10"); await release(); await sleep(300); const headNames = await ev(`[...document.querySelector("#compare thead").querySelectorAll("th")].map(x => x.firstChild.textContent.trim()).join()`); ok("그리는 사이 고른 것을 되돌리면 되돌린 둘의 화면", await comparing.picked() === "시험12,시험10" && headNames === "시험12,시험10", `${await comparing.picked()} ${headNames}`);
// 우리 서버가 그리지 못하면 넥슨을 부르지 않고 다시 그린다.
await block("fragments/compare", ["Fetch.fulfillRequest", { responseCode: 503 }]); await comparing.pick(1, "시험12"); await comparing.pick(1, "시험10"); ok("그리지 못하면 까닭과 다시 누를 버튼을 보임", await until(isCompareButton("다시 시도")) && await comparing.status() === "화면을 그리지 못했습니다. 잠시 뒤 다시 시도해 주세요.", `${await comparing.status()} ${await comparing.button()}`); await shot("compare-undrawn-1200"); await unblock();
cost = await spent(async () => { await ev(`document.querySelector("#compare form > button").focus()`); await click("#compare form > button"); await until(comparing.isDrawn); }); ok("다시 누르면 부르지 않고 그림", cost === "0 1" && await comparing.button() === "" && await comparing.status() === "" && await ev(`document.activeElement === document.querySelectorAll("#compare select")[1]`), `${cost} ${await comparing.button()} ${await comparing.status()}`);
await later(); await returnToWindow(); nexon.answers = { "hexamatrix 12": refuse("OPENAPI00009") }; await click("#compare form > button"); await until(isCompareButton("새로고침 · 호출 1건")); nexon.answers = { "hexamatrix 12": { body: '{"character_hexa_core_equipment":7}' } }; await block("fragments/compare", ["Fetch.fulfillRequest", { responseCode: 503 }]); await click("#compare form > button"); await until(isCompareButton("다시 시도")); await unblock(); await click("#compare form > button"); ok("다시 그려도 풀리지 않는 것이면 그것만 새로 받을 수 있음", await until(isCompareButton("새로고침 · 호출 1건")) && (await comparing.status()).startsWith("다 받지 못했습니다. ") && await ev(comparing.isDrawn), `${await comparing.status()} ${await comparing.button()}`); nexon.answers = {}; await click("#compare form > button"); await until(`document.querySelector("#compare form > button").hidden`);
await go(12); await open("overview"); await refresh(); await idle(); await settled(); await later(10); await open("hexa"); await click("#refresh"); await idle(); await settled(); await later(7); characters[12].character_level++; await click("#open-compare"); await until(comparing.isDrawn); await click("#compare form > button"); await until(`document.querySelector("#compare form > button").hidden`); await go(12); await click("#open-compare"); await until(comparing.isDrawn); ok("새로 받으며 레벨이 오른 캐릭터를 보고 와도 견주던 것이 남음", await ev(comparing.isDrawn) && await comparing.button() === "", await comparing.button()); characters[12].character_level--;
ok("같은 날 받았으면 알리지 않음", !await saysOtherDays()); await later(24 * 60); await comparing.pick(1, "시험15"); await click("#compare form > button"); await until(comparing.isDrawn); ok("조회한 날이 다르면 알림", await saysOtherDays() && await comparing.button() === "새로고침 · 호출 4건", await comparing.button());
for (const w of [1200, 360]) { await size(w, 800); await loaded(); ok(`오래된 비교 ${w}`, await noScroll()); await shot(`compare-other-days-${w}`); } await size(1200, 800);
await go(12); await open("overview"); await refresh(); await idle(); await settled(); await open("symbols"); await later(); nexon.answers = { "basic 12": { body: JSON.stringify({ ...JSON.parse(fixture("basic")), ...characters[12], ocid: undefined, character_image: LOOK_ADDRESS + 12, character_exp_rate: "77.777" }) } }; await click("#open-compare"); await until(comparing.isDrawn); await click("#compare form > button"); await until(`document.querySelector("#compare form > button").hidden`); nexon.answers = {};
calledNames = await calledBy(() => go(12)); const experiences = () => ev(`["symbols", "overview"].map(page => document.querySelector("#panel-" + page + " .experience").textContent.includes("77.777")).join()`); ok("경험치만 새로 받아도 그려 둔 탭이 모두 새 값", calledNames === "" && await ev(`document.querySelector("#panel-symbols").checkVisibility()`) && await until(`document.querySelector("#panel-symbols .experience").textContent.includes("77.777")`) && await experiences() === "true,true", `${calledNames} ${await experiences()}`);
characters[12].character_level--; await ev(`void (window.name = "${compareClock}")`);

// 개요의 다음 목표 보스와 HEXA 의 다음 레벨
await go(11); await open("overview"); const nextBoss = () => ev(`document.querySelector("#panel-overview .next-boss").innerText.replaceAll(/\\s+/g, " ")`), cheapBoss = await nextBoss(); ok("다음 목표 보스", /^다음 목표 보스 .+ 더 필요 .*흙도핑.* 보스컷 보기$/.test(cheapBoss), cheapBoss);
await ev(`localStorage.setItem("potions", "[]")`); cost = await spent(async () => { await open("equipment"); await open("overview"); await until(`document.querySelector("#panel-overview .next-boss").textContent.includes("노도핑")`); }); ok("물약을 바꾸면 목표도 다시 셈", cost.startsWith("0 ") && /노도핑/.test(await nextBoss()), `${cost} ${await nextBoss()}`); await ev(`localStorage.removeItem("potions")`);
// 목표 보스를 가리는 거르기는 이번만 풀고, 탭을 다시 열거나 거르기를 누르면 저장한 것으로 돌아간다.
await open("equipment"); await open("overview"); await until(`document.querySelector("#panel-overview .next-boss").textContent.includes("흙도핑")`);
const goal = await ev(`document.querySelector("#panel-overview .next-boss button").dataset.title`), savedFilter = await ev(`localStorage.getItem("schedule-filter")`), pressedFilter = () => ev(`document.querySelector("#panel-scheduler [data-filter][aria-pressed=true]").dataset.filter + " " + document.querySelector("#panel-scheduler .schedule-top input").checked`);
const DIFFICULTIES = { 이지: "easy", 노멀: "normal", 하드: "hard", 카오스: "chaos", 익스트림: "extreme" }, goalRow = { content_name: goal.replace(/ \S+$/, ""), difficulty: DIFFICULTIES[goal.split(" ").at(-1)], cycle: "bossWeekly", registration_flag: "false", complete_flag: "false" };
const answerBosses = (...rows) => nexon.answers = { scheduler: { body: JSON.stringify({ boss_contents: [...Array.from({ length: 30 }, (_, n) => ({ ...goalRow, content_name: `시험 보스 ${n}` })), ...rows], weekly_boss_clear_count: 1, weekly_boss_clear_limit_count: 12 }) } }; answerBosses(goalRow);
await later(); await open("scheduler"); await open("overview"); nexon.answers = {}; await ev(`localStorage.setItem("schedule-filter", '{"filter":"worth","registeredOnly":true}')`); await click("#panel-overview .next-boss button");
ok("목표 보스의 칸으로 바로", await until(at("scheduler", "시험11")) && await until(`(() => { const cell = document.activeElement.closest(".boss.sought"), r = cell?.getBoundingClientRect(); return r?.height > 0 && r.top >= 0 && r.bottom <= innerHeight && cell.dataset.title === ${JSON.stringify(goal)}; })()`), `${goal} ${await ev("document.activeElement.outerHTML.slice(0, 120)")}`); await shot("scheduler-sought-1200");
ok("가리던 거르기는 이번만 풂", await pressedFilter() === "all false" && await ev(`localStorage.getItem("schedule-filter")`) === '{"filter":"worth","registeredOnly":true}', await pressedFilter());
await open("overview"); await open("scheduler"); ok("탭을 다시 열면 저장한 거르기로", await pressedFilter() === "worth true" && await ev(`document.querySelector(".boss.sought") === null`), await pressedFilter());
await open("overview"); await click("#panel-overview .next-boss button"); await nextFrame(); await click("#panel-scheduler [data-filter=remaining]"); ok("거르기를 누르면 저장한 값을 따름", await pressedFilter() === "remaining true" && await ev(`document.querySelector(".boss.sought") === null`), await pressedFilter());
const receiveAgain = async () => { await later(); await returnToWindow(); await sleep(300); await idle(); }, isAtTitle = () => ev(`document.activeElement === document.querySelector("#panel-scheduler .bosses h3")`);
await open("overview"); await click("#panel-overview .next-boss button"); await nextFrame(); answerBosses(); await receiveAgain(); ok("새로 받은 일정에 목표 보스가 없으면 초점은 보스의 제목으로", await isAtTitle(), await ev("document.activeElement.outerHTML.slice(0, 120)"));
await ev(`document.querySelector("#panel-scheduler .schedule").scrollTop = 0`); await nextFrame(); answerBosses(goalRow); await receiveAgain(); ok("굴려 둔 뒤에 목표 보스가 와도 끌어 내리지 않음", await ev(`document.querySelector(".boss.sought") !== null && document.querySelector("#panel-scheduler .schedule").scrollTop === 0`) && await isAtTitle()); nexon.answers = {};
await open("overview"); await ev(`document.querySelector("#panel-overview .next-boss button").dataset.title = "없는 보스"`); await click("#panel-overview .next-boss button"); ok("일정에 그 보스가 없으면 보스의 제목으로", await ev(`document.activeElement === document.querySelector("#panel-scheduler .bosses h3")`) && await pressedFilter() === "remaining true", await pressedFilter());
await ev(`${JSON.stringify(savedFilter)} === null ? localStorage.removeItem("schedule-filter") : localStorage.setItem("schedule-filter", ${JSON.stringify(savedFilter)})`);
await open("hexa"); const ready = () => ev(`[...document.querySelectorAll("#panel-hexa .next-level .gain")].filter(x => x.checkVisibility()).length`), typeOwned = value => ev(`(() => { const input = document.querySelector("#panel-hexa .owned-fragments input"); input.value = "${value}"; input.dispatchEvent(new Event("input", { bubbles: true })); return input.value; })()`);
ok("코어마다 다음 레벨의 비용", /^다음 레벨: 솔 에르다 \d+, 조각 \d+/.test(await text("#panel-hexa .next-level")) && await ready() === 0, await text("#panel-hexa .next-level")); const typed = await typeOwned("9a99"), some = await ready(); ok("가진 조각을 적으면 올릴 수 있는 코어를 표시", typed === "999" && some === await ev(`document.querySelectorAll("#panel-hexa .next-level").length`) && some > 0 && await text("#panel-hexa .owned-fragments [role=status]") === `올릴 수 있는 코어 ${some}개`, `${typed} ${some}`);
await open("overview"); await open("hexa"); ok("다른 탭에 다녀와도 적은 수가 남음", await ev(`document.querySelector("#panel-hexa .owned-fragments input").value`) === "999" && await ready() === some); await loaded(); await shot("hexa-next-1200"); await typeOwned("0"); ok("모자라면 표시하지 않음", await ready() === 0 && await text("#panel-hexa .owned-fragments [role=status]") === "올릴 수 있는 코어가 없습니다");
// 목표 레벨. 11번의 스킬 코어는 6, 9 레벨이라 10까지 솔 에르다 18 + 10, 조각 380 + 200 이 든다.
await typeOwned(""); const aim = (name, level) => ev(`(() => { const select = document.querySelector('#panel-hexa select[aria-label="${name} 목표 레벨"]'); select.value = "${level}"; select.dispatchEvent(new Event("change", { bubbles: true })); })()`), aimed = () => ev(`[...document.querySelectorAll("#panel-hexa .tile select")].map(x => x.value || "-").join()`), goalText = async () => `${await text("#panel-hexa .goal-summary")}|${await text("#panel-hexa .goal-shortage")}`, pressedGoal = () => ev(`[...document.querySelectorAll("#panel-hexa [data-goal][aria-pressed=true]")].map(x => x.textContent).join()`), goalLines = () => ev(`[...document.querySelectorAll("#panel-hexa .goal-cost")].filter(x => x.checkVisibility()).map(x => x.textContent).join("|")`);
ok("처음에는 목표가 없음", await aimed() === "-,-,-,-,-,-,-,-" && await goalText() === "|" && await pressedGoal() === "목표 없음" && await goalLines() === "" && await ev(`document.querySelector("#panel-hexa .tile select").innerText.split("\\n").filter(x => x.trim()).join()`) === ["목표 없음", ...Array.from({ length: 24 }, (_, n) => `Lv. ${n + 7}`)].join(), await aimed());
cost = await spent(() => click('#panel-hexa [data-goal="10"]')); ok("한꺼번에 고르면 그보다 낮은 코어만 목표가 됨", cost === "0 0" && await aimed() === "10,10,-,-,-,-,-,-" && await pressedGoal() === "Lv. 10" && await goalLines() === "Lv. 10까지: 솔 에르다 18, 조각 380|Lv. 10까지: 솔 에르다 10, 조각 200" && await goalText() === "코어 2개의 목표까지 솔 에르다 28, 조각 580|", `${cost} ${await aimed()} ${await goalLines()} ${await goalText()}`);
await typeOwned("500"); const lackingGoal = await goalText(); await typeOwned("580"); ok("가진 조각으로 모자란 수를 말함", lackingGoal.endsWith("|조각 80개가 모자랍니다") && (await goalText()).endsWith("|가진 조각으로 모두 올릴 수 있습니다") && await text("#panel-hexa .owned-fragments [role=status]") === "올릴 수 있는 코어 8개", `${lackingGoal} ${await goalText()} ${await text("#panel-hexa .owned-fragments [role=status]")}`);
await aim("시험 코어 2", ""); await aim("시험 코어 3", 20); ok("코어마다 따로 바꿈", await aimed() === "10,-,20,-,-,-,-,-" && await pressedGoal() === "" && (await goalText()).startsWith("코어 2개의"), `${await aimed()} ${await goalText()}`);
await open("overview"); await open("hexa"); const keptGoals = await aimed(); await go(12); await open("hexa"); const otherGoals = await aimed(); await go(11); await open("hexa"); ok("다른 탭에 다녀와도 남고 다른 캐릭터와 섞이지 않음", keptGoals === "10,-,20,-,-,-,-,-" && otherGoals === "-,-,-,-,-,-,-,-" && await aimed() === keptGoals, `${keptGoals} ${otherGoals} ${await aimed()}`);
const grownCores = sampleOf("hexamatrix", 11); grownCores.character_hexa_core_equipment[0].hexa_core_level = 10; nexon.answers["hexamatrix 11"] = { body: JSON.stringify(grownCores) }; calledNames = await calledBy(async () => { await refresh(); await idle(); }); ok("다시 받으면 닿은 목표만 풀림", calledNames === "hexamatrix,hexamatrix-stat" && await aimed() === "-,-,20,-,-,-,-,-" && (await goalText()).startsWith("코어 1개의"), `${calledNames} ${await aimed()} ${await goalText()}`);
characters[11].character_level++; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); await go(11); await open("hexa"); ok("레벨이 올라 새로 받아도 목표가 남음", await aimed() === "-,-,20,-,-,-,-,-" && await ev(`document.querySelector("#panel-hexa .owned-fragments input").value`) === "580", await aimed());
characters[11].character_level++; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); await click("#switcher"); await click('#worlds [data-world=""]'); nexon.delays[characters[11].ocid] = 600; await click(`${card(11)} .pick`); await sleep(200); const isUndrawn = await ev(`!document.querySelector(".page:not([hidden]) h2")?.checkVisibility()`); await go(12); delete nexon.delays[characters[11].ocid]; await go(11); await open("hexa"); ok("새로 받은 것을 그리기 전에 떠났다 와도 목표가 남음", isUndrawn && await aimed() === "-,-,20,-,-,-,-,-" && await ev(`document.querySelector("#panel-hexa .owned-fragments input").value`) === "580", `${isUndrawn} ${await aimed()}`);
nexon.answers["hexamatrix 11"].wait = 500; for (const selector of ['select[aria-label="시험 코어 3 목표 레벨"]', '[data-goal="20"]', ".owned-fragments input"]) { await refresh(); await sleep(100); await ev(`window.held = document.querySelector('#panel-hexa ${selector}'); held.focus()`); await idle(); ok(`받는 동안 ${selector} 에 둔 초점이 남음`, await ev(`!held.isConnected && document.activeElement === document.querySelector('#panel-hexa ${selector}')`), await ev("document.activeElement.outerHTML.slice(0, 80)")); } delete nexon.answers["hexamatrix 11"].wait;
await click('#panel-hexa [data-goal="30"]'); await typeOwned("12345"); for (const [w, h] of [[1200, 800], [360, 740], [320, 640]]) { await size(w, h); await ev(`document.querySelector("#panel-hexa .hexa-goals").scrollIntoView()`); await loaded(); const tiny = await smallTargets("main"), low = await ev(`[...document.querySelectorAll("#panel-hexa select")].filter(x => x.offsetHeight < 32).length`); ok(`목표를 고른 HEXA ${w}`, await noScroll() && low === 0 && (w > 700 || tiny === ""), `${tiny} ${low}`); await shot(`hexa-goal-${w}`); } await size(1200, 800);
await click('#panel-hexa [data-goal="0"]'); ok("목표 없음을 누르면 모두 풀림", await aimed() === "-,-,-,-,-,-,-,-" && await goalText() === "|", await goalText());
const twins = structuredClone(grownCores), [twin, second] = twins.character_hexa_core_equipment; second.hexa_core_name = twin.hexa_core_name; const aimTwins = async (...levels) => { nexon.answers["hexamatrix 11"] = { body: JSON.stringify(twins) }; await refresh(); await idle(); await click('#panel-hexa [data-goal="0"]'); await ev(`${JSON.stringify(levels)}.forEach((level, at) => { const select = document.querySelectorAll("#panel-hexa .tile select")[at]; select.value = level; select.dispatchEvent(new Event("change", { bubbles: true })); })`); };
const keptTwins = []; for (const levels of [[12, ""], ["", 15]]) { await aimTwins(...levels); await refresh(); await idle(); keptTwins.push(await aimed()); } twin.hexa_core_level = 30; nexon.answers["hexamatrix 11"] = { body: JSON.stringify(twins) }; await refresh(); await idle(); ok("이름과 종류가 같은 코어는 나온 차례로 가림", keptTwins.join(" ") === "12,-,-,-,-,-,-,- -,15,-,-,-,-,-,-" && await aimed() === "15,-,-,-,-,-,-", `${keptTwins.join(" ")} ${await aimed()}`); await click('#panel-hexa [data-goal="0"]');
characters[11].character_level -= 2; nexon.answers = {}; await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`);
await click("#switcher"); await click('#worlds [data-world=""]');

// 주간 보스. 캐릭터 목록은 쓰지만 받기를 누르기 전에는 부르지 않는다. 고른 것은 F5 에도 남고, 받은 일정은 이 창에만 있다.
const weekly = {
    part: name => `#weekly-boss [data-part=${name}]`,
    press: name => ev(`(() => { const button = document.querySelector("${weekly.part(name)}"); button.focus(); button.click(); })()`),
    notice: () => ev(`document.querySelector("#weekly-boss-notice").checkVisibility() ? document.querySelector("#weekly-boss-notice").textContent : ""`),
    button: () => ev(`(x => x.checkVisibility() ? x.textContent + (x.disabled ? " 꺼짐" : "") : "")(document.querySelector("${weekly.part("fetch")}"))`),
    isFocused: selector => ev(`document.activeElement === document.querySelector("${selector}")`),
    open: async () => { await click("#open-weekly-boss"); await until(`${screen} === "weekly-boss" && document.querySelector("#weekly-boss").contains(document.activeElement)`); await weekly.drawn(); },
    /** 우리 서버가 그려 준 것까지 놓았다. 비어 온 줄은 답을 받은 뒤에 한 번 더 그린다. */
    drawn: async () => { const sent = () => `${ours.length} ${unanswered.size}`; for (let before; before !== sent() || unanswered.size > 0; await sleep(150)) before = sent(); },
    done: async ms => { await until(`document.querySelector("${weekly.part("fetching")}").hidden`, ms); await weekly.drawn(); },
    fetch: async () => { await weekly.press("fetch"); await weekly.done(20000); },
    world: async name => click(`#weekly-boss [data-world="${name}"]`),
    /** 이름으로 고르거나 뺀다. */
    pick: async (...indexes) => { for (const i of indexes) await ev(`[...document.querySelectorAll(".weekly-choices label")].find(x => x.querySelector(".choice-name").textContent === ${JSON.stringify(characters[i].character_name)}).click()`); await weekly.drawn(); },
    row: i => `[...document.querySelectorAll(".weekly-row")].find(x => x.querySelector("strong").textContent === ${JSON.stringify(characters[i].character_name)})`,
    names: () => ev(`[...document.querySelectorAll(".weekly-row strong")].map(x => x.textContent).join("|")`),
    /** 줄 하나의 끝낸 수와 글, 흐린가. 받은 때는 뺀다. */
    line: i => ev(`(row => row ? [row.querySelector(".weekly-count").textContent, ...[...row.querySelector(".weekly-left").children].map(x => x.textContent.replace(/\\s/g, " ")), ...row.classList.contains("old") ? ["흐림"] : []].join("|") : "없음")(${weekly.row(i)})`),
    time: i => ev(`${weekly.row(i)}.querySelector(".weekly-time").textContent`),
};
const KEPT_LINE = "1 / 12|윌 노멀|남은 값 2050만|월간 검은 마법사 하드", NOT_YET = "|아직 받지 않았습니다", STILL_RECENT = "받은 지 15분이 안 돼 다시 부르지 않았습니다.";
const weeklyClock = await ev("window.name");
// 1분마다 다시 세는 것은 시험이 부를 때만 돈다.
await ev("void (window.setInterval = act => { window.tick = act; })");
cost = await spent(weekly.open); ok("주간 보스를 여는 것만으로는 부르지 않음", cost === "0 0" && await weekly.isFocused("#weekly-boss h2") && await weekly.button() === "받기 · 호출 0건 꺼짐", `${cost} ${await weekly.button()}`);
ok("주간 보스 줄만 골라짐", await ev(`[...document.querySelectorAll("aside [aria-current]")].map(x => x.id).join()`) === "open-weekly-boss");
// 시험27 은 위에서 숨겨 두었다.
ok("처음에는 아무도 고르지 않고 고르는 칸을 펼침", await text("#weekly-boss-picked") === "고른 캐릭터 0명" && await ev(`document.querySelector("#weekly-boss-picking").checkVisibility() && document.querySelectorAll(".weekly-choices input").length === 44 && !document.querySelector(".weekly-choices :checked") && document.querySelector("${weekly.part("toggle")}").ariaExpanded === "true" && document.querySelector("${weekly.part("rows")}").hidden`));
ok("월드의 차례가 고르기와 같음", await ev(`[...document.querySelectorAll("#weekly-boss [data-world]")].map(x => x.textContent + (x.ariaPressed === "true" ? "*" : "")).join(" ")`) === "전체44* 스카니아25 루나11 크로아5 엘리시움3");
ok("HTML 이름은 글자(주간 보스)", await ev(`!document.querySelector("#weekly-boss b, #weekly-boss li img") && [...document.querySelectorAll(".choice-name")].some(x => x.textContent === ${JSON.stringify(HTML_NAME)})`));
await loaded(); await shot("weekly-boss-picking-1200");
await ev(`document.querySelector('#weekly-boss [data-world="엘리시움"]').focus()`); await weekly.world("엘리시움"); ok("월드를 고르면 그 월드만, 초점은 그대로", await ev(`document.querySelectorAll(".weekly-choices input").length === 3 && document.activeElement.dataset.world === "엘리시움"`));
cost = await spent(async () => { await weekly.press("pick-all"); await weekly.drawn(); }); ok("월드의 캐릭터를 모두 골라도 부르지 않음", cost === "0 0" && await text("#weekly-boss-picked") === "고른 캐릭터 3명" && await weekly.names() === "시험42|시험43|시험44" && await weekly.line(42) === NOT_YET && await weekly.button() === "받기 · 호출 3건", `${cost} ${await weekly.names()} ${await weekly.line(42)}`);
await weekly.world(""); ok("월드를 옮겨도 고른 것이 남음", await ev(`document.querySelectorAll(".weekly-choices :checked").length`) === 3); await weekly.press("pick-none"); ok("모두 빼기", await text("#weekly-boss-picked") === "고른 캐릭터 0명" && await ev(`document.querySelector("${weekly.part("rows")}").hidden`));

// 여덟을 받는다. 둘은 그 캐릭터만의 오류다.
const bossOf = (name, cycle, isComplete, isRegistered = true) => ({ content_name: name, difficulty: "hard", cycle, registration_flag: String(isRegistered), complete_flag: String(isComplete) });
const scheduleOf = (cleared, ...bosses) => ({ body: JSON.stringify({ boss_contents: bosses, weekly_boss_clear_count: cleared, weekly_boss_clear_limit_count: 12 }) });
const EMPTY_SCHEDULE = { body: '{"daily_contents":[],"weekly_contents":[],"boss_contents":[]}' };
nexon.answers = {
    "scheduler 2": scheduleOf(12, bossOf("시험 보스", "bossWeekly", false)), "scheduler 5": scheduleOf(3, bossOf("시험 보스", "bossWeekly", true), bossOf("시험 월간", "bossMonthly", false)),
    "scheduler 6": scheduleOf(2, bossOf("시험 보스", "bossWeekly", true, false)), "scheduler 7": refuse("OPENAPI00004"), "scheduler 8": refuse("OPENAPI00003"),
};
await weekly.pick(0, 1, 2, 3, 5, 6, 7, 8); nexon.calls.length = 0; const weeklyPosts = posted().length;
await weekly.press("fetch"); ok("받는 동안 멈추기로 초점, 고르는 칸은 접힘", await weekly.isFocused(weekly.part("stop")) && await ev(`!document.querySelector("#weekly-boss-picking").checkVisibility() && document.querySelector("#weekly-boss progress").max === 8`) && /^\d \/ 8건$/.test(await text(weekly.part("progress-text"))) && await weekly.button() === "");
await until(`document.querySelector("#weekly-boss progress").value >= 4`); ok("받는 동안에는 차례가 그대로", await weekly.names() === [0, 1, 2, 3, 5, 6, 7, 8].map(i => characters[i].character_name).join("|"), await weekly.names()); await shot("weekly-boss-fetching-1200"); await weekly.done(20000);
ok("고른 캐릭터마다 일정 한 건", nexon.calls.map(call => `${call.name} ${call.ocid.split("-").pop()}`).sort().join() === [0, 1, 2, 3, 5, 6, 7, 8].map(i => `scheduler ${i}`).join(), nexon.calls.map(call => call.ocid).join());
ok("1150ms 에 다섯 건까지(주간 보스)", nexon.calls.every((call, i) => !nexon.calls[i + 5] || nexon.calls[i + 5].at - call.at > 1000));
ok("셋씩 모아 그림", posted().length - weeklyPosts === 3, posted().length - weeklyPosts); ok("다 받으면 받기로 초점", await weekly.isFocused(weekly.part("fetch")));
ok("하나가 실패해도 나머지를 받고 알림", await weekly.notice() === "2명은 받지 못했습니다. 잠시 뒤 다시 눌러 주세요." && await weekly.button() === "받기 · 호출 2건", `${await weekly.notice()} ${await weekly.button()}`);
const lines = await Promise.all([0, 1, 2, 5, 6, 7, 8].map(weekly.line)); ok("상태마다 다른 글", JSON.stringify(lines) === JSON.stringify(["|빈 응답이 왔습니다. 그날 접속하지 않은 캐릭터는 비어 올 수 있습니다.", KEPT_LINE, "12 / 12|남은 보스가 없습니다", "3 / 12|남은 주간 보스가 없습니다|월간 시험 월간 하드", "2 / 12|등록한 보스가 없습니다", "|받지 못했습니다", "|받지 못했습니다"]), JSON.stringify(lines));
ok("남은 것이 있는 줄이 앞", await weekly.names() === ["시험1", LONG_NAME, "시험5", "시험0", "시험7", "시험8", "시험6", "시험2"].join("|"), await weekly.names());
ok("오늘 받은 때", /^오늘 \d\d:\d\d 조회$/.test(await weekly.time(1)) && await weekly.time(7) === "", await weekly.time(1));
const bossPosts = posted().filter(request => request.url.endsWith("/weekly-boss")).map(request => request.postData); ok("우리 서버에 키, 이름, 식별자를 보내지 않음", bossPosts.length === 3 && !bossPosts.some(body => /SECRET|시험1|[0-9a-f]{64}/.test(body) || body.includes(KEY)));
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await ev(`document.querySelector("#weekly-boss .scroll").scrollTop = 0; scrollTo(0, 0)`); ok(`주간 보스 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`weekly-boss-${w}`, w < 700);
    ok(`주간 보스 ${w} 글이 잘리지 않음`, await ev(`[...document.querySelectorAll(".weekly-row span")].every(x => x.matches(".affiliation-text, .visually-hidden") || x.scrollWidth <= x.clientWidth || getComputedStyle(x).display === "inline")`));
    const tornBoss = await torn(".weekly-left span:not(.secondary, .error)", /[^\s·]+\s(이지|노멀|하드|카오스|익스트림)(\s·)?/g); ok(`주간 보스 ${w} 이름과 난이도가 갈라지지 않음`, tornBoss === "", tornBoss);
    ok(`주간 보스 ${w} 줄이 모두 보임`, await ev(`(list => list.scrollHeight <= list.clientHeight)(document.querySelector("${weekly.part("rows")}"))`));
    ok(`주간 보스 ${w} 남은 보스의 자리`, await ev(`(row => row.querySelector(".weekly-left").getBoundingClientRect().top >= row.querySelector(".weekly-name").getBoundingClientRect().bottom)(${weekly.row(1)})`) === (w < 1000));
    await click(weekly.part("toggle")); ok(`고르는 칸 ${w} 가로 스크롤 없음`, await noScroll()); if (w < 1200) await shot(`weekly-boss-picking-${w}`, w < 700); if (w < 700) { const tiny = await smallTargets(); ok(`주간 보스 ${w} 누르는 곳 32px`, tiny === "", tiny); } await click(weekly.part("toggle"));
}
await size(1200, 520); ok("문서는 밀리지 않음(주간 보스)", await ev("document.documentElement.scrollHeight <= innerHeight")); await size(1200, 800);

// 다시 받기
nexon.answers = {}; nexon.calls.length = 0; await weekly.fetch(); ok("다시 누르면 받지 못한 캐릭터만", nexon.calls.map(call => call.ocid.split("-").pop()).sort().join() === "7,8" && await weekly.notice() === "" && await weekly.line(7) === KEPT_LINE, `${nexon.calls.map(call => call.ocid).join()} ${await weekly.line(7)}`);
cost = await spent(weekly.fetch); ok("15분 안에는 부르지 않고 알림(주간 보스)", cost === "0 0" && await weekly.notice() === STILL_RECENT && await weekly.button() === "받기 · 호출 0건", `${cost} ${await weekly.notice()}`); const isFetchPrimary = () => ev(`document.querySelector("${weekly.part("fetch")}").matches(".primary")`), wasPrimary = await isFetchPrimary();
await later(); await ev("void window.tick()"); ok("켜 둔 채 15분이 지나면 버튼의 수가 늘고 부르지는 않음", await weekly.button() === "받기 · 호출 8건" && nexon.calls.length === 2, `${await weekly.button()} ${nexon.calls.length}`); ok("받을 것이 있을 때만 주요 버튼", !wasPrimary && await isFetchPrimary());
nexon.answers = { "scheduler 1": EMPTY_SCHEDULE, "scheduler 7": { body: '{"boss_contents":7}' }, "scheduler 8": EMPTY_SCHEDULE, "scheduler 0": scheduleOf(1, bossOf("시험 보스", "bossWeekly", false)) }; await weekly.fetch();
ok("비어 와도 이번 주에 받아 둔 것이 남음", await weekly.line(1) === `${KEPT_LINE}|다시 받은 것에 보스가 없어 전에 받은 것을 보입니다`, await weekly.line(1));
ok("풀리지 않으면 받아 둔 것을 두고 알림", await weekly.line(7) === `${KEPT_LINE}|받지 못했습니다` && await weekly.notice() === "1명은 받지 못했습니다. 잠시 뒤 다시 눌러 주세요.", `${await weekly.line(7)} ${await weekly.notice()}`);
ok("비었던 것은 새로 받은 것으로", await weekly.line(0) === "1 / 12|시험 보스 하드", await weekly.line(0)); ok("비어 온 캐릭터는 15분 동안 호출에서 뺌", await weekly.button() === "받기 · 호출 1건", await weekly.button()); await shot("weekly-boss-kept-1200"); nexon.answers = {}; await weekly.fetch();

// 줄을 누르면 일정 탭. 받아 둔 일정은 또 부르지 않고 보스컷에 쓰는 둘만 받는다. 처음 여는 것이든 받아 둔 화면이든 보스부터 보인다.
const isAtBosses = () => ev(`(() => { const [title, list, box] = [".bosses h3", ".bosses", ".schedule"].map(part => document.querySelector("#panel-scheduler " + part)); return document.activeElement === title && Math.abs(list.getBoundingClientRect().top - box.getBoundingClientRect().top - 8) < 1; })()`);
await size(1200, 520); nexon.calls.length = 0; await ev(`${weekly.row(2)}.click()`); ok("줄을 누르면 그 캐릭터의 일정", await until(at("scheduler", "시험2")) && (await idle(), nexon.calls.map(call => call.name).sort().join() === "basic,stat") && await ev(`document.querySelector("#panel-scheduler").textContent.includes("윌")`), nexon.calls.map(call => call.name).join()); ok("보스부터 보임", await isAtBosses());
await ev(`document.querySelector("#panel-scheduler .schedule").scrollTop = 0`); await nextFrame(); await weekly.open(); await ev(`${weekly.row(2)}.click()`); ok("받아 둔 화면도 보스부터 보임", await isAtBosses());
const filterBefore = await ev(`localStorage.getItem("schedule-filter")`); await weekly.open(); await ev(`localStorage.setItem("schedule-filter", '{"filter":"done","registeredOnly":true}')`); await ev(`${weekly.row(2)}.click()`); ok("주간 보스에서 열면 완료만 이번만 풂", await pressedFilter() === "all true" && await isAtBosses() && await ev(`localStorage.getItem("schedule-filter")`) === '{"filter":"done","registeredOnly":true}', await pressedFilter());
await ev(`${JSON.stringify(filterBefore)} === null ? localStorage.removeItem("schedule-filter") : localStorage.setItem("schedule-filter", ${JSON.stringify(filterBefore)})`); await size(1200, 800);
ok("뒤로 가면 주간 보스의 그 줄", await move("back", `${screen} === "weekly-boss" && document.activeElement === ${weekly.row(2)}`), cost); ok("앞으로 가면 일정", await move("forward", at("scheduler", "시험2")), cost);
await click("#switcher"); await click(`${card(9)} .pick`); await until(at("scheduler", "시험9")); await settled(); await weekly.open(); await click(weekly.part("toggle")); nexon.calls.length = 0; await weekly.pick(9);
ok("일정 탭에서 받은 것은 부르지 않고 보임", nexon.calls.length === 0 && await weekly.line(9) === KEPT_LINE, `${nexon.calls.length} ${await weekly.line(9)}`); await click(weekly.part("toggle"));
await click("#switcher"); await click(`${card(9)} [data-action=hide]`); await weekly.open(); ok("숨긴 캐릭터는 나오지 않음", await weekly.line(9) === "없음"); await click("#switcher"); await click(".hidden-toggle"); await click(`${card(9)} [data-action=hide]`); await weekly.open(); ok("다시 보이면 나옴", await weekly.line(9) === KEPT_LINE);
await ev(`(() => { const other = window.open("/notices"), saved = JSON.parse(localStorage.choices); other.localStorage.setItem("choices", JSON.stringify({ ...saved, weeklyBoss: saved.weeklyBoss.slice(0, 1) })); other.close(); window.before = JSON.stringify(saved); })()`); ok("다른 창에서 바꾼 것을 따라감", await until(`document.querySelector("#weekly-boss-picked").textContent === "고른 캐릭터 1명" && document.querySelectorAll(".weekly-row").length === 1`));
await ev(`(() => { const other = window.open("/notices"); other.localStorage.setItem("choices", window.before); other.close(); })()`); await until(`document.querySelector("#weekly-boss-picked").textContent === "고른 캐릭터 9명"`);

// 앞선 시계로 받은 일정은 시계를 바로잡은 뒤에 다시 받는다.
await later(9 * 60); nexon.answers = { "scheduler 9": scheduleOf(7, bossOf("앞선 보스", "bossWeekly", false)) }; await ev(`${weekly.row(9)}.click()`); await until(`document.querySelector("#panel-scheduler").textContent.includes("앞선 보스")`); await idle(); await later(-9 * 60); nexon.answers = { "scheduler 9": scheduleOf(8, bossOf("바로잡은 보스", "bossWeekly", false)) }; await weekly.open(); await weekly.fetch(); nexon.answers = {};
ok("앞선 시계로 받은 일정보다 새로 받은 것을 보임", await weekly.line(9) === "8 / 12|바로잡은 보스 하드" && await weekly.button() === "받기 · 호출 0건", `${await weekly.line(9)} ${await weekly.button()}`);
// 거꾸로 여기서 앞선 시계로 받았으면, 시계를 바로잡고 일정 탭에서 받은 것을 덮지 않는다.
await later(60); nexon.answers = { "scheduler 9": scheduleOf(3, bossOf("앞선 보스", "bossWeekly", false)) }; await weekly.fetch(); await later(-30); nexon.answers = { "scheduler 9": scheduleOf(7, bossOf("탭의 보스", "bossWeekly", false)) }; await ev(`${weekly.row(9)}.click()`); await until(`document.querySelector("#panel-scheduler").textContent.includes("탭의 보스")`); await idle(); nexon.answers = {};
await weekly.open(); ok("앞선 시계로 받은 줄보다 일정 탭에서 새로 받은 것을 보임", await weekly.line(9) === "7 / 12|탭의 보스 하드", await weekly.line(9));
await ev(`${weekly.row(9)}.click()`); await until(at("scheduler", "시험9")); await idle(); ok("그 줄을 눌러도 일정 탭이 옛것으로 돌아가지 않음", await ev(`document.querySelector("#panel-scheduler").textContent.includes("탭의 보스")`)); await later(60);

// 우리 서버가 그리지 못했다. 받은 것은 두었다가 다시 열 때 그린다.
await later(); await click("#switcher"); await hold("fragments/weekly-boss"); answering = ["Fetch.fulfillRequest", { responseCode: 500 }]; await weekly.open(); await weekly.fetch(); ok("그리지 못하면 있던 줄을 두고 알림", (await weekly.notice()).startsWith("화면을 그리지 못했습니다.") && await weekly.line(5) !== "없음", await weekly.notice());
await unblock(); await click("#switcher"); cost = await spent(weekly.open); ok("다시 열면 그리기만 함(비어 온 줄은 앞의 것으로 한 번 더)", cost === "0 2" && await weekly.line(5) === KEPT_LINE, `${cost} ${await weekly.line(5)}`);

ok("다시 그리면 연결 오류 알림을 지움", await weekly.notice() === "", await weekly.notice());
// 멈추기와 멈추는 오류. 다른 화면으로 가도 이어진다.
await later(); nexon.answers = { scheduler: { wait: 300 } }; nexon.calls.length = 0; await weekly.press("fetch"); await until(`document.querySelector("#weekly-boss progress").value >= 3`); await weekly.press("stop"); await weekly.done(); const stoppedAt = nexon.calls.length;
ok("멈추면 남은 캐릭터부터 이어짐", stoppedAt < 9 && await weekly.notice() === "멈췄습니다. 다시 누르면 남은 캐릭터부터 이어집니다." && await weekly.isFocused(weekly.part("fetch")), `${stoppedAt} ${await weekly.notice()}`); await sleep(500); ok("멈춘 뒤에는 부르지 않음(주간 보스)", nexon.calls.length === stoppedAt);
const leftOver = Number((await weekly.button()).match(/\d+/)[0]); nexon.calls.length = 0; await weekly.press("fetch"); await click("#switcher"); await until(`document.querySelector("${weekly.part("fetching")}").hidden`, 20000); ok("다른 화면으로 가도 이어서 받음", nexon.calls.length === leftOver && leftOver < 9 && await ev(`${screen} === "picker"`), `${nexon.calls.length} ${leftOver}`); nexon.answers = {}; await weekly.open(); ok("돌아오면 다 받아져 있음", await weekly.button() === "받기 · 호출 0건", await weekly.button());
await later(); nexon.answers = { "scheduler 2": refuse("OPENAPI00010") }; nexon.calls.length = 0; await weekly.fetch(); ok("점검이면 나머지를 받지 않음", nexon.calls.length <= 3 && await weekly.notice() === "넥슨 점검 중입니다. 나머지는 받지 않았습니다." && await weekly.line(5) === KEPT_LINE, `${nexon.calls.length} ${await weekly.notice()}`); nexon.answers = {}; await weekly.fetch();
await later(); nexon.answers = { "scheduler 2": scheduleOf(4, bossOf("새로 남은 보스", "bossWeekly", false)) }; await weekly.fetch(); nexon.answers = {}; nexon.calls.length = 0; await ev(`${weekly.row(2)}.click()`);
ok("전에 그린 일정도 새로 받은 것으로 바뀜", await until(`${at("scheduler", "시험2")} && document.querySelector("#panel-scheduler").textContent.includes("새로 남은 보스")`) && nexon.calls.length === 0, nexon.calls.map(call => call.name).join()); await weekly.open();
// 일정 탭이 조각을 기다리는 사이에 돌아온다. 그 조각을 받지 못해도 받은 일정은 줄에 쓴다.
for (const [title, answer, before, after] of [["일정을 받는 사이에 돌아와도 받는 대로 줄이 바뀜", release, "새로 남은 보스", "늦게 온 보스"], ["일정 탭을 그리지 못해도 줄은 바뀜", answer503, "늦게 온 보스", "더 늦게 온 보스"]]) {
    await later(); nexon.answers = { "scheduler 2": scheduleOf(4, bossOf(after, "bossWeekly", false)) }; await hold("fragments/scheduler"); await ev(`${weekly.row(2)}.click()`); await isHeld(); await ev("history.back()"); await until(`${screen} === "weekly-boss"`);
    const lineBefore = await weekly.line(2); await answer(); ok(title, lineBefore === `4 / 12|${before} 하드` && await until(`${weekly.row(2)}.textContent.includes("${after}")`) && await ev(`document.activeElement === ${weekly.row(2)}`), `${lineBefore} ${await weekly.line(2)}`);
}
// 그사이 받기를 눌러도 같은 일정을 또 부르지 않고, 받지 못했으면 다시 받을 것으로 센다.
await later(); nexon.answers = { "scheduler 2": scheduleOf(4, bossOf("탭이 받던 보스", "bossWeekly", false)) }; await hold("fragments/scheduler"); await ev(`${weekly.row(2)}.click()`); await isHeld(); await ev("history.back()"); await until(`${screen} === "weekly-boss"`);
nexon.calls.length = 0; const dueInTab = await weekly.button(); for (let i = 0; i < 2; i++) { await weekly.press("fetch"); await until(`document.querySelector("${weekly.part("fetching")}").hidden`, 20000); }
ok("일정 탭이 받는 중인 캐릭터는 받기에서 뺌", dueInTab === "받기 · 호출 8건" && nexon.calls.length === 8 && !nexon.calls.some(call => call.ocid.endsWith("-2")) && await weekly.notice() === "", `${dueInTab} ${nexon.calls.map(call => call.ocid.split("-").pop())} ${await weekly.notice()}`);
await release(); ok("탭이 다 받으면 그 줄도 바뀜", await until(`${weekly.row(2)}.textContent.includes("탭이 받던 보스")`) && await weekly.button() === "받기 · 호출 0건", `${await weekly.line(2)} ${await weekly.button()}`);
await later(); nexon.answers = { scheduler: { status: 500, body: "<html>", wait: 1500 } }; await ev(`${weekly.row(2)}.click()`); await ev("history.back()"); await until(`${screen} === "weekly-boss"`); const dueWaiting = await weekly.button();
ok("일정 탭이 받지 못하면 다시 받을 것으로 셈", dueWaiting === "받기 · 호출 8건" && await until(`document.querySelector("${weekly.part("fetch")}").textContent === "받기 · 호출 9건"`), `${dueWaiting} ${await weekly.button()}`);
await later(); nexon.answers = { "scheduler 3": scheduleOf(5, bossOf("탭에서 받은 보스", "bossWeekly", false)) }; await ev(`${weekly.row(3)}.click()`); await until(`${at("scheduler", LONG_NAME)} && document.querySelector("#panel-scheduler").textContent.includes("탭에서 받은 보스")`); nexon.answers = {}; await open("overview");
for (const i of [10, 11, 12, 13, 14, 15]) { await click("#switcher"); await click(`${card(i)} .pick`); await until(at("overview", `시험${i}`)); await idle(); }
await weekly.open(); ok("일정 탭에서 새로 받은 것은 다른 캐릭터 여섯을 보고 와도 남음", await weekly.line(3) === "5 / 12|탭에서 받은 보스 하드" && await weekly.button() === "받기 · 호출 8건", `${await weekly.line(3)} ${await weekly.button()}`);

await go(5); await open("scheduler"); await settled(); await later(); await open("overview"); await idle(); nexon.answers = { "symbol-equipment": { wait: 1500 } }; await click("#fetch-rest"); await sleep(100); await weekly.open(); const dueInRest = await weekly.button(); await sleep(1800); nexon.answers = {};
ok("개요의 나머지 받기가 일정을 부르지 않으면 받기에서 빼지 않음", dueInRest === "받기 · 호출 9건", dueInRest);

// 날과 주가 바뀜. 목요일에 받고 금요일과 다음 목요일에 본다. 달이 바뀌면 월간의 글은 달라진다.
await later(await ev("(() => { const day = 86400000, now = Date.now() + 9 * 3600000, days = Math.floor(now / day); return ((days + (7 - days % 7)) * day + 6 * 3600000 - now) / 60000; })()")); await weekly.fetch(); await click("#switcher"); await later(24 * 60); await weekly.open();
ok("어제 받은 것은 흐리고 날을 적음", (await weekly.line(1)).startsWith("1 / 12|윌 노멀|") && (await weekly.line(1)).endsWith("흐림") && /^(\d+년 )?\d+월 \d+일 06:0\d 조회$/.test(await weekly.time(1)) && await weekly.button() === "받기 · 호출 9건", `${await weekly.line(1)} ${await weekly.time(1)}`); await shot("weekly-boss-old-1200");
nexon.answers = { "scheduler 5": EMPTY_SCHEDULE }; await ev(`${weekly.row(5)}.click()`); await until(`${at("scheduler", "시험5")} && document.querySelector("#panel-scheduler").textContent.includes("이번 주 보스를 알 수 없어")`); await idle(); nexon.answers = {}; await weekly.open();
ok("일정 탭에서 비어 와도 이번 주에 받아 둔 것이 남음", (await weekly.line(5)).startsWith("1 / 12|윌 노멀|") && (await weekly.line(5)).endsWith("|다시 받은 것에 보스가 없어 전에 받은 것을 보입니다|흐림") && await weekly.button() === "받기 · 호출 8건", `${await weekly.line(5)} ${await weekly.button()}`);
await later(6 * 24 * 60); await ev(`window.dispatchEvent(new Event("focus"))`); await weekly.drawn(); ok("창으로 돌아왔을 때 지난주 것이면 세지 않음", await weekly.line(1) === "|이번 주가 시작되기 전에 받은 것입니다. 다시 받아 주세요.|흐림", await weekly.line(1));
nexon.answers = { "scheduler 1": EMPTY_SCHEDULE }; await weekly.fetch(); ok("지난주 것은 빈 응답으로 바뀜", (await weekly.line(1)).startsWith("|빈 응답이 왔습니다."), await weekly.line(1)); nexon.answers = {}; await ev(`void (window.name = "${weeklyClock}")`);

// F5, 목록을 받지 못했을 때, 키를 지웠을 때
nexon.calls.length = 0; await cdp("Page.reload"); ok("주간 보스에서 F5", await until(`${screen} === "weekly-boss" && document.querySelectorAll(".weekly-row").length === 9 && !document.querySelector("#sync").ariaDisabled`) && nexon.calls.map(call => call.name).join() === "list" && await weekly.line(1) === NOT_YET && await weekly.isFocused("#weekly-boss h2"), `${nexon.calls.map(call => call.name).join()} ${await weekly.line(1)}`);
await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); ok("불러오기를 눌러도 화면 그대로(주간 보스)", await ev(`${screen} === "weekly-boss" && document.querySelectorAll(".weekly-row").length === 9`));
nexon.list = []; await click("#sync"); ok("목록이 비면 그렇다고 함", await until(`${screen} === "no-characters"`)); nexon.list = characters; await click("#sync"); ok("목록이 오면 주간 보스로 돌아옴", await until(`${screen} === "weekly-boss" && document.querySelectorAll(".weekly-row").length === 9`));
nexon.mode = "500"; await cdp("Page.reload"); ok("목록을 받지 못하면 그 화면", await until(`${screen} === "list-failed"`)); await click("#open-weekly-boss"); ok("다시 눌러도 까닭이 남음", await ev(`${screen} === "list-failed" && document.querySelector("#list-failed").checkVisibility()`)); nexon.mode = "ok"; await click("#sync"); ok("받으면 주간 보스", await until(`${screen} === "weekly-boss" && document.querySelectorAll(".weekly-row").length === 9`));
await weekly.fetch(); await later(); nexon.answers = { scheduler: { wait: 600 } }; await weekly.press("fetch"); await sleep(100); await forget(); await sleep(900); nexon.answers = {};
ok("받는 동안 키를 지우면 버리고 고른 것도 지움", await ev(`${screen} === "key-setup" && !document.querySelector(".weekly-row") && JSON.parse(localStorage.choices).weeklyBoss.length === 0 && JSON.parse(localStorage.choices).favorites.length === 1`)); ok("일정의 거르기도 지움", await ev(`!("schedule-filter" in localStorage)`));
nexon.list = characters.slice(20, 24).map(character => ({ ...character, ocid: character.ocid.replace("SECRET", "SECRET-OTHER") })); await submit("another-key-for-e2e"); await until(`${screen} === "picker"`); await weekly.open(); ok("다른 계정의 키로 바꾸면 처음 상태", await text("#weekly-boss-picked") === "고른 캐릭터 0명" && await ev(`document.querySelectorAll(".weekly-choices input").length === 4`));
await weekly.press("pick-all"); nexon.answers = { scheduler: refuse("OPENAPI00005") }; await weekly.press("fetch"); ok("받다가 키가 거절되면 입력으로(주간 보스)", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.includes("올바르지")`)); nexon.answers = {}; nexon.list = characters;
await submit(KEY); await until(`${screen} === "character"`); await idle(); await click("#switcher"); await click('#worlds [data-world=""]');

// 결정 값의 합. 가격은 crystal-price.json 의 것이고 카링 익스트림과 벨로나 하드가 표에 없다.
const crystals = { sums: () => ev(`(() => { const box = document.querySelector("#weekly-boss [data-part=crystals]"); return box.checkVisibility() ? [...[...box.querySelectorAll("dl > div")].map(x => [...x.children].slice(1).map(y => y.textContent).join("/")), ...[...box.querySelectorAll("p")].filter(x => x.checkVisibility()).map(x => x.textContent)].join("|") : "숨김"; })()`), clock: await ev("window.name") };
const priced = (name, difficulty, isComplete, isRegistered = true) => ({ content_name: name, difficulty, cycle: "bossWeekly", registration_flag: String(isRegistered), complete_flag: String(isComplete) });
const reduced = { body: JSON.stringify({ boss_contents: ["hard", "extreme"].map(difficulty => ({ content_name: "검은 마법사", difficulty, cycle: "bossMonthly", registration_flag: "false", complete_flag: "false" })), weekly_boss_clear_count: 0, weekly_boss_clear_limit_count: 0 }) };
await weekly.open(); ok("아무도 고르지 않으면 숫자 칸을 숨김", await crystals.sums() === "숨김", await crystals.sums());
await weekly.pick(10, 11, 12, 13); ok("받지 않았으면 0 으로 보이지 않고 숨김", await crystals.sums() === "숨김", await crystals.sums());
nexon.answers = { "scheduler 10": scheduleOf(3, priced("유피테르", "hard", true), priced("카링", "extreme", true), priced("벨로나", "hard", true), priced("선택받은 세렌", "normal", false)), "scheduler 11": scheduleOf(2, priced("감시자 칼로스", "normal", true), priced("카링", "normal", true), priced("벨로나", "hard", false), priced("림보", "hard", false)), "scheduler 12": reduced, "scheduler 13": refuse("OPENAPI00004") };
await weekly.fetch(); ok("결정 값을 더하고 빠진 것을 적음", await crystals.sums() === "5/판매 한도는 메이플ID마다 90개|113억 400만/혼자 잡았을 때의 값, 1마리 빠짐|25억 5200만/게임에 등록한 보스만, 1마리 빠짐|4명 가운데 이번 주 보스를 알 수 있는 2명만 셌습니다.", await crystals.sums());
ok("줄마다 남은 값을 적고 모르는 것은 빠졌다고 함", (await weekly.line(10)).endsWith("|선택받은 세렌 노멀|남은 값 1억 6700만") && (await weekly.line(11)).endsWith("|남은 값 23억 8500만, 1마리 빠짐"), `${await weekly.line(10)} ${await weekly.line(11)}`);
ok("줄어든 응답이면 접속한 뒤 다시 받으라고 함", await weekly.line(12) === "|이번 주의 보스를 알 수 없는 응답이 왔습니다. 오래 접속하지 않았다면 게임에 접속한 뒤 다시 받아 주세요.", await weekly.line(12));
for (const [w, h] of [[1200, 800], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await ev(`document.querySelector("#weekly-boss .scroll").scrollTop = 0; scrollTo(0, 0)`); await loaded(); await shot(`crystals-${w}`, w < 700);
    ok(`결정 값 ${w} 넘치지 않음`, await noScroll() && await ev(`[...document.querySelectorAll("#weekly-boss dl dd, #weekly-boss dl dt")].every(x => x.scrollWidth <= x.clientWidth) && [...document.querySelectorAll("#weekly-boss .total-value")].every(x => x.offsetHeight < 40)`), await ev(`[...document.querySelectorAll("#weekly-boss .total-value")].map(x => x.offsetHeight).join()`));
}
await size(1200, 800); await later(); nexon.answers = { "scheduler 10": reduced, "scheduler 11": scheduleOf(1, priced("스우", "hard", true, false)), "scheduler 12": scheduleOf(0, priced("스우", "hard", false, false)), "scheduler 13": scheduleOf(0, priced("스우", "hard", false, false)) };
await weekly.fetch(); ok("줄어 와도 이번 주에 받아 둔 것이 남고 그것으로 셈", (await weekly.line(10)).endsWith("|다시 받은 것에 보스가 없어 전에 받은 것을 보입니다") && await crystals.sums() === "4/판매 한도는 메이플ID마다 90개|102억 8090만/혼자 잡았을 때의 값, 1마리 빠짐|1억 6700만/게임에 등록한 보스만", `${await weekly.line(10)} ${await crystals.sums()}`);
await click(weekly.part("toggle")); await weekly.pick(10); ok("등록한 보스가 하나도 없으면 남은 값을 비움", await crystals.sums() === "1/판매 한도는 메이플ID마다 90개|4890만/혼자 잡았을 때의 값|-/등록한 주간 보스가 없습니다", await crystals.sums());
await weekly.press("pick-none"); await weekly.drawn(); ok("다 빼면 숨김", await crystals.sums() === "숨김"); await weekly.pick(11); await forget(); ok("키를 지우면 숨김", await ev(`document.querySelector("#weekly-boss [data-part=crystals]").hidden`)); nexon.answers = {};
await ev(`void (window.name = "${crystals.clock}")`); await submit(KEY); await until(`${screen} === "character"`); await reopen(); await idle(); await click("#switcher"); await click('#worlds [data-world=""]');

// 첫 목록을 받지 못했을 때
for (const [mode, expected] of [["OPENAPI00010", "넥슨 점검 중입니다."], ["OPENAPI00007", "넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요."], ["500", "넥슨 서버 오류입니다(HTTP 500)."]]) {
    nexon.mode = mode; await visit(); await sleep(100); ok(`첫 목록 ${mode}`, await until(`${screen} === "list-failed" && document.querySelector("#list-failed p").textContent === "${expected}" && document.querySelector("#library-error").textContent === ""`), await ev(screen));
}
await loaded(); await shot("list-failed-1200"); await ev(`document.querySelector("#list-failed button").focus()`); await press("Enter", "Enter", 13, "\r");
ok("다시 받기를 키보드로 눌러 또 실패해도 불러오기에 초점이 남음", await until(`${screen} === "list-failed" && !document.querySelector("#sync").ariaDisabled`) && await ev("document.activeElement.id") === "sync", await ev("document.activeElement.id")); nexon.mode = "ok"; await press("Enter", "Enter", 13, "\r"); ok("다시 받으면 열림", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`));
await click("#switcher"); await click('#worlds [data-world=""]'); await click(`${card(13)} .pick`);

// 오류와 다시 시도
await click("#switcher"); nexon.mode = "OPENAPI00010"; await click(`${card(12)} .pick`); await idle(); ok("하나도 받지 못하면 본문에 다시 받기", await guide() === "정보를 불러오지 못했습니다" && await notice() === "넥슨 점검 중입니다.", `${await guide()} ${await notice()}`); await loaded(); await shot("failed-1200");
nexon.mode = "ok"; await click("#page-failed button"); ok("다시 받으면 열림", await until(at("overview", "시험12")) && await notice() === "" && await ev("document.activeElement.id") === "refresh", await ev("document.activeElement.id"));
await click("#switcher"); nexon.mode = "cut"; await click(`${card(14)} .pick`);
ok("끊기면 오프라인 안내", await until(`!document.querySelector("#page-offline").hidden && document.querySelector("#notice").textContent === "네트워크에 연결하지 못했습니다."`)); await loaded(); await shot("offline-1200");
await ev(`document.querySelector("#page-offline button").focus()`); await press("Enter", "Enter", 13, "\r"); const pressedAt = await ev("document.activeElement.id"); await until(`!document.querySelector("#page-offline").hidden`);
ok("다시 받기를 키보드로 눌러 또 실패해도 새로고침에 초점이 남음", pressedAt === "refresh" && await ev("document.activeElement.id") === "refresh", pressedAt); nexon.mode = "ok"; await press("Enter", "Enter", 13, "\r"); ok("다시 받기", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험14" && document.querySelector("#notice").hidden`));
for (const [mode, expected] of [["OPENAPI00007", "호출량"], ["OPENAPI00010", "점검"], ["500", "HTTP 500"]]) {
    nexon.mode = mode; await refresh(); ok(`${mode} 에도 보던 것이 남음`, await until(`document.querySelector("#notice").textContent.includes("${expected}") && !document.querySelector("#panel-overview").hidden`));
}
await shot("notice-1200");
nexon.mode = "ok"; await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); await click("#tab-overview");
Object.assign(characters[14], { character_name: "새이름", character_level: 300 }); await refresh(); await until(`document.querySelector("#panel-overview h2").textContent === "새이름"`);
ok("새 레벨이 사이드바, 카드, 장비 탭에도", await text("#switcher strong") === "새이름" && await text(".switcher-subtitle") === "스카니아 · Lv.300" && await text("#panel-equipment h2") === "새이름" && await text("#panel-equipment .experience strong") === "Lv. 300" && await text(`${card(14)} .card-text .number`) === "Lv. 300" && await ev(`document.querySelector(".shown .card").dataset.character`) === "14", await text("#switcher"));
await idle(); Object.assign(characters[14], { character_name: "시험14", character_level: 262 }); await refresh(); await until(`document.querySelector("#switcher strong").textContent === "시험14"`);
nexon.failing = "stat"; nexon.delays["SECRET-OCID-14"] = 300; await refresh(); await click("#tab-equipment"); await until(`document.querySelector("#refresh").textContent.trim() === "새로고침"`);
ok("개요의 오류가 장비 위에 남지 않음", await ev(`document.querySelector("#notice").hidden && !document.querySelector("#panel-equipment").hidden`)); nexon.failing = undefined; delete nexon.delays["SECRET-OCID-14"]; await click("#tab-overview");
nexon.mode = "500"; await click("#sync"); ok("불러오기 오류는 아래에", await until(`document.querySelector("#library-error").textContent.includes("HTTP 500")`)); ok("보던 화면 그대로", await ev(`${screen} === "character"`));
nexon.mode = "ok"; nexon.list = characters.slice(0, 40); await click("#sync"); ok("다시 불러오기", await until(`document.querySelector('#worlds [data-world=""] .count').textContent === "39" && !document.querySelector("#sync").ariaDisabled`));
ok("보던 화면 유지", await ev(`${screen} === "character"`) && await text("#switcher strong") === "시험14"); nexon.list = characters;

// 뒤로, 앞으로, F5
await visit(); await sleep(200); ok("새로 와도 키가 남고 즐겨찾기가 열림", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`)); await idle();
await ev(`{ const push = history.pushState; window.pushed = 0; history.pushState = function (...place) { pushed++; push.apply(this, place); }; }`); await open("equipment"); await open("equipment");
// 장비 뒤에 개요를 다시 그리는 것이 끝나야, 돌아왔을 때 요청이 없다.
await drawnOverview(["아직 받지 않은 자료: 펫"]); await go(17); await open("symbols"); await drawnOverview(["성장 중인 심볼"]); await showEnhancement();
ok("화면마다 한 자리", await ev("pushed") === 5, await ev("pushed"));
ok("뒤로: 강화 통계에서 보던 탭", await move("back", at("symbols", "시험17")), cost); ok("뒤로: 앞의 탭", await move("back", at("overview", "시험17")), cost);
ok("뒤로: 고르기, 열었던 카드로", await move("back", `${screen} === "picker" && document.activeElement === document.querySelector('${card(17)} .pick')`), cost);
ok("뒤로: 앞의 캐릭터의 탭", await move("back", at("equipment", "시험30")), cost); ok("뒤로: 처음 연 화면", await move("back", at("overview", "시험30")), cost);
ok("앞으로", await move("forward", at("equipment", "시험30")) && await move("forward", `${screen} === "picker"`) && await move("forward", at("overview", "시험17")) && await move("forward", at("symbols", "시험17")) && await move("forward", `${screen} === "enhancement"`), cost);
await cdp("Page.reload"); ok("강화 통계에서 F5", await until(`${screen} === "enhancement" && document.activeElement === document.querySelector("#enhancement h2") && !document.querySelector("#sync").ariaDisabled`));
await ev("history.back()"); ok("F5 뒤에도 뒤로", await until(at("symbols", "시험17"))); await idle();
nexon.calls.length = 0; await cdp("Page.reload"); ok("F5 는 보던 캐릭터와 탭", await until(at("symbols", "시험17"))); await idle(); ok("F5 에 드는 호출만", nexon.calls.map(call => call.name).sort().join() === "basic,list,symbol-equipment", nexon.calls.map(call => call.name).join());
const place = await ev("JSON.stringify(history.state)"); ok("주소와 기록에 이름·ocid·키 없음", await ev("location.href") === `${BASE}/` && /^\{"screen":"character","label":"[0-9a-f]{64}","page":"symbols"\}$/.test(place), place);
await open("loadout"); nexon.calls.length = 0; await cdp("Page.reload"); ok("세팅에서 F5", await until(at("loadout", "시험17"))); await idle(); ok("세팅의 F5 에 드는 호출만", nexon.calls.map(call => call.name).sort().join() === "ability,basic,hyper-stat,list,set-effect", nexon.calls.map(call => call.name).join());
await ev("history.back()"); ok("세팅에서 뒤로", await until(at("symbols", "시험17"))); await idle(); await ev("history.forward()"); ok("세팅으로 앞으로", await until(at("loadout", "시험17"))); await idle();
ok("F5 뒤에는 유니온을 다시 눌러야 함", await says("저절로 부르지 않습니다")); await pressUnion(); cost = await spent(async () => { await ev("history.back()"); await until(at("symbols", "시험17")); await ev("history.forward()"); await until(at("loadout", "시험17")); }); ok("뒤로 갔다 와도 유니온이 보임", cost === "0 0" && await unionParts() === PARTS, cost);
nexon.list = characters.filter((_, i) => i !== 17); await cdp("Page.reload"); ok("보던 캐릭터가 사라졌으면 고르기", await until(`${screen} === "picker"`) && await ev(`history.state.screen === "picker"`)); nexon.list = characters;
nexon.mode = "500"; await cdp("Page.reload"); await until(`${screen} === "list-failed"`); await showEnhancement(); ok("목록이 없으면 뒤로 와도 그 안내", await move("back", `${screen} === "list-failed"`), cost); nexon.mode = "ok"; await visit(); await until(`${screen} === "character"`); await idle();
await showEnhancement(); await forget(); await ev("history.back()"); await sleep(200); ok("키를 지웠으면 뒤로 가도 키 화면", await ev(`${screen} === "key-setup"`)); await submit(KEY); await until(`${screen} === "character"`); await idle();
nexon.answers = { list: { wait: 1000 } }; await visit(); await until(`${screen} === "loading"`); await showEnhancement(); nexon.answers = {}; await until(`!document.querySelector("#sync").ariaDisabled`); await ev("void (window.stayed = true)");
await ev("history.back()"); ok("목록을 기다리다 연 강화 통계에서도 뒤로", await until(`window.stayed && ${at("overview", "시험30")}`)); await idle(); ok("다시 앞으로", await move("forward", `${screen} === "enhancement"`), cost); await visit(); await until(`${screen} === "character"`); await idle();

// 같은 키를 둔 다른 창
await ev(`(() => { window.told = []; new BroadcastChannel("removed-keys").onmessage = ({ data }) => told.push(data); window.same = open("/"); })()`); await ev(`void (window.different = open("/"))`);
ok("복제한 창에도 키가 있음", await until(`[same, different].every(x => x.document.body?.dataset.screen === "character")`, 15000)); await ev(`different.sessionStorage.setItem("api-key", "another-key")`);
await forget(); ok("한 창에서 지우면 같은 키를 둔 창에서도 지움", await until(`same.document.body.dataset.screen === "key-setup" && same.sessionStorage.length === 0 && same.document.querySelector("#key-error").textContent === "다른 창에서 키를 지웠습니다."`));
ok("다른 키를 둔 창은 그대로", await ev(`different.document.body.dataset.screen === "character" && different.sessionStorage.getItem("api-key") === "another-key"`)); ok("키를 알리지 않음", await ev(`told.length === 1 && /^[0-9a-f]{64}$/.test(told[0])`), await ev("told.join()"));
await ev("same.close(); different.close()"); await submit(KEY); await until(`${screen} === "character"`); await idle();
// 다른 창이 채우는 중에 지운다. 알림이 늦게 닿게 해, 그사이 다시 쌓인 것까지 지우는지 본다.
await ev(`void (window.same = open("/"))`); await until(`same.document.body?.dataset.screen === "character"`, 15000); await ev(`same.document.querySelector("#tab-growth").click()`); await until(`!!same.document.querySelector("${growth.part("fill")}")?.checkVisibility()`, 15000);
await ev(`same.document.querySelector("${growth.part("fill")}").click()`); await until("same.document.querySelector('#panel-growth progress').value >= 1", 20000);
await ev(`{ const { postMessage } = BroadcastChannel.prototype; BroadcastChannel.prototype.postMessage = function (data) { window.deliver = () => { BroadcastChannel.prototype.postMessage = postMessage; this.postMessage(data); }; }; }`);
const piled = async () => { for (let i = 0; i < 200; i++, await sleep(50)) if ((await storedDays()).length > 0) return true; return false; };
await forget(); await sleep(300); await until("!!window.deliver"); const isPiled = await piled(); await ev("window.deliver()"); await until(`same.document.body.dataset.screen === "key-setup"`); await sleep(1000); const callsAfter = nexon.calls.length; await sleep(1500);
ok("다른 창에서 키를 지우면 채우기를 멈추고 기록을 남기지 않음", isPiled && nexon.calls.length === callsAfter && (await storedDays()).length === 0 && await ev(`same.document.querySelector("#key-error").textContent === "다른 창에서 키를 지웠습니다." && same.sessionStorage.length === 0 && !same.document.querySelector("#panel-growth *")`), `${isPiled} ${nexon.calls.length - callsAfter} ${(await storedDays()).length}`);
await ev("same.close()"); await submit(KEY); await until(`${screen} === "character"`); await idle();

// 모듈을 받지 못했을 때
const recover = async expected => { await unblock(); await click("#load-failed button"); return until(expected); };
const loadFailed = () => until(`${screen} === "load-failed" && document.querySelector("#load-failed").checkVisibility() && !document.querySelector("#key-setup").checkVisibility() && !document.querySelector("#loading").checkVisibility()`);
await block("nexon.js"); await visit(); ok("처음부터 쓰는 모듈이 없으면 알림", await loadFailed()); await shot("load-failed-1200"); ok("새로고침하면 열림", await recover(`${screen} === "character"`)); await idle();
await block("fragments.js", ["Fetch.fulfillRequest", { responseCode: 200, responseHeaders: [{ name: "Content-Type", value: "text/javascript" }], body: "" }]); const known = problems.length; await visit(); ok("앞뒤가 다른 모듈이 섞여도 알림", await loadFailed()); problems.splice(known); ok("새로고침하면 열림", await recover(`${screen} === "character"`)); await idle();
await block("character.js"); await visit(); ok("캐릭터의 모듈이 없으면 알림", await loadFailed()); await showEnhancement(); await ev("history.back()"); ok("다른 화면에 다녀와도 그 알림", await loadFailed());
await ev("history.forward()"); await until(`${screen} === "enhancement"`); await cdp("Page.reload"); ok("캐릭터의 모듈이 없어도 강화 통계는 쓰고 까닭을 알림", await until(`document.querySelector("#library-error").textContent.startsWith("화면을 불러오지") && !document.querySelector("#sync").ariaDisabled`) && await ev(`${screen} === "enhancement"`)); await ev("history.back()"); await loadFailed(); ok("새로고침하면 열림", await recover(`${screen} === "character"`)); await idle();
await block("enhancement.js"); await click("#open-enhancement"); ok("강화 통계의 모듈이 없으면 알림", await loadFailed()); ok("새로고침하면 누른 화면", await recover(`${screen} === "enhancement" && document.activeElement === document.querySelector("#enhancement h2")`));
await block("news.js"); await click("#open-news"); ok("소식의 모듈이 없으면 알림", await loadFailed()); ok("새로고침하면 소식", await recover(`${screen} === "news" && document.activeElement === document.querySelector("#news h2")`));
await block("listing.js"); await click("#open-listing"); ok("매물 계산의 모듈이 없으면 알림", await loadFailed()); ok("새로고침하면 매물 계산", await recover(`${screen} === "listing" && document.activeElement === document.querySelector("#listing h2")`));
await block("weekly-boss.js"); await click("#open-weekly-boss"); ok("주간 보스의 모듈이 없으면 알림", await loadFailed()); ok("새로고침하면 주간 보스", await recover(`${screen} === "weekly-boss" && document.activeElement === document.querySelector("#weekly-boss h2")`));
const NOT_LOADED = "화면을 불러오지 못했습니다. 네트워크를 확인하고 새로고침해 주세요.";
for (const file of ["growth.js", "records.js", "days.js"]) {
    await block(file); await visit(); await until(at("overview", "시험30")); await idle(); await open("growth"); ok(`${file} 가 없으면 성장에만 알림`, await notice() === NOT_LOADED && await ev(`${screen} === "character"`), await notice());
    await open("symbols"); ok(`${file} 가 없어도 다른 탭은 열림`, await ev(at("symbols", "시험30")) && await notice() === "", await notice());
    await open("growth"); await cdp("Page.reload"); ok(`${file} 가 없으면 F5 에도 알림`, await until(`${screen} === "character" && document.querySelector("#notice").textContent === "${NOT_LOADED}"`)); if (file === "growth.js") await shot("growth-load-failed-1200"); await idle(); await open("overview"); ok("그 뒤에도 개요가 열림", await ev(at("overview", "시험30")) && await notice() === "", await notice());
    await open("growth"); await unblock(); await cdp("Page.reload"); ok("새로고침하면 성장이 열림", await until(at("growth", "시험30")) && await notice() === "", await notice()); await idle();
}
// 창을 열어 둔 사이에 배포해, 나중에 받은 모듈이 이 창에 없는 이름을 찾는다.
const NEW_VERSION = "새 버전이 나왔습니다. 페이지를 새로고침해 주세요.";
await block("growth.js", ["Fetch.fulfillRequest", { responseCode: 200, responseHeaders: [{ name: "Content-Type", value: "text/javascript" }], body: Buffer.from(`import { addedLater } from "./nexon.js";`).toString("base64") }]); await visit(); await until(at("overview", "시험30")); await idle(); await open("growth");
ok("배포 앞뒤의 모듈이 섞이면 새 버전이라고 알림", await notice() === NEW_VERSION, await notice()); await shot("growth-outdated-1200"); await unblock(); await open("symbols"); await open("growth"); ok("다른 탭에 다녀와도 그대로", await notice() === NEW_VERSION, await notice());
await click("#refresh"); ok("그때의 새로고침은 페이지를 새로 열어 보던 탭으로", await until(at("growth", "시험30")) && await notice() === "", await notice()); await idle();
await block("history.js"); await visit(); await until(at("overview", "시험30")); await idle(); await open("history"); ok("history.js 가 없으면 기록에만 알림", await notice() === NOT_LOADED, await notice()); await open("growth"); ok("history.js 가 없어도 성장은 열림", await ev(at("growth", "시험30")) && await notice() === "", await notice()); await unblock();
await seedDays(30, 1); await block("day.js"); await visit(); await until(at("overview", "시험30")); await idle(); await open("history"); await day.open(3); ok("day.js 가 없으면 알리고 최신 값을 대신 보이지 않음", await notice() === NOT_LOADED && await day.pages() === "" && await day.bar() === await day.dateOf(3), `${await notice()} ${await day.pages()} ${await day.bar()}`); await day.latest(); ok("day.js 가 없어도 최신 값으로 돌아감", await ev(at("overview", "시험30")) && await notice() === "" && await day.bar() === "", await notice()); await open("history"); ok("day.js 가 없어도 기록은 열림", await ev(at("history", "시험30")) && await notice() === "", await notice()); await unblock(); await cdp("Page.reload"); await until(at("history", "시험30")); await idle();
await visit(); await until(`${screen} === "character"`); await idle(); await hold("enhancement.js"); await click("#open-enhancement"); await isHeld(); await ev("history.back()"); await until(at("overview", "시험30")); await answer503(); await sleep(200); ok("늦게 실패한 모듈이 옮겨 간 화면을 덮지 않음", await ev(at("overview", "시험30")));
await visit(); await until(at("overview", "시험30")); await idle(); await hold("growth.js"); await click("#tab-growth"); await isHeld(); ok("성장의 모듈을 받는 동안의 안내", await guide() === "정보를 불러오는 중" && await ev(`document.querySelector("#refresh").ariaDisabled === "true"`), await guide());
await open("symbols"); ok("성장의 모듈이 늦어도 다른 탭은 열리고 새로고침할 수 있음", await ev(at("symbols", "시험30"))); await refresh(); await idle(); ok("새로고침도 끝남", await notice() === "" && await ev(`!document.querySelector("#panel-symbols").hidden`), await notice());
await click("#tab-growth"); await release(); await idle(); ok("모듈이 오면 성장이 열림", await until(at("growth", "시험30")) && await notice() === "", await notice());
await visit(); await until(at("overview", "시험30")); await idle(); await hold("growth.js"); await click("#tab-growth"); await isHeld(); await open("symbols"); await answer503(); await sleep(200); ok("옮겨 간 뒤에 실패한 성장의 모듈은 알리지 않음", await ev(at("symbols", "시험30")) && await notice() === "", await notice()); await open("overview");
await hold("app.js"); await visit(); await isHeld(); ok("모듈이 오기 전에도 키 화면이 비치지 않음", await until(`document.querySelector("#loading")?.checkVisibility()`) && await ev(`!document.querySelector("#key-setup").checkVisibility()`)); await release(); await until(`${screen} === "character"`); await idle();
await hold("character.js"); await visit(); await isHeld(); await until("document.querySelector('#open-settings').checkVisibility({ visibilityProperty: true })"); await forget(); answering = ["Fetch.fulfillRequest", { responseCode: 503 }]; const failedBefore = answered.length; for (const requestId of held.splice(0)) await cdp("Fetch.fulfillRequest", { requestId, responseCode: 503 }); for (let n = 0; n < 100 && answered.length === failedBefore; n++) await sleep(50); await sleep(300); ok("키를 지운 뒤에 실패해도 키 화면", answered.length > failedBefore && await ev(`${screen} === "key-setup"`), `${answered.length - failedBefore} ${await ev(screen)}`); await unblock();
// 목록이 와야 보이는 화면의 모양은 따로 받는다. 늦으면 기다리고, 받지 못하면 모양 없이 보이는 대신 알린다. 키를 지워도 받은 모양은 남아 페이지부터 새로 연다.
const STYLE = "character.*.css", waitsForStyle = async () => { await isHeld(); await until(`!document.querySelector("#sync").disabled`); await sleep(500); return ev(`${screen} === "loading" && !["#picker", "#character"].some(x => document.querySelector(x).checkVisibility())`); };
const reopenWithoutKey = async () => { await visit(); await until(`"ready" in document.body.dataset && ${screen} === "key-setup"`); };
await reopenWithoutKey(); await hold(STYLE); await submit(KEY); ok("모양이 늦으면 불러오는 중에 머묾", await waitsForStyle()); await release(); ok("모양이 오면 열림", await until(`${screen} === "character"`)); await idle();
await hold(STYLE); await cdp("Page.reload"); ok("F5 에도 모양을 기다림", await waitsForStyle()); await release(); ok("F5 뒤에 모양이 오면 열림", await until(`${screen} === "character"`)); await idle(); await forget();
const styleFrom = answered.length, styleAsked = () => answered.length - styleFrom; await reopenWithoutKey(); await block(STYLE); await submit(KEY); ok("모양을 받지 못하면 알림", await loadFailed() && styleAsked() === 1, styleAsked());
await news.open(); ok("모양이 없어도 소식은 열림", await ev(`${screen} === "news"`) && await news.cards() === "6|10|4", await news.cards()); await ev("history.back()"); await loadFailed();
await click("#sync"); ok("불러오기를 누르면 모양을 한 번 더 부름", await until(`!document.querySelector("#sync").ariaDisabled`) && await loadFailed() && styleAsked() === 2, styleAsked());
await unblock(); await click("#sync"); ok("모양을 받으면 불러오기로 열림", await until(`${screen} === "character"`)); await idle(); await forget();
// 확장 프로그램처럼 남의 스크립트가 낸 오류
await hold("picker.js"); await visit(); await isHeld(); const own = problems.length; await until(`setTimeout(() => { throw new Error("남의 오류"); }), ${screen} === "load-failed"`);
await release(); ok("남의 오류가 있어도 앱이 뜨면 키 화면", await until(`"ready" in document.body.dataset && ${screen} === "key-setup" && document.querySelector("#key").checkVisibility() && !document.querySelector("#load-failed").checkVisibility()`)); problems.splice(own); await submit(KEY); await until(`${screen} === "character"`); await idle();

// 압축할 줄 모르는 브라우저
ok("본문을 압축해 보냄", posted().every(request => request.headers["Content-Encoding"] === "gzip"));
const old = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: "delete window.CompressionStream;" }); const packed = posted().length;
await visit(); ok("압축하지 못해도 열림", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`) && posted().slice(packed).length === 2 && posted().slice(packed).every(request => !("Content-Encoding" in request.headers))); await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier: old.identifier });

// 카드의 캐릭터 그림. 버튼을 눌렀을 때만, 놓인 카드의 기본 정보를 한 건씩 받아 채운다.
await visit(); await until(`${screen} === "character"`); await idle(); await forget();
const fillButton = () => ev(`(() => { const button = document.querySelector(".fill-looks"); return button.checkVisibility() ? button.textContent : ""; })()`);
const basics = () => nexon.calls.filter(call => call.name === "basic").map(call => Number(call.ocid.split("-").pop()));
const lookless = () => ev(`[...document.querySelectorAll(".shown .card")].filter(x => { const look = x.querySelector(".look"); return look.hidden || !look.complete || look.naturalWidth !== 300 || !x.querySelector(".job").hidden; }).map(x => x.dataset.character).join()`);
/** 그림이 없는 카드가 expected 만 남기를 기다린다. */
const filledCards = async expected => { for (let i = 0; i < 150; i++, await sleep(100)) if (await lookless() === expected) return true; return false; };
nexon.refused = { "SECRET-OCID-28": "OPENAPI00003", "SECRET-OCID-29": "OPENAPI00004" };
// 31번은 오래 접속하지 않아 모든 값이 null 로 온다.
const DORMANT = { body: JSON.stringify(Object.fromEntries(Object.keys(JSON.parse(fixture("basic"))).map(name => [name, null]))) }, cardText = index => ev(`(card => card.querySelector(".card-text").textContent + card.querySelector(".pick").ariaLabel)(document.querySelector('${card(index)}'))`);
nexon.answers = { "basic 31": DORMANT };
await submit(KEY); await until(at("overview", "시험30")); await idle(); nexon.calls.length = 0; await click("#switcher"); ok("연 캐릭터의 그림은 바로 보임", await until(`(() => { const look = document.querySelector('${card(30)} .look'); return !look.hidden && look.naturalWidth === 300; })()`)); await sleep(1000);
ok("누르기 전에는 부르지 않음", nexon.calls.length === 0 && await fillButton() === "캐릭터 그림 채우기 · 10명", `${nexon.calls.length} ${await fillButton()}`); await loaded(); await shot("picker-looks-before-1200");
const dormantCard = await cardText(31); await ev(`document.querySelector(".fill-looks").focus()`); await click(".fill-looks"); ok("받는 동안 멈추기", /^멈추기 · \d+명 남음$/.test(await fillButton()), await fillButton()); ok("누르면 놓인 카드가 채워지고, 조회되지 않는 캐릭터는 직업 그림", await filledCards("28,29,31"), await lookless()); await until(`!document.querySelector(".fill-looks").checkVisibility()`);
ok("오래 접속하지 않은 캐릭터의 이름과 레벨을 지우지 않음", dormantCard.includes("시험31") && await cardText(31) === dormantCard, `${dormantCard} > ${await cardText(31)}`);
ok("한 명에 한 건씩, 연 캐릭터와 숨긴 캐릭터는 부르지 않음", basics().sort((a, b) => a - b).join() === "25,26,28,29,31,32,33,34,35,36" && nexon.calls.length === 10, basics().join()); await loaded(); await shot("picker-looks-1200");
ok("다 받으면 버튼이 사라지고 초점은 제목으로", await fillButton() === "" && await ev(`document.activeElement === document.querySelector("#world-title")`)); ok("채우는 것도 1초에 다섯 건까지", nexon.calls.every((call, i) => !nexon.calls[i + 5] || nexon.calls[i + 5].at - call.at > 1000));
nexon.calls.length = 0; await cdp("Page.reload"); await until(`${screen} === "picker"`); ok("새로고침해도 그림이 남고 부르는 것은 목록뿐", await filledCards("28,29,31") && nexon.calls.map(call => call.name).join() === "list" && await fillButton() === "", nexon.calls.map(call => call.name).join());
const written = await ev("sessionStorage.looks"); ok("적는 것은 이름표와 그림 주소뿐", !/OCID|시험|fake-key/.test(written) && Object.entries(JSON.parse(written)).every(([label, address]) => /^[0-9a-f]{64}$/.test(label) && (address === "" || address.startsWith(LOOK_ADDRESS))), written.slice(0, 200));
await click('#worlds [data-world=""]'); await ev(`document.querySelector("#picker .scroll").scrollTop = 1e6`); nexon.calls.length = 0; await click(".fill-looks"); await until(`document.querySelector(".fill-looks").textContent !== "멈추기 · 33명 남음"`); await sleep(1000);
const inView = JSON.parse(await ev(`JSON.stringify([...document.querySelectorAll(".shown .card")].filter(x => { const r = x.getBoundingClientRect(); return r.bottom > 0 && r.top < innerHeight; }).map(x => Number(x.dataset.character)))`));
ok("보이는 카드부터 받음", basics().length >= 3 && basics().slice(0, 4).every(index => inView.includes(index)), `${basics()} / ${inView}`);
await click(".fill-looks"); const halted = nexon.calls.length; await sleep(1200); ok("멈추기를 누르면 멈춤", nexon.calls.length <= halted + 1 && /^캐릭터 그림 채우기 · \d+명$/.test(await fillButton()), `${halted} ${nexon.calls.length} ${await fillButton()}`);
await click(".fill-looks"); await sleep(500); await click('#worlds [data-world="스카니아"]'); const moved = nexon.calls.length; await sleep(1000); ok("다른 월드로 가면 멈추고 다시 눌러야 받음", nexon.calls.length <= moved + 1 && (await fillButton()).startsWith("캐릭터 그림 채우기"), await fillButton());
await click(".fill-looks"); await sleep(500); await click(`${card(20)} .pick`); await until(at("overview", "시험20")); await idle(); await sleep(800); ok("캐릭터를 열어도 멈춤", nexon.calls.at(-1).at < Date.now() - 700); await click("#switcher"); await click(".fill-looks");
// 24번은 앞에서 빈 그림을 남긴 캐릭터다.
ok("이어서 채우고, 빈 그림뿐이면 직업 그림", await filledCards("24"), await lookless()); await until(`!document.querySelector(".fill-looks").checkVisibility()`); const twice = basics().filter((index, i, all) => all.indexOf(index) !== i).join(); ok("두 번 부른 것은 채운 뒤에 연 캐릭터뿐", ["", "20"].includes(twice), `${twice} / ${basics()}`);
await size(360, 740); await click('#worlds [data-world=""]'); await loaded(); ok("휴대폰 폭에서도 가로 스크롤 없음", await noScroll()); const smallFill = await smallTargets(); ok("360 채우기 버튼 32px", smallFill === "", smallFill); await shot("picker-looks-360"); await size(1200, 800);
await click('#worlds [data-world="루나"]'); await click(".hidden-toggle"); await click(`${card(27)} [data-action=hide]`); ok("다시 보인 캐릭터만 받을 것으로 셈", await fillButton() === "캐릭터 그림 채우기 · 1명", await fillButton()); await click(`${card(27)} [data-action=hide]`); ok("숨기면 셈에서 빠짐", await fillButton() === "", await fillButton()); await click(".hidden-toggle");
await forget(); await submit(KEY); await until(at("overview", "시험30")); await idle(); await click("#switcher"); nexon.mode = "OPENAPI00010"; await click(".fill-looks"); ok("받지 못하면 까닭을 알림", await until(`document.querySelector("#library-error").textContent === "넥슨 점검 중입니다."`) && await fillButton() === "캐릭터 그림 채우기 · 10명", await fillButton()); nexon.mode = "ok";
await click(".fill-looks"); ok("다시 누르면 알림이 사라짐", await text("#library-error") === ""); await sleep(600); await forget(); const cutAt = nexon.calls.length; await sleep(1200); ok("채우는 중에 키를 지우면 멎고 남기지 않음", nexon.calls.length === cutAt && await ev("sessionStorage.length === 0"), `${cutAt} ${nexon.calls.length} ${await ev("Object.keys(sessionStorage).join()")}`);
nexon.refused = {}; await submit(KEY); await until(`${screen} === "character"`); await idle();
// 개요가 조각을 기다리는 사이에 돌아온다.
await click("#switcher"); const lookOf32 = `document.querySelector('${card(32)} .look')`, hadNoLook = `${await fillButton()} ${await ev(`${lookOf32}.hidden`)}`; await hold("fragments/overview"); await click(`${card(32)} .pick`); await isHeld(); await ev("history.back()"); await until(`${screen} === "picker"`); await release();
ok("받는 사이에 고르기로 돌아와도 받는 대로 그림이 나오고 셈에서 빠짐", hadNoLook === "캐릭터 그림 채우기 · 10명 true" && await until(`!${lookOf32}.hidden && ${lookOf32}.naturalWidth === 300`) && await fillButton() === "캐릭터 그림 채우기 · 9명", `${hadNoLook} / ${await fillButton()}`);
await click("#switcher"); await click(`${card(31)} .pick`); await idle(); ok("오래 접속하지 않은 캐릭터를 열면 까닭을 알림", await notice() === "오래 접속하지 않아 넥슨에 정보가 없는 캐릭터입니다." && await guide() === "아직 불러온 정보가 없습니다", `${await notice()} ${await guide()}`); await shot("dormant-1200");
await open("equipment"); ok("장비에서도 같음", await notice() === "오래 접속하지 않아 넥슨에 정보가 없는 캐릭터입니다.", await notice()); nexon.answers = {};

// 즐겨찾기, 키
await visit(); await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`);
await loaded(); console.log(`     즐겨찾기를 여는 동안 레이아웃 밀림 ${await ev("window.shifts.toFixed(4)")}`);
await click("#switcher"); await click('#worlds [data-world=""]'); await click(`${card(17)} [data-action=favorite]`); const starred = await names(".shown"); await click(`${card(17)} .pick`); await until(`document.querySelector("#panel-overview h2")?.textContent === "시험17"`); await loaded();
await visit(); ok("즐겨찾기는 여럿이고 마지막에 본 것이 열림", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험17"`) && starred.startsWith("시험17|시험30|시험0|"), starred); await loaded();
await click("#switcher"); await shot("picker-favorites-1200"); await click(`${card(17)} [data-action=favorite]`); await visit(); ok("별을 끄면 남은 즐겨찾기가 열림", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`)); await loaded();
nexon.mode = "OPENAPI00005"; await refresh();
ok("거절된 키는 지우고 입력으로", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.includes("올바르지") && sessionStorage.length === 0 && !document.querySelector(".card")`) && await ev(`!document.querySelector("#key-dialog").open && document.activeElement.id === "key"`) && await toolRows() === KEYLESS_TOOLS); await shot("key-rejected-1200");
nexon.mode = "ok"; await submit(KEY); await until(`${screen} === "character"`); await forget();
ok("키 지우기는 즐겨찾기를 남김", await ev(`sessionStorage.length === 0 && Object.keys(localStorage).sort().join() === "calls,choices" && !document.querySelector(".banner")`) && await toolRows() === KEYLESS_TOOLS);
await click("#open-listing"); ok("키를 지운 뒤에도 매물 계산", await until(atListing) && await canEnterKey()); await click("#enter-key");
await ev("void (window.old = true)"); await cdp("Page.reload"); await until("!window.old && document.body?.dataset.ready === ''"); ok("지운 키는 다시 열어도 돌아오지 않음", await ev(`${screen} === "key-setup"`));
await submit(KEY); await until(`${screen} === "character"`); await idle(); await ev("sessionStorage.clear()"); await visit(); ok("새 창에서도 키를 다시 묻지 않음", await until(`${screen} === "character" && sessionStorage.getItem("api-key") !== null`)); await idle(); await forget();
nexon.list = []; await submit(KEY); ok("캐릭터가 없음", await until(`${screen} === "no-characters" && !document.querySelector("#worlds li")`)); ok("다른 계정의 키일 수 있다고 적음", (await text("#no-characters p")).startsWith("키를 발급받은 넥슨 계정에 메이플스토리 캐릭터가 없습니다.")); await loaded(); await shot("empty-1200");
nexon.list = characters.slice(0, 5); await click("#no-characters button"); ok("한 월드면 전체 줄 없음", await until(`document.querySelectorAll("#worlds li:not([hidden])").length === 1`));
for (let i = 0; i < 5; i++) await click(`${card(i)} [data-action=hide]`);
ok("모두 숨기면 전체만", await rows() === "전체0*" && await text(".hidden-toggle") === "숨김 5명" && await ev(`document.querySelector("#switcher").hidden`), await rows());
await size(360, 740); await click(".hidden-toggle"); await click(`${card(1)} .pick`); await until(`!document.querySelector("#panel-overview").hidden`);
ok("숨긴 캐릭터를 열어도 돌아갈 길이 있음", await ev(`document.querySelector("#switcher").checkVisibility()`) && await text("#switcher strong") === "시험1"); await click("#switcher"); ok("고르기로 돌아옴", await ev(`${screen} === "picker" && document.querySelector("#switcher").hidden`));
await size(1200, 800);

// 낮은 레벨과 닉네임으로 추가한 캐릭터
const reload = async count => { await visit(); await until(`${screen} === "picker" && document.querySelectorAll(".shown .card").length === ${count}`); };
const addCharacter = async name => { await ev(`(() => { const form = document.querySelector(".add-character"); form.elements[0].value = ${JSON.stringify(name)}; form.requestSubmit(); })()`); await until(`!document.querySelector(".add-character button").ariaDisabled`); };
await ev(`localStorage.removeItem("choices")`); nexon.list = [...characters.slice(0, 3), { ...characters[6], character_level: 249 }, { ...characters[7], character_level: 10 }]; await reload(3);
ok("레벨 250 미만은 처음부터 숨김", await rows() === "스카니아3*" && await text(".hidden-toggle") === "숨김 2명", await rows());
await click(".hidden-toggle"); await click(`${card(3)} [data-action=hide]`); await reload(4); ok("다시 보이게 한 것은 남음", await text(".hidden-toggle") === "숨김 1명" && await names(".shown") === "시험0|시험1|시험2|시험6", await names(".shown"));
await addCharacter("없는이름"); ok("없는 닉네임이면 알림", await text(".add-character .error") === "캐릭터를 찾지 못했습니다." && await ev(`${screen} === "picker"`)); await size(360, 740); ok("추가하는 칸 360", await noScroll() && await smallTargets() === "", await smallTargets()); await shot("picker-add-360"); await size(1200, 800);
nexon.answers = { "item-equipment": refuse("OPENAPI00009") }; await addCharacter("시험30"); ok("닉네임으로 추가하면 엶", await until(`${screen} === "character" && document.querySelector("#panel-overview h2")?.textContent === "시험30"`)); await idle();
calledNames = await calledBy(() => click("#tab-scheduler")); await until(`document.querySelector("#panel-scheduler .bosses")?.checkVisibility()`); ok("추가한 캐릭터는 일정을 부르지 않고 보스컷만", calledNames === "" && await ev(`document.querySelectorAll("#panel-scheduler .boss .cuts").length > 0 && !document.querySelector("#panel-scheduler .schedule-top input") && !document.querySelector("#panel-scheduler .done-count").checkVisibility() && !document.querySelector("#panel-scheduler .gauge").checkVisibility()`) && (await text("#panel-scheduler .schedule-top")).includes("보스컷만 보입니다"), calledNames);
const bossCount = () => ev(`[...document.querySelectorAll("#panel-scheduler .boss")].filter(x => x.checkVisibility()).length`); const everyBoss = await bossCount(); await click('#panel-scheduler [data-filter="worth"]'); ok("보스컷에서 해볼 만한 것만", await bossCount() < everyBoss && await ev(`[...document.querySelectorAll("#panel-scheduler .boss")].every(x => x.checkVisibility() === ("worth" in x.dataset))`), `${await bossCount()} ${everyBoss}`); await click('#panel-scheduler [data-filter="all"]');
const isHelpOpen = () => ev(`document.querySelector("#panel-scheduler .cut-help p").checkVisibility()`); const wasFolded = !await isHelpOpen(); await click("#panel-scheduler .cut-help summary"); ok("보스컷의 설명은 접어 두고 누르면 펼침", wasFolded && await isHelpOpen()); await click("#panel-scheduler .cut-help summary");
const addedNote = async () => { await click("#tab-scheduler"); await until(at("scheduler", "시험30")); await idle(); return text("#panel-scheduler .potion-note"); }, assumedNote = await addedNote(); nexon.answers = {}; await click("#tab-equipment"); await until(at("equipment", "시험30")); await idle(); nexon.calls.length = 0; const readNote = await addedNote();
ok("추가한 캐릭터도 장비 탭을 본 뒤에는 장비에서 읽은 공격력%로 셈함", assumedNote.includes("공격력% 80%로 가정") && assumedNote.includes("장비 탭을 열면") && readNote.includes("장비에서 읽은 공격력%") && !readNote.includes("장비 탭을 열면") && nexon.calls.length === 0, `${assumedNote} / ${readNote}`);
await shot("boss-cut-added-1200"); await size(360, 740); ok("추가한 캐릭터의 보스컷 360", await noScroll() && await smallTargets() === "", await smallTargets()); await shot("boss-cut-added-360"); await size(1200, 800);
await size(320, 640); const cutGap = await ev(`Math.min(...[...document.querySelectorAll("#panel-scheduler .cuts > div")].map(x => { const [rate, parts] = [...x.children].slice(1).map(y => { const range = document.createRange(); range.selectNodeContents(y); return range.getBoundingClientRect(); }); return parts.left - rate.right; }))`); ok("배율과 내역이 겹치지 않음 320", cutGap >= 8 && await noScroll(), cutGap); const tornCuts = await torn("#panel-scheduler .cuts .muted", /(레벨|방어율|포스)\s[\d.]+/g); ok("내역의 이름과 숫자가 갈라지지 않음 320", tornCuts === "", tornCuts);
const crystalLines = await ev(`[...document.querySelectorAll("#panel-scheduler .boss-text .number")].map(x => x.getClientRects().length === 1 && x.offsetHeight < 20 && x.scrollWidth <= x.clientWidth ? 1 : x.textContent).join("")`); ok("보스 칸의 결정 값이 한 줄 320", /^1{40,}$/.test(crystalLines) && await ev(`document.querySelectorAll("#panel-scheduler .crystal-note").length`) === 1, crystalLines);
await cdp("Emulation.setTouchEmulationEnabled", { enabled: true }); for (const [w, h] of [[820, 1180], [1180, 820]]) { await size(w, h); const tiny = await smallTargets(); ok(`터치 태블릿 ${w} 누르는 곳 32px`, tiny === "", tiny); } await cdp("Emulation.setTouchEmulationEnabled", { enabled: false }); await size(1200, 800);
await click("#tab-overview"); await click("#switcher"); await click('#worlds [data-world=""]'); await reload(5); ok("다시 열어도 남고 숨기기 대신 빼기", await rows() === "전체5* 스카니아4 루나1" && await text(`${card(5)} .hide`) === "빼기", await rows()); await shot("picker-added-1200");
const askedNames = await calledBy(async () => { await addCharacter("시험7"); ok("숨긴 캐릭터를 찾으면 다시 보임", await until(`${screen} === "character" && document.querySelector("#switcher strong").textContent === "시험7"`)); await idle(); }); ok("목록에 있는 이름은 넥슨에 묻지 않고 엶", !askedNames.split(",").includes("id") && await ev(`document.querySelector(".add-character input").value === ""`), askedNames); await reload(6);
// 비교에서 닉네임으로 상대를 넣는다. 화면은 열지 않는다.
await click('#worlds [data-world=""]'); await click(`${card(0)} .pick`); await until(at("overview", "시험0")); await settled(); await click("#open-compare"); await until(`${screen} === "compare"`); const FINDER = "찾기 · 호출 2건||", ownPair = await comparing.picked();
for (const w of [1200, 360, 320]) { await size(w, 740); ok(`비교의 닉네임 칸 ${w}`, await noScroll() && (w > 700 || await smallTargets("#compare") === ""), await smallTargets("#compare")); await shot(`compare-find-${w}`); } await size(1200, 800);
calledNames = await calledBy(() => comparing.find("없는이름")); ok("없는 닉네임이면 칸 아래에 알리고 고른 둘은 그대로", calledNames === "id" && await comparing.finder() === "찾기 · 호출 2건|없는이름|캐릭터를 찾지 못했습니다." && await comparing.picked() === ownPair, `${calledNames} ${await comparing.finder()} ${await comparing.picked()}`); await shot("compare-find-failed-1200");
calledNames = await calledBy(() => comparing.find("시험31")); ok("찾으면 화면을 열지 않고 오른쪽에 둠", calledNames === "basic,id" && await ev(`${screen} === "compare"`) && await comparing.picked() === "시험0,시험31" && await comparing.finder() === FINDER && await comparing.button() === "비교하기 · 호출 4건", `${calledNames} ${await comparing.picked()} ${await comparing.finder()} ${await comparing.button()}`); await shot("compare-found-1200");
calledNames = await calledBy(async () => { await click("#compare form > button"); await until(comparing.isDrawn); await sleep(200); }); ok("찾으며 받은 것은 다시 부르지 않음", calledNames === "hexamatrix,hexamatrix,item-equipment,stat" && await comparing.button() === "", `${calledNames} ${await comparing.button()}`); await shot("compare-found-drawn-1200");
calledNames = await calledBy(() => comparing.find("시험1")); ok("목록에 있으면 부르지 않고 고름", calledNames === "" && await comparing.picked() === "시험0,시험1" && await comparing.finder() === FINDER, `${calledNames} ${await comparing.picked()}`);
calledNames = await calledBy(() => comparing.find("시험0")); ok("왼쪽과 같은 캐릭터면 다른 캐릭터를 고르라고 함", calledNames === "" && await comparing.status() === "서로 다른 캐릭터를 골라 주세요", `${calledNames} ${await comparing.status()}`);
nexon.answers = { basic: { wait: 600 } }; await comparing.ask("시험32"); const findingText = await comparing.finder(); await click("#switcher"); await sleep(1000); nexon.answers = {}; ok("찾는 사이 고르기로 가면 목록에만 더하고 열지 않음", findingText.startsWith("찾는 중|") && await ev(`${screen} === "picker"`) && await ev("JSON.parse(localStorage.added).length") === 3, findingText); await click("#open-compare"); ok("돌아오면 찾은 캐릭터가 오른쪽", await comparing.picked() === "시험0,시험32", await comparing.picked());
await click("#switcher"); await addCharacter("시험33"); await until(at("overview", "시험33")); await settled(); await click("#open-compare"); const broughtPair = await comparing.picked(); await click("#open-listing"); await click("#open-compare"); ok("나가서 추가하고 돌아와도 새 캐릭터가 오른쪽이고 왼쪽이 남음", broughtPair === "시험0,시험33" && await comparing.picked() === broughtPair, `${broughtPair} ${await comparing.picked()}`);
for (const i of [34, 35]) { await click("#switcher"); await addCharacter(`시험${i}`); await until(at("overview", `시험${i}`)); await settled(); } await click("#open-compare"); ok("나가서 둘을 추가해도 보던 것이 오른쪽이고 왼쪽이 남음", await comparing.picked() === "시험0,시험35", await comparing.picked());
await click("#switcher"); await click('#worlds [data-world=""]'); for (const i of [10, 9, 8, 7, 6]) { await click(`${card(i)} [data-action=hide]`); await sleep(200); } await reload(6);
await click(`${card(5)} [data-action=hide]`); ok("빼면 사라짐", await rows() === "스카니아5*" && await ev("localStorage.added") === "[]", await rows());
nexon.list = []; await click("#sync"); await until(`${screen} === "no-characters"`); await addCharacter("시험30"); ok("계정에 캐릭터가 없어도 추가", await until(`${screen} === "character" && document.querySelector("#panel-overview h2")?.textContent === "시험30"`)); await idle();
await click("#switcher"); await click(`${card(0)} [data-action=hide]`); ok("마지막 하나를 빼면 안내로", await until(`${screen} === "no-characters" && document.querySelector("#no-characters .add-character").checkVisibility()`)); await addCharacter("시험31"); await until(`${screen} === "character"`); await idle();
// 저장소가 가득 차 추가한 것을 쓰지 못해도 이 창에는 남고, 다시 쓸 수 있으면 함께 저장한다.
await ev(`{ const { setItem } = Storage.prototype; window.unfill = () => Storage.prototype.setItem = setItem; Storage.prototype.setItem = function (name, value) { if (name === "added") throw new DOMException("가득 참", "QuotaExceededError"); setItem.call(this, name, value); }; }`);
const addedCount = () => ev("JSON.parse(localStorage.added).length"), addAnother = async i => { await click("#switcher"); await addCharacter(`시험${i}`); return until(at("overview", `시험${i}`)); };
ok("저장소가 가득 차도 추가한 캐릭터를 엶", await addAnother(32) && await addedCount() === 1, await text("#panel-overview h2")); await idle(); await ev("void window.unfill()"); ok("다시 쓸 수 있으면 모두 저장", await addAnother(33) && await addedCount() === 3, await addedCount()); await idle();
ok("우리 서버에는 추가한 캐릭터도 ocid 없이 보냄", posted().every(({ postData }) => !postData?.includes("SECRET")));
await forget(); ok("키 지우기는 추가한 캐릭터를 지움", await ev(`localStorage.added === undefined && ${screen} === "key-setup"`));
nexon.list = characters; await submit(KEY); await until(`${screen} === "picker"`);

// 저장소가 깨졌거나 막힌 브라우저
for (const broken of ["{", "null", "[]", '{"world":1,"hidden":5,"main":{}}']) { await ev(`localStorage.setItem("choices", ${JSON.stringify(broken)})`); await cdp("Page.reload"); await sleep(200); ok(`깨진 저장 ${broken}`, await until(`document.querySelectorAll(".shown .card").length === 45`)); }
const { identifier } = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `Object.defineProperty(window, "localStorage", { get() { throw new DOMException("막힘", "SecurityError"); } });` });
await cdp("Page.reload"); ok("localStorage 가 막혀도 됨", await until(`document.querySelectorAll(".shown .card").length === 45`)); await click(`${card(2)} [data-action=favorite]`); ok("그동안은 즐겨찾기가 바뀜", (await names(".shown")).startsWith("시험2|"));
await dummy.open(); await dummy.type({ damage: "12조", time: "2분" }); await dummy.save(); ok("저장이 막히면 허수딜을 저장하지 못했다고 함", await dummy.status() === "브라우저가 저장을 막아 저장하지 못했습니다." && await ev(`document.querySelector("${dummy.part("remove")}").hidden`), await dummy.status()); await ev("history.back()"); await until(`${screen} === "picker"`);
await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier });
const blocked = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `for (const name of ["localStorage", "sessionStorage"]) Object.defineProperty(window, name, { get() { throw new DOMException("막힘", "SecurityError"); } });` });
await load(); await submit(KEY); ok("저장소가 모두 막히면 까닭을 알림", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.startsWith("브라우저가 저장을 막아")`)); await shot("key-blocked-1200");
await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier: blocked.identifier });
// 그림을 CORS 로 내주지 않을 때
nexon.cors = false; await cdp("Page.reload"); await until(`${screen} === "picker"`); await click(`${card(1)} .pick`);
ok("CORS 가 없어도 캐릭터가 섬", await until(`document.querySelector("#panel-overview .look")?.naturalWidth === 300 && !document.querySelector("#panel-overview .look").hidden`)); await loaded(); await shot("no-cors-1200"); nexon.cors = true;
const nexonProblems = problems.filter(problem => /CORS/.test(problem)); problems.splice(0, problems.length, ...problems.filter(problem => !/CORS/.test(problem)));
ok("CORS 말고 오류·CSP 위반 없음", problems.length === 0, [...new Set(problems)].slice(0, 6).join("\n")); console.log(`     CORS 알림 ${nexonProblems.length}건(위에서 일부러 막은 것)`);

// 고지
await cdp("Page.navigate", { url: `${BASE}/notices` }); await until(`!!document.querySelector(".notices a")`); await size(360, 740); ok("고지 360 누르는 곳 32px", await smallTargets() === "" && await noScroll(), await smallTargets()); await size(1200, 800); await load();

// 스크립트가 꺼진 브라우저
await ev("sessionStorage.clear(); localStorage.clear()"); await cdp("Emulation.setScriptExecutionDisabled", { value: true }); const reloadedFrom = ours.length; await cdp("Page.reload");
// 아이콘은 다 연 뒤에 마지막으로 부른다. 그 뒤의 요청은 제출한 것이다.
for (let i = 0; i < 100 && !ours.slice(reloadedFrom).some(request => request.url.includes("/icon.")); i++) await sleep(50);
const count = ours.length; const { root } = await cdp("DOM.getDocument"); const { nodeId } = await cdp("DOM.querySelector", { nodeId: root.nodeId, selector: "#key" });
await cdp("DOM.focus", { nodeId }); await cdp("Input.insertText", { text: KEY }); await press("Enter", "Enter", 13, "\r"); await sleep(400);
ok("스크립트 없이 제출해도 요청 없음", ours.length === count); await cdp("Emulation.setScriptExecutionDisabled", { value: false });

const sent = JSON.stringify(ours); ok(`우리 서버로 간 ${ours.length}건에 키·ocid·계정 없음`, !sent.includes(KEY) && !sent.includes("SECRET"));
ok("강화 이력도 없음", !sent.includes("_history") && !sent.includes("시험하나"));
ok("본문까지 확인함", posted().every(request => request.postData) && ours.some(request => request.postData?.includes("character_list")) && ours.some(request => request.postData?.includes('"basic"')));

// 키 없이 보기. 서버에 기본 키가 있으면 body 에 data-lookup 이 붙는다. 여기서는 모듈이 돌기 전에 붙인다.
await cdp("Network.clearBrowserCache"); await load(); nexon.answers = {}; nexon.mode = "ok"; nexon.list = characters; nexon.calls.length = 0;
await size(1200, 800); ok("기본 키가 없으면 닉네임 칸도 없음", await ev(`${screen} === "key-setup" && !document.querySelector("#lookup-form").checkVisibility() && !document.querySelector("#open-key").checkVisibility() && document.querySelector("#key").checkVisibility() && document.querySelector("#key-setup .key-column").innerText.startsWith("API 키를 넣어 주세요") && !document.querySelector("#forget-key").checkVisibility()`));
const lookupScript = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `new MutationObserver((_, watching) => { if (!document.body) return; document.body.dataset.lookup = "e2e0"; watching.disconnect(); }).observe(document, { childList: true, subtree: true });` });
await cdp("Fetch.enable", { patterns: [{ urlPattern: `${BASE}/nexon/*` }] });
const lookupError = "#lookup-form .error", FIRST = `${screen} === "key-setup" && document.querySelector("#lookup-form input").checkVisibility()`, ALL = `document.querySelector('#worlds [data-world=""]').ariaLabel === "전체, 캐릭터 45명"`;
const lookUp = async name => { await ev(`(() => { const form = document.querySelector("#lookup-form"); form.elements[0].value = ${JSON.stringify(name)}; form.requestSubmit(); })()`); await sleep(50); await until(`!document.querySelector("#lookup-form button").ariaDisabled`); };
/** 그동안 우리 서버에 부른 것. 넥슨에 바로 간 것이 있으면 함께 적는다. */
const lookedUp = async action => {
    const [asked, called] = [lookups.length, nexon.calls.length]; await action(); await sleep(200);
    const direct = nexon.calls.slice(called).filter(({ key }) => key).map(({ name }) => `바로 ${name}`);
    return [...lookups.slice(asked).map(({ path }) => path.replace(/\?.*/, "").replace(/.*\//, "")), ...direct].sort().join();
};
const keyDialog = {
    isOpen: `document.querySelector("#key-dialog").open`,
    error: () => text("#dialog-key-error"),
    /** 브라우저는 닫았다는 것을 조금 뒤에 알린다. */
    close: async () => { await click("#close-key-dialog"); await sleep(50); },
    /** 보이지 않는 칸에는 넣지 않는다. */
    submit: key => ev(`(() => { const input = document.querySelector("#dialog-key"); if (!input.checkVisibility()) return; input.value = ${JSON.stringify(key)}; input.dispatchEvent(new Event("input", { bubbles: true })); document.querySelector("#save-dialog-key").click(); })()`),
};
/** 창 뒤에 보이던 것. 닫은 뒤에도 같아야 한다. */
const behind = () => ev(`JSON.stringify([${screen}, history.length, history.state, document.querySelector("[role=tab][aria-selected=true]")?.id, [...document.querySelectorAll("main > *")].filter(x => x.checkVisibility()).map(x => x.innerText)])`);
await load();
ok("첫 화면에는 닉네임 칸과 그 아래의 키 버튼만", await ev(`${FIRST} && document.querySelector("#key-title").innerText === "닉네임으로 캐릭터 보기" && document.querySelector("#open-key").checkVisibility() && document.querySelector("#open-key").innerText === "내 캐릭터 모두 보기" && document.querySelector("#lookup-form").getBoundingClientRect().bottom < document.querySelector("#open-key").getBoundingClientRect().top && ![...document.querySelectorAll("#key-setup :is(.key-steps, .key-form, details, #key)")].some(x => x.checkVisibility()) && [...document.querySelectorAll(".primary")].filter(x => x.checkVisibility()).length === 1 && !${keyDialog.isOpen}`), await ev(`document.querySelector("#key-setup").innerText`));
ok("도구가 모두 보임", await toolRows() === "open-news,open-weekly-boss,open-enhancement,open-compare,open-dummy-damage,open-listing,open-settings" && await text("#forget-key") === "저장한 것 지우기", await toolRows());
ok("우리 서버를 거친다고 적음", (await ev(`document.querySelector(".lookup").innerText`)).includes("우리 서버를 거치고"));
for (const [w, h] of [[1200, 800], [768, 1024], [360, 740], [320, 640]]) { await size(w, h); ok(`키 없는 첫 화면 ${w}`, await noScroll() && (w > 700 || await smallTargets() === ""), await smallTargets()); await shot(`lookup-first-${w}`, w < 700); }
ok("휴대폰에서도 닉네임 칸이 첫 화면 안", await ev(`document.querySelector("#lookup-form button").getBoundingClientRect().bottom < innerHeight`)); await size(1200, 800);
ok("비워 두고 누르면 부르지 않음", await lookedUp(() => lookUp(" ")) === "" && await ev(`document.activeElement === document.querySelector("#lookup-form input")`));
ok("없는 닉네임이면 알림", await lookedUp(() => lookUp("없는이름")) === "id" && await text(lookupError) === "캐릭터를 찾지 못했습니다." && await ev(FIRST), await text(lookupError)); await shot("lookup-unknown-1200");
const LIMITED = `!${keyDialog.isOpen} && document.querySelector("#open-key").checkVisibility()`;
for (const [status, name] of [[429, "VISITOR_LIMIT"], [429, "SHARED_LIMIT"], [503, "LOOKUP_UNAVAILABLE"]]) { lookupRefusal = [status, name, `${name} 까닭입니다.`]; ok(`${name} 은 한 번만 부르고 서버가 적은 까닭을 보임`, await lookedUp(() => lookUp("시험1")) === "id" && await text(lookupError) === `${name} 까닭입니다.` && await ev(LIMITED), await text(lookupError)); }
lookupRefusal = [429, "VISITOR_LIMIT", "없는 닉네임을 5번 찾아 찾기를 멈췄습니다. 한 시간 안에 다시 풀리고, 이미 추가한 캐릭터는 그대로 볼 수 있습니다. 바로 찾으려면 내 API 키를 넣어 주세요."]; await lookUp("시험1");
for (const w of [360, 320]) { await size(w, 740); ok(`한도 안내 ${w}`, await noScroll() && await ev(LIMITED)); await shot(`lookup-limit-${w}`, true); } await size(1200, 800); lookupRefusal = undefined;

// 기본 키로는 누를 때마다 세 건, 캐릭터 하나에 열두 건까지다. 넘기는 것은 내 키로만 받는다(docs/design.md).
const MOST_PER_PRESS = 3, MOST_PER_CHARACTER = 12, perStep = {};
const spend = async (step, action) => { const names = await lookedUp(async () => { await action(); await settled(); }); perStep[step] = names ? names.split(",") : []; };
await spend("찾기", () => lookUp("시험1"));
// 찾으면 개요가 저절로 열린다. 찾기는 id 와 basic 이고 나머지는 개요가 부른 것이다.
perStep["개요"] = perStep["찾기"].filter(name => !["id", "basic"].includes(name)); perStep["찾기"] = perStep["찾기"].filter(name => ["id", "basic"].includes(name)); ok("찾으면 바로 개요", await until(at("overview", "시험1")));
for (const [page, title] of [["equipment", "장비"], ["symbols", "심볼"], ["hexa", "HEXA"], ["loadout", "세팅"], ["expiration", "만료"], ["scheduler", "일정"]]) { await spend(title, () => click(`#tab-${page}`)); ok(`키 없이 ${page}`, await until(at(page, "시험1"))); }
const stepsText = JSON.stringify(perStep); ok("닉네임 하나를 다 봐도 같은 것을 두 번 부르지 않음", Object.values(perStep).flat().sort().join() === "ability,basic,cashitem-equipment,hexamatrix,hexamatrix-stat,hyper-stat,id,item-equipment,pet-equipment,set-effect,stat,symbol-equipment", stepsText);
ok("세팅은 세 건, 만료는 두 건, 일정은 부르지 않음", ["세팅", "만료", "일정"].map(step => perStep[step].length).join() === "3,2,0", stepsText);
ok(`누를 때마다 ${MOST_PER_PRESS}건, 캐릭터 하나에 ${MOST_PER_CHARACTER}건까지`, Object.values(perStep).every(calls => calls.length <= MOST_PER_PRESS) && Object.values(perStep).flat().length <= MOST_PER_CHARACTER, stepsText);
ok("키 없는 일정은 보스컷만", await ev(`document.querySelectorAll("#panel-scheduler .boss .cuts").length > 0 && !document.querySelector("#panel-scheduler .schedule-top input") && !document.querySelector("#panel-scheduler .done-count").checkVisibility()`) && (await text("#panel-scheduler .schedule-top")).includes("보스컷만 보입니다")); await loaded(); await shot("lookup-scheduler-1200");
await click("#tab-loadout"); await settled(); for (const w of [1200, 360, 320]) { await size(w, 740); ok(`키 없는 세팅은 유니온 자리에 키를 넣는 버튼 ${w}`, await ev(`!document.querySelector("#fetch-union").checkVisibility() && document.querySelector("#panel-loadout [data-action=ask-key]").checkVisibility()`) && await noScroll() && (w > 700 || await smallTargets("#panel-loadout") === ""), await smallTargets("#panel-loadout")); await ev(`document.querySelector("#panel-loadout [data-action=ask-key]").scrollIntoView({ block: "center" })`); await shot(`lookup-union-${w}`); } await size(1200, 800); await ev("scrollTo(0, 0)");
await click("#tab-overview"); await loaded(); await shot("lookup-overview-1200"); ok("오류는 지워짐", await text(lookupError) === ""); ok("다시 열거나 바로 새로고침해도 부르지 않음", await lookedUp(async () => { for (const page of ["equipment", "symbols", "hexa", "loadout", "expiration", "scheduler", "overview"]) await click(`#tab-${page}`); await click("#refresh"); await idle(); }) === "" && (await notice()).startsWith("받은 지 10분이 안 돼"), await notice());
await later(9); ok("9분 뒤에는 새로고침해도 부르지 않음", await lookedUp(async () => { await click("#refresh"); await idle(); }) === ""); await later(2); ok("10분이 지나면 다시 부름", await lookedUp(async () => { await click("#refresh"); await idle(); }) === "basic,stat"); await settled();
await later(11); lookupRefusal = [429, "VISITOR_LIMIT", "하루 몫을 다 썼습니다."]; ok("보던 중 한도를 넘으면 보던 것은 두고 알림", !(await lookedUp(async () => { await click("#refresh"); await idle(); })).includes("바로") && await notice() === "하루 몫을 다 썼습니다." && await ev(at("overview", "시험1")), await notice()); await shot("lookup-notice-1200");
const noticeKey = `document.querySelector("#notice-key").checkVisibility()`, isPressable = selector => ev(`(r => document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2))(document.querySelector("${selector}").getBoundingClientRect())?.closest("button")?.matches("${selector}") ?? false`);
ok("창은 저절로 뜨지 않고 알림 글 옆에 키를 넣는 버튼이 생김", await ev(`!${keyDialog.isOpen} && ${noticeKey} && (([notice, button]) => notice.right <= button.left && button.top < notice.bottom && notice.top < button.bottom)(["#notice", "#notice-key"].map(x => document.querySelector(x).getBoundingClientRect()))`));
// 새로고침은 늘 위에 붙어 있어, 문서를 민 채 눌러도 알림과 버튼이 함께 보여야 한다.
lookupRefusal = [429, "SHARED_LIMIT", "키 없이 보는 사람들이 함께 쓰는 한 시간 몫을 다 썼습니다. 한 시간 안에 다시 풀립니다. 바로 보려면 내 API 키를 넣어 주세요."];
for (const [w, h, large] of [[390, 844], [360, 740], [320, 640], [320, 640, true], [740, 360]]) { await size(w, h); if (large) await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`); await later(11); await ev("scrollTo(0, 500)"); await click("#refresh"); await idle(); await nextFrame(); const name = `${w}${large ? " 글자 200%" : ""}`; ok(`문서를 민 채 새로고침해도 한도 알림의 버튼이 보임 ${name}`, await ev(`scrollY > 300 && ${noticeKey}`) && await isPressable("#notice-key") && await noScroll() && await smallTargets("#notice-box") === "", `${await ev("scrollY")} ${await smallTargets("#notice-box")}`); await shot(`lookup-notice-${name.replaceAll(" ", "-")}`); await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`); } await size(1200, 800);
await click("#notice-key"); ok("그 버튼을 누르면 키 창", await ev(`${keyDialog.isOpen} && document.activeElement.id === "dialog-key"`)); await keyDialog.close(); ok("닫으면 그 버튼에 초점", await ev(`!${keyDialog.isOpen} && document.activeElement.id === "notice-key"`));
lookupRefusal = [502, "LOOKUP_FAILED", "넥슨에서 받지 못했습니다."]; await click("#refresh"); await idle(); ok("키를 넣으라는 글이 아니면 버튼도 없음", await notice() === "넥슨에서 받지 못했습니다." && !await ev(noticeKey), await notice()); lookupRefusal = undefined;

// 내 키가 있어야 되는 것. 창을 띄우지 않고 그 화면에 까닭과 버튼을 보인다.
const LOCKED_TABS = { skills: "스킬은 캐릭터마다 넥슨을 열두 번", growth: "성장은 날짜마다", history: "기록은 날짜마다" }, LOCKED_TOOLS = { "weekly-boss": "키를 발급받은 넥슨 계정의 캐릭터만", enhancement: "키를 발급받은 넥슨 계정의 강화 이력만" };
const PAGE_KEY = "#page-locked [data-action=ask-key]", toolKey = name => `#${name} > .guide [data-action=ask-key]`, PAGE_LOCKED = `document.querySelector("#page-locked").checkVisibility()`, REFRESH_OFF = `document.querySelector("#refresh").ariaDisabled === "true"`;
const isToolLocked = name => `${screen} === "${name}" && document.querySelector("#${name} > .guide").checkVisibility() && !document.querySelector("#${name} .tool-body").checkVisibility()`;
for (const [selector, guide, button, isLocked, reason] of [...Object.entries(LOCKED_TABS).map(([page, reason]) => [`#tab-${page}`, "#page-locked", PAGE_KEY, `${PAGE_LOCKED} && ${REFRESH_OFF} && document.querySelector("#tab-${page}").ariaSelected === "true"`, reason]), ...Object.entries(LOCKED_TOOLS).map(([tool, reason]) => [`#open-${tool}`, `#${tool} > .guide`, toolKey(tool), isToolLocked(tool), reason])]) {
    const names = await lookedUp(() => click(selector)); ok(`${selector} 는 부르지 않고 까닭과 버튼을 보임`, names === "" && await until(`${isLocked} && !${keyDialog.isOpen}`) && (await text(`${guide} p`)).startsWith(reason), `${names} ${await behind()}`); await loaded(); await shot(`locked-${selector.slice(1)}-1200`);
    for (const [w, h, large] of [[360, 740], [320, 640], [320, 640, true]]) { await size(w, h); if (large) await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`); await sleep(100); ok(`${selector} 의 안내 ${w}${large ? " 글자 200%" : ""}`, await noScroll() && await smallTargets("main") === "", await smallTargets("main")); if (!large) await shot(`locked-${selector.slice(1)}-${w}`); await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`); } await size(1200, 800);
    const wasLocked = await behind(), keyNames = await lookedUp(async () => { await click(button); ok(`${selector} 의 안내에서 누르면 키 창`, await ev(`${keyDialog.isOpen} && document.activeElement.id === "dialog-key"`)); await keyDialog.close(); }); ok(`${selector} 의 창을 닫으면 안내 그대로이고 누른 버튼에 초점`, keyNames === "" && await behind() === wasLocked && await ev(`!${keyDialog.isOpen} && document.activeElement === document.querySelector("${button}")`), `${keyNames} ${await behind()}`);
}
await click("#switcher"); await click(".shown .card .pick"); ok("보던 캐릭터로 돌아오면 보던 탭의 안내", await until(`${screen} === "character" && ${PAGE_LOCKED} && document.querySelector("#tab-history").ariaSelected === "true"`)); ok("꺼진 새로고침을 눌러도 부르지 않음", await lookedUp(() => click("#refresh")) === "");
const lockedBefore = lookups.length; await ev("void (window.old = true)"); await cdp("Page.reload"); ok("F5 도 그 탭의 안내", await until(`!window.old && ${screen} === "character" && ${PAGE_LOCKED} && document.querySelector("#tab-history").ariaSelected === "true"`)); await sleep(300); ok("키 없이 연 성장과 기록은 아무 날도 부르거나 남기지 않음", !lookups.slice(lockedBefore).some(({ path }) => path.includes("date=")) && (await storedDays()).length === 0);
await click("#tab-equipment"); await settled(); const wasBehind = await behind(); ok("위의 버튼도 같은 이름", await ev(`document.querySelector("#enter-key").innerText.trim()`) === "내 캐릭터 모두 보기"); ok("위의 버튼은 부른 것 없이 키 창", await lookedUp(async () => { await click("#enter-key"); ok("칸에 초점", await ev(`${keyDialog.isOpen} && document.activeElement.id === "dialog-key"`)); await keyDialog.close(); }) === "" && await behind() === wasBehind && await ev(`!${keyDialog.isOpen} && document.activeElement.id === "enter-key"`), await behind());
await click("#enter-key"); await shot("key-dialog-1200"); ok("키 화면과 같은 안내", await ev(`["#dialog-key-notice", "#key-dialog .key-steps", "#key-dialog summary"].every(x => document.querySelector(x).checkVisibility()) && !document.querySelector("#key-dialog details").open && document.querySelectorAll("#key-gains li").length === 3 && document.querySelector("#key-gains").checkVisibility() && document.querySelector("#key-dialog .key-steps").textContent === document.querySelector("#key-setup .key-steps").textContent && document.querySelector("#save-dialog-key").disabled`) && await text("#dialog-key-notice") === await text("#key-notice")); ok("창에서도 발급 버튼은 1단계 줄", await ev(`(x => x.textContent === "키 발급받기" && x.href.startsWith("https://openapi.nexon.com/") && document.querySelectorAll("#key-dialog a").length === 1)(document.querySelector("#key-dialog li:first-child a"))`));
const tabbed = new Set(); for (let n = 0; n < 8; n++) { await press("Tab", "Tab", 9); tabbed.add(await ev(`document.querySelector("#key-dialog").contains(document.activeElement) ? document.activeElement.id || document.activeElement.textContent : document.activeElement === document.body ? "" : "밖"`)); } ok("Tab 이 창 밖으로 나가지 않음", !tabbed.has("밖") && ["dialog-key", "키 발급받기", "저장하는 것 자세히", "close-key-dialog"].every(name => tabbed.has(name)), [...tabbed].join());
await keyDialog.submit("키 키"); ok("창에서도 형식 오류", (await keyDialog.error()).startsWith("키 형식이 아닙니다") && await ev(keyDialog.isOpen), await keyDialog.error());
await press("Escape", "Escape", 27); ok("Esc 로 닫고 누른 버튼에 초점", await until(`!${keyDialog.isOpen} && document.querySelector("#dialog-key").value === ""`) && await ev(`document.activeElement.id === "enter-key"`) && await behind() === wasBehind); await click("#enter-key"); ok("다시 열면 앞의 오류가 없음", await keyDialog.error() === "");
// 다른 창에서 넣은 키가 기억돼 있다. 이 창은 그 전에 열려 키 없이 본다.
const OTHERS = `localStorage["api-key"] === "others-key" && sessionStorage["api-key"] === undefined`; await ev(`void (localStorage["api-key"] = "others-key")`);
nexon.mode = "OPENAPI00005"; const rejectedNames = await lookedUp(async () => { await keyDialog.submit(KEY); await until(`document.querySelector("#dialog-key-error").textContent !== ""`); }); ok("거절된 키는 저장하지 않고 창에 알림. 다른 창에서 넣은 키는 남음", rejectedNames === "바로 list" && (await keyDialog.error()).includes("올바르지") && await ev(`${keyDialog.isOpen} && document.activeElement.id === "dialog-key" && ${OTHERS}`) && await behind() === wasBehind, `${rejectedNames} ${await keyDialog.error()}`); await shot("key-dialog-rejected-1200"); nexon.mode = "ok";
for (const [w, h] of [[360, 740], [320, 640], [740, 360]]) { await size(w, h); ok(`키 창 ${w}`, await noScroll() && await ev(`(r => r.left >= 0 && r.right <= innerWidth && r.top >= 0 && r.bottom <= innerHeight)(document.querySelector("#key-dialog").getBoundingClientRect()) && document.querySelector("#key-dialog").scrollWidth <= document.querySelector("#key-dialog").clientWidth`)); await shot(`key-dialog-${w}`); } await size(1200, 800);
nexon.answers = { list: { wait: 800 } }; await ev(`document.querySelector("#save-dialog-key").disabled = false`); await ev(`document.querySelector("#save-dialog-key").focus()`); await keyDialog.submit(KEY); await until(`document.querySelector("#save-dialog-key").textContent === "확인하는 중"`); ok("확인하는 동안에도 초점은 저장 버튼에", await ev(`document.activeElement.id === "save-dialog-key" && document.activeElement.ariaDisabled === "true"`)); await keyDialog.close(); await sleep(1200); ok("확인하는 중에 닫으면 키를 두지 않고 보던 그대로", await ev(OTHERS) && await behind() === wasBehind && await text("#save-dialog-key") === "저장", await behind()); nexon.answers = {};
for (const isChecking of [false, true]) {
    await click("#tab-symbols"); await settled(); await click("#tab-equipment"); await click("#enter-key"); if (isChecking) { nexon.answers = { list: { wait: 800 } }; await keyDialog.submit(KEY); await sleep(100); }
    const names = await lookedUp(async () => { await ev("history.back()"); await until(at("symbols", "시험1")); }); await sleep(isChecking ? 1200 : 100); nexon.answers = {};
    ok(`키 창을 띄운 채 뒤로 가면 창을 닫고 앞의 화면으로${isChecking ? ". 확인하던 키는 버림" : ""}`, !names.includes("바로 basic") && await ev(`!${keyDialog.isOpen} && ${at("symbols", "시험1")} && document.activeElement.id === "tab-equipment" && ${OTHERS}`), `${names} ${await behind()}`);
}
await ev(`void localStorage.removeItem("api-key")`);
await click("#tab-hexa"); await settled(); ok("닫은 뒤에도 키 없이 이어서 봄", await lookedUp(async () => { await later(11); await click("#refresh"); await idle(); }) === "hexamatrix,hexamatrix-stat" && await until(at("hexa", "시험1")));
await click("#tab-overview"); await settled();
// 창보다 긴 안내. 초점을 칸에 두면 발급 순서가 밀려 올라가고, 앞에서 밀어 둔 자리도 남는다.
for (const [w, h, large] of [[320, 640, true], [740, 360, false]]) {
    await size(w, h); if (large) await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`); await sleep(100); await ev(`document.querySelector("#enter-key").focus()`);
    for (const time of ["", "다시 "]) {
        await click("#enter-key"); ok(`긴 창을 ${time}열면 맨 위부터 보임 ${w}`, await ev(`(x => x.scrollHeight > x.clientHeight && x.scrollTop === 0 && document.activeElement === x.querySelector("li a"))(document.querySelector("#key-dialog"))`), await ev(`document.querySelector("#key-dialog").scrollTop + " " + document.activeElement.id`)); if (!time) await shot(`key-dialog-long-${w}`);
        await click("#key-dialog summary"); await ev(`document.querySelector("#close-key-dialog").scrollIntoView()`); await sleep(50); const tornSteps = await torn("#key-dialog li", /로그인합니다|애플리케이션|메이플스토리를|복사합니다|저장합니다/g);
        ok(`펼쳐도 닫기까지 닿고 가로로 넘치지 않음 ${w}`, tornSteps === "" && await noScroll() && await smallTargets("#key-dialog") === "" && await ev(`(x => x.scrollWidth <= x.clientWidth && document.elementFromPoint(...(r => [r.left + r.width / 2, r.top + r.height / 2])(document.querySelector("#close-key-dialog").getBoundingClientRect())).id === "close-key-dialog")(document.querySelector("#key-dialog"))`), `${tornSteps} ${await smallTargets("#key-dialog")}`); await click("#key-dialog summary"); await keyDialog.close();
    }
    await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`);
}
await size(1200, 800);
await dummy.open(); ok("허수딜", (await dummy.name()).startsWith("시험1 "), await dummy.name()); await dummy.type({ damage: "12조", time: "2분" }); const dummyNames = await lookedUp(async () => { await click(dummy.part("save")); await until(`!document.querySelector('${dummy.part("save")}').ariaDisabled`); await settled(); }); ok("허수딜 저장은 두 건까지", !dummyNames.includes("바로") && dummyNames.split(",").length <= 2 && await ev(`localStorage.dummies !== undefined`), dummyNames);
await click("#open-listing"); ok("매물 계산", await until(atListing));

// 고르기
await click("#switcher"); ok("고르기에는 추가한 캐릭터만 있고 모두 보는 법을 적음", await until(`${screen} === "picker" && document.querySelectorAll(".shown .card").length === 1`) && await ev(`!document.querySelector("#sync").checkVisibility() && document.querySelector("#enter-key").checkVisibility() && document.querySelector(".all-characters button").checkVisibility()`)); await loaded(); await shot("lookup-picker-1200");
ok("모두 보기 카드는 맨 끝에 있고 옆의 카드와 크기가 같으며 수에 들지 않음", await ev(`(cards => cards.lastElementChild.matches(".all-characters") && new Set([...cards.children].map(x => (r => [r.width, r.height].map(Math.round).join())(x.getBoundingClientRect()))).size === 1)(document.querySelector(".cards.shown"))`) && await text(".world-count") === "1명", await ev(`[...document.querySelector(".cards.shown").children].map(x => (r => [r.width, r.height].join())(x.getBoundingClientRect())).join(" ")`));
await size(320, 640); await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`); await sleep(100); ok("글자를 키워도 카드의 글이 다 보임", await noScroll() && await ev(`(x => x.scrollWidth <= x.clientWidth && x.scrollHeight <= x.clientHeight)(document.querySelector(".all-characters button"))`)); await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`); await size(1200, 800);
await click(".all-characters button"); ok("그 카드도 키 창", await ev(keyDialog.isOpen)); await keyDialog.close(); ok("닫으면 그 카드에 초점", await ev(`document.activeElement === document.querySelector(".all-characters button")`));
await addCharacter("시험2"); ok("고르기에서도 추가", await until(at("overview", "시험2"))); await settled(); for (const w of [360, 320]) { await size(w, 740); await click("#switcher"); ok(`키 없는 고르기 ${w}`, await noScroll() && await smallTargets() === "", await smallTargets()); await shot(`lookup-picker-${w}`, true); } await size(1200, 800);
await load(); ok("다시 열면 고르기로", await until(`${screen} === "picker" && document.querySelectorAll(".shown .card").length === 2`)); await ev("sessionStorage.clear()"); await load(); await until(`${screen} === "picker" && document.querySelectorAll(".shown .card").length === 2`); ok("그림 채우기는 내 키가 있을 때만", await ev(`!document.querySelector(".fill-looks").checkVisibility()`));
await click('.shown .card[data-name="시험2"] [data-action=favorite]'); await load(); ok("즐겨찾기가 있으면 그 캐릭터로", await until(at("overview", "시험2"))); await settled();
await ev("void (window.old = true)"); await cdp("Page.reload"); ok("새로고침해도 보던 캐릭터", await until(`!window.old && ${at("overview", "시험2")}`)); await settled();

// 키 창에서 키를 넣기
const REJECTED = `${FIRST} && ${keyDialog.isOpen} && document.querySelector("#dialog-key-error").textContent !== ""`, ADDED_BACK = `document.querySelector("#switcher").checkVisibility()`;
const REMEMBERED = `localStorage["api-key"] === ${JSON.stringify(KEY)}`, beforeKey = lookups.length; await click("#tab-skills"); await click(PAGE_KEY); const enteredNames = await lookedUp(async () => { await keyDialog.submit(KEY); await until(at("skills", "시험2")); await settled(); }); ok("저장하면 창이 닫히고 안내만 보이던 탭이 바로 열림", await ev(`!${keyDialog.isOpen} && document.activeElement.id === "tab-skills" && ${ALL}`), await behind()); ok("넥슨이 받아 준 키는 다음에 여는 창도 씀", await ev(REMEMBERED)); ok("키를 넣고 받는 것은 목록과 그 탭의 것뿐", enteredNames.split(",").every(name => /^바로 (list|link-skill|skill-)/.test(name)) && enteredNames.split(",").length === 13, enteredNames);
ok("추가한 캐릭터가 계정의 것이 되면 개요도 맞춤", await (async () => { await click("#tab-overview"); await settled(); return ev(`document.querySelector("#panel-overview").textContent.includes("일정")`); })());
await click("#switcher"); ok("계정의 캐릭터가 더해지고 추가한 것은 한 번만", await ev(`${ALL} && [...document.querySelectorAll(".shown .card")].filter(x => x.dataset.name === "시험2").length === 1 && !document.querySelector(".all-characters").checkVisibility()`) && (await names(".shown")).startsWith("시험2|"), (await names(".shown")).slice(0, 40));
await click("#open-weekly-boss"); await until(`${screen} === "weekly-boss"`); await click("#open-news"); await news.done(); ok("키가 있으면 우리 서버에 넥슨을 부르지 않고 키 창도 뜨지 않음", lookups.length === beforeKey && await ev(`!${keyDialog.isOpen}`), lookups.slice(beforeKey).map(({ path }) => path).join()); ok("키 지우기로 돌아옴", await text("#forget-key") === "키 지우기" && await text("#remove-key") === "키 지우기");
// 키 바꾸기. 저장한 것은 그대로 두고, 새 키를 넥슨이 받아 줄 때만 바꾼다.
const OTHER = "another-fake-key", keeps = key => `sessionStorage["api-key"] === "${key}" && localStorage["api-key"] === "${key}"`;
await click("#open-settings"); ok("키가 있으면 바꾸는 창이고 오늘 부른 횟수를 적음", await until(`/^지금 키로 오늘 이 브라우저에서 넥슨을 [1-9][\\d,]*번 불렀습니다$/.test(document.querySelector("#calls-today").textContent)`) && await ev(`${keyDialog.isOpen} && document.querySelector("#key-dialog-title").textContent === "설정" && document.querySelector("#key-dialog-part").textContent === "API 키 바꾸기" && document.querySelector("#forget-key").checkVisibility() && document.querySelector("#calls-today").checkVisibility() && !document.querySelector("#key-gains").checkVisibility()`), await text("#calls-today")); await shot("key-change-1200"); await size(360, 740); ok("바꾸는 창 360", await noScroll() && await smallTargets("#key-dialog") === "", await smallTargets("#key-dialog")); await shot("key-change-360"); await size(1200, 800);
nexon.mode = "OPENAPI00005"; await keyDialog.submit(OTHER); ok("바꿀 키가 거절되면 까닭을 적고 앞의 키를 둠", await until(`document.querySelector("#dialog-key-error").textContent.startsWith("API 키가 올바르지")`) && await ev(`${keyDialog.isOpen} && ${keeps(KEY)} && document.querySelector("#save-dialog-key").textContent === "저장"`), await keyDialog.error()); nexon.mode = "ok";
nexon.answers = { list: { wait: 600 } }; await keyDialog.submit(OTHER); await sleep(100); const isCheckingKey = await text("#save-dialog-key") === "확인하는 중"; await keyDialog.close(); await sleep(800); nexon.answers = {}; ok("확인하는 중에 닫아도 앞의 키를 씀", isCheckingKey && await ev(`!${keyDialog.isOpen} && ${keeps(KEY)} && ${screen} === "news" && document.activeElement.id === "open-settings" && document.querySelector("#save-dialog-key").textContent === "저장"`), await behind());
const addedBefore = await ev("localStorage.added"); for (const key of [OTHER, KEY]) { await ev("void (window.old = true)"); await click("#open-settings"); await keyDialog.submit(key); ok(`받아 주면 새로 열어 ${key === KEY ? "앞의" : "새"} 키로 보고 저장한 것은 남음`, await until(`!window.old && ${screen} === "news" && ${keeps(key)} && ${ALL}`) && await ev("localStorage.added") === addedBefore, await behind()); await news.done(); }
nexon.mode = "OPENAPI00005"; await click("#sync"); ok("키가 거절되면 첫 화면에 키 창을 띄워 까닭을 알림", await until(REJECTED) && (await keyDialog.error()).startsWith("저장한 키를 넥슨이 거절했습니다. API 키가 올바르지") && await ev(`document.activeElement.id === "dialog-key" && document.querySelector("#dialog-key-error").checkVisibility()`), `${await behind()} ${await keyDialog.error()}`); nexon.mode = "ok"; await until(ADDED_BACK); await shot("key-dialog-stored-rejected-1200"); await keyDialog.close(); ok("닫으면 첫 화면의 버튼에 초점", await ev(`${FIRST} && !${keyDialog.isOpen} && document.activeElement.id === "open-key"`)); ok("거절된 뒤에도 추가한 캐릭터로 돌아감", await until(`document.querySelector("#switcher").checkVisibility()`)); await shot("lookup-rejected-1200"); await click("#switcher"); ok("추가한 캐릭터만 남음", await until(`${screen} === "picker" && document.querySelectorAll(".shown .card").length === 2`));
await click("#open-enhancement"); await click(toolKey("enhancement")); await keyDialog.submit(KEY); ok("도구에서 키를 넣으면 그 도구로", await until(`${screen} === "enhancement" && ${ALL} && !${keyDialog.isOpen} && document.querySelector("#enhancement .tool-body").checkVisibility()`)); await click("#switcher"); await click('.shown .card[data-name="시험2"] .pick'); await until(at("overview", "시험2")); await settled(); await click("#tab-loadout"); await settled(); await click("#tab-overview");
nexon.mode = "OPENAPI00005"; await click("#sync"); await until(`${REJECTED} && ${ADDED_BACK}`); nexon.mode = "ok"; await ev("history.back()"); ok("키를 지운 뒤 뒤로 가도 세팅이 열리고 기록을 늘리지 않음", await until(at("loadout", "시험2")) && await ev(`!${keyDialog.isOpen}`)); await settled(); await ev("history.back()"); ok("한 번 더 뒤로 갈 수 있음", await until(`history.state?.page === "overview" || ${screen} === "picker"`)); await settled();
await until(`${screen} === "character"`) || await click('.shown .card[data-name="시험2"] .pick'); await until(at("overview", "시험2")); await settled(); await ev(`document.querySelector("#enter-key").focus()`); await click("#enter-key"); await keyDialog.submit(KEY); ok("위의 버튼으로 넣으면 보던 화면 그대로 목록만 늘어나고 초점은 화면 안에", await until(`!${keyDialog.isOpen} && ${ALL} && document.querySelector("#sync").checkVisibility()`) && await until(at("overview", "시험2")) && await ev(`document.activeElement !== document.body && document.activeElement.checkVisibility()`), await behind()); await settled();
const scheduleNames = await lookedUp(async () => { await click("#tab-scheduler"); await settled(); }); ok("보던 캐릭터가 계정의 것이 되면 일정도 나옴", scheduleNames === "바로 scheduler" && !(await text("#panel-scheduler")).includes("보스컷만 보입니다"), scheduleNames);
await forget();
// 고르기의 버튼으로 넣기. 계정에 없는 캐릭터는 열 때 닉네임으로 다시 찾고, 즐겨찾기와 허수딜 기록이 이어진다.
nexon.list = characters.slice(0, 10); await lookUp("시험20"); await until(at("overview", "시험20")); await settled(); await dummy.open(); await dummy.type({ damage: "12조", time: "2분" }); await click(dummy.part("save")); await until(`!document.querySelector('${dummy.part("save")}').ariaDisabled`); await settled();
await click("#switcher"); await click(".shown .card [data-action=favorite]"); await ev(`document.querySelector(".all-characters button").focus()`); await click(".all-characters button"); const pickerNames = await lookedUp(async () => { await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen}`); }); ok("고르기에서 넣으면 목록만 받고 초점은 제목에", pickerNames === "바로 list" && await ev(`${screen} === "picker" && document.activeElement.id === "world-title" && document.querySelectorAll(".shown .card").length === 11`), `${pickerNames} ${await behind()}`);
ok("즐겨찾기가 이어짐", (await names(".shown")).startsWith("시험2|시험20|시험0|"), await names(".shown"));
const foundNames = await lookedUp(async () => { await click('.shown .card[data-name="시험20"] .pick'); await until(at("overview", "시험20")); await settled(); }); ok("계정에 없는 캐릭터는 닉네임으로 다시 찾고 받아 둔 것은 다시 부르지 않음", foundNames === "바로 id,바로 item-equipment", foundNames);
ok("허수딜과 즐겨찾기가 이어짐", (await text("#panel-overview")).includes("내 허수딜") && await ev(`!document.querySelector("#switcher .star").hidden && Object.keys(JSON.parse(localStorage.dummies)).length === 1`)); const reopened = await lookedUp(async () => { await click("#switcher"); await click('.shown .card[data-name="시험20"] .pick'); await until(at("overview", "시험20")); await settled(); }); ok("한 번 찾은 뒤에는 다시 찾지 않음", reopened === "", reopened);
// 보던 캐릭터를 키 없는 다른 창이 다시 찾아 ocid 가 바뀌었다. 불러오면 이름표로는 찾아지지만 받아 둔 것은 옛 ocid 의 것이라 다시 연다.
const changeElsewhere = () => ev(`void (localStorage.added = JSON.stringify(JSON.parse(localStorage.added).map(item => item.character_name === "시험20" ? { ...item, ocid: "${seal("SECRET-OCID-20")}", labels: [...item.labels ?? [], history.state.label] } : item)))`);
await changeElsewhere(); await click("#sync"); await until(`!document.querySelector("#sync").ariaDisabled`); ok("다른 창에서 ocid 가 바뀐 캐릭터를 보다 불러와도 그대로 보임", await until(at("overview", "시험20"))); await settled();
await changeElsewhere(); nexon.failing = "id"; await click("#sync"); ok("그 캐릭터를 다시 찾지 못하면 고르기에서 까닭을 알림", await until(`${screen} === "picker" && document.querySelector("#library-error").textContent !== ""`), await behind()); nexon.failing = undefined;
await click("#switcher"); await click('.shown .card[data-name="시험20"] .pick'); ok("다시 누르면 열림", await until(at("overview", "시험20"))); await settled();
// 키가 거절되면 그 키로 받은 ocid 는 우리 서버에 보내지 않는다.
await click("#switcher"); for (const name of ["시험22", "시험21"]) { await click("#switcher"); await addCharacter(name); await until(at("overview", name)); await settled(); } nexon.mode = "OPENAPI00005"; await click("#sync"); await until(`${REJECTED} && ${ADDED_BACK}`); nexon.mode = "ok"; await keyDialog.close(); await ev("void (window.old = true)"); await cdp("Page.reload"); await until(`!window.old && ["picker", "character"].includes(${screen})`); await until(at("overview", "시험20")); await settled();
await dummy.open(); await dummy.pick("시험22"); await dummy.type({ damage: "12조", time: "2분" }); const dummyFound = await lookedUp(async () => { await click(dummy.part("save")); await until(`!document.querySelector('${dummy.part("save")}').ariaDisabled`); await settled(); }); ok("허수딜도 닉네임으로 다시 찾은 뒤에 받아 저장함", dummyFound === "id,item-equipment,stat" && (await dummy.name()).startsWith("시험22 ") && await text(dummy.part("status")) === "저장했습니다.", `${dummyFound} ${await dummy.name()} ${await text(dummy.part("status"))}`); await click("#switcher");
lookupRefusal = [429, "VISITOR_LIMIT", "찾기를 멈췄습니다."]; const refusedNames = await lookedUp(async () => { await click('.shown .card[data-name="시험21"] .pick'); await until(`document.querySelector("#library-error").textContent !== ""`); }); ok("다시 찾지 못하면 고르기에서 까닭을 알림", refusedNames === "id" && await text("#library-error") === "찾기를 멈췄습니다." && await ev(`${screen} === "picker" && document.activeElement.id === "world-title"`), refusedNames); await shot("lookup-refind-refused-1200"); lookupRefusal = undefined;
const againNames = await lookedUp(async () => { await click('.shown .card[data-name="시험21"] .pick'); await until(at("overview", "시험21")); await settled(); }); ok("거절된 키로 추가한 캐릭터는 닉네임으로 다시 찾아 엶", againNames === "basic,id,stat" && lookups.at(-1).path.includes(SEALED) && await text("#library-error") === "", againNames);
await ev("history.back()"); await until(`${screen} === "picker"`); await ev("history.forward()"); ok("앞뒤로 가도 그 캐릭터", await until(at("overview", "시험21"))); await settled();
// 다시 찾는 캐릭터를 다른 창이 먼저 바꿨거나 뺐거나, 두 번 눌렀을 때.
const oldAdded = await ev("localStorage.added"), stale = async after => { await ev(`void (localStorage.added = JSON.stringify(JSON.parse(${JSON.stringify(oldAdded)}).map(item => item.character_name === "시험21" ? { ...item, ocid: "sealed.old.21", labels: [] } : item)))`); await click("#switcher"); await load(); await until(`["picker", "character"].includes(${screen})`); await settled(); if (await ev(`${screen} === "character"`)) await click("#switcher"); await ev(`void (localStorage.added = ${after})`); }; const addedNames = `JSON.parse(localStorage.added).filter(item => item.character_name === "시험21").map(item => item.ocid.startsWith("${SEALED}")).join()`;
await stale(JSON.stringify(oldAdded)); await click('.shown .card[data-name="시험21"] .pick'); ok("다른 창에서 먼저 바꾼 캐릭터도 열리고 목록에 하나 남음", await until(at("overview", "시험21")) && await ev(addedNames) === "true", await ev(addedNames)); await settled();
await stale("localStorage.added"); await ev(`void (card => { card.click(); card.click(); })(document.querySelector('.shown .card[data-name="시험21"] .pick'))`); ok("찾는 사이에 또 눌러도 목록에 하나 남음", await until(at("overview", "시험21")) && (await settled(), await ev(addedNames)) === "true", await ev(addedNames)); await settled();
await stale(`JSON.stringify(JSON.parse(${JSON.stringify(oldAdded)}).filter(item => item.character_name !== "시험21"))`); await click('.shown .card[data-name="시험21"] .pick'); ok("다른 창에서 뺀 캐릭터를 누르면 고르기에서 까닭을 알림", await until(`${screen} === "picker" && document.querySelector("#library-error").textContent === "다른 창에서 목록에서 뺀 캐릭터입니다."`) && await ev(addedNames) === "", await text("#library-error")); await settled();
await ev(`void (localStorage.added = ${JSON.stringify(oldAdded)})`); await load(); await until(`["picker", "character"].includes(${screen})`); if (await ev(`${screen} === "character"`)) await click("#switcher"); await click('.shown .card[data-name="시험21"] .pick'); await until(at("overview", "시험21")); await settled();
for (const w of [360, 320]) { await size(w, 740); await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`); await sleep(100); ok(`글자를 200% 로 키운 ${w} 에서도 이름이 보임`, await noScroll() && await ev(`(x => x.clientWidth > 0 && x.clientWidth >= x.scrollWidth)(document.querySelector("#switcher strong")) && document.querySelector("#enter-key").checkVisibility()`), await ev(`(x => x.clientWidth + "/" + x.scrollWidth)(document.querySelector("#switcher strong"))`)); await shot(`lookup-large-${w}`); await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`); ok(`위의 줄 ${w}`, await smallTargets() === "", await smallTargets()); await shot(`lookup-top-${w}`); } await size(1200, 800);
nexon.list = characters; await forget();
// 그림을 채운 뒤 목록에서 레벨이 오른 캐릭터.
await click("#open-key"); await keyDialog.submit(KEY); await until(`${screen} === "picker" && ${ALL}`); await click('#worlds [data-world="엘리시움"]'); await click(".fill-looks"); await until(`!document.querySelector(".fill-looks").checkVisibility()`); const grown = characters[43], levelBefore = grown.character_level; grown.character_level++; await later(5); await click("#sync"); await until(`document.querySelector('.card[data-name="시험43"] .pick .number')?.textContent === "Lv. ${levelBefore + 1}"`);
const grownNames = await lookedUp(async () => { await click('.card[data-name="시험43"] .pick'); await until(at("overview", "시험43")); await settled(); }); ok("그림을 채운 뒤 레벨이 올랐으면 기본 정보를 새로 받음", grownNames === "바로 basic,바로 item-equipment,바로 stat" && (await text("#switcher .switcher-subtitle")).endsWith(`Lv.${levelBefore + 1}`) && (await ev(`document.querySelector("#character").innerText`)).includes(`Lv. ${levelBefore + 1}`), `${grownNames} ${await text("#switcher .switcher-subtitle")}`); await click("#switcher"); ok("카드의 레벨도 그대로", await text('.card[data-name="시험43"] .pick .number') === `Lv. ${levelBefore + 1}`);
const keptNames = await lookedUp(async () => { await click('.card[data-name="시험44"] .pick'); await until(at("overview", "시험44")); await settled(); }); ok("레벨이 그대로면 채우면서 받은 것을 씀", keptNames === "바로 item-equipment,바로 stat", keptNames); grown.character_level--;
await forget(); ok("키를 지우면 키 없는 첫 화면", await ev(`${FIRST} && document.activeElement === document.querySelector("#lookup-form input") && localStorage.added === undefined && localStorage["api-key"] === undefined`));
await click("#open-enhancement"); await click(toolKey("enhancement")); await keyDialog.submit(KEY); ok("첫 화면에서 도구를 눌러 키를 넣어도 그 도구로", await until(`${screen} === "enhancement" && ${ALL}`)); await settled(); await forget();
await click("#open-key"); ok("첫 화면의 버튼을 누르면 키 창과 얻는 것", await ev(`${keyDialog.isOpen} && document.activeElement.id === "dialog-key" && document.querySelector("#key-gains").checkVisibility()`)); await keyDialog.submit(KEY); ok("첫 화면의 버튼으로 넣으면 계정의 캐릭터를 불러옴", await until(`!${keyDialog.isOpen} && ${screen} === "picker" && ${ALL}`) && await until(`document.activeElement.id === "world-title"`), await behind()); await forget();
await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); await later(11); lookupRefusal = [429, "SHARED_LIMIT", "함께 쓰는 몫을 다 썼습니다."]; await click("#refresh"); await idle(); await click("#notice-key"); lookupRefusal = undefined; await keyDialog.submit(KEY); ok("한도 알림의 버튼으로 넣으면 보던 캐릭터를 다시 열고 알림이 사라짐", await until(`!${keyDialog.isOpen} && ${ALL} && document.querySelector("#notice").hidden && !${noticeKey}`) && await until(at("overview", "시험1")) && await ev(`document.activeElement !== document.body && document.activeElement.checkVisibility()`), `${await notice()} ${await behind()}`); await settled(); await forget();
await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); lookupRefusal = [429, "SHARED_LIMIT", "함께 쓰는 몫을 다 썼습니다."]; await click("#tab-equipment"); await idle(); const wasStuck = await ev(`${noticeKey} && !(${at("equipment", "시험1")})`); await click("#notice-key"); lookupRefusal = undefined; nexon.failing = "list"; const pressedNames = await lookedUp(async () => { await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen} && ${at("equipment", "시험1")}`); await settled(); }); nexon.failing = undefined; ok("열지 못한 탭의 알림에서 넣으면 목록을 받지 못해도 그 탭을 내 키로 받음", wasStuck && pressedNames === "바로 id,바로 item-equipment,바로 list" && await notice() === "" && await ev(at("equipment", "시험1")), `${wasStuck} ${pressedNames} ${await notice()}`); await forget();
// 저장한 키가 거절된 뒤에는 첫 화면 뒤에 추가한 캐릭터가 놓여 있다. 그 창에서 새 키를 넣는다.
const rejectStored = async () => { nexon.mode = "OPENAPI00005"; await click("#sync"); await until(`${REJECTED} && ${ADDED_BACK}`); nexon.mode = "ok"; };
await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); await click("#enter-key"); await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen} && ${ALL}`); await until(at("overview", "시험1")); await settled();
await rejectStored(); await keyDialog.submit(KEY); ok("거절된 뒤 새 키를 넣으면 계정의 캐릭터가 열림", await until(`!${keyDialog.isOpen} && ${screen} === "picker" && ${ALL}`), await behind());
// 까닭은 칸 아래에 있어, 낮은 화면과 큰 글자에서는 창을 밀어야 보인다.
const errorShown = `(([box, error]) => error.height > 0 && error.top >= box.top && error.bottom <= box.bottom)(["#key-dialog", "#dialog-key-error"].map(x => document.querySelector(x).getBoundingClientRect()))`;
for (const [w, h, large] of [[568, 320], [390, 844, true], [320, 640, true]]) {
    await size(w, h); if (large) await ev(`void document.documentElement.style.setProperty("text-size-adjust", "200%")`);
    await rejectStored(); ok(`저장한 키가 거절된 까닭이 창 안에 보임 ${w}`, await ev(errorShown)); await shot(`key-dialog-stored-rejected-${w}`);
    await ev(`document.querySelector("#key-dialog").scrollTop = 0`); await keyDialog.submit("키 키"); ok(`형식 오류가 창 안에 보임 ${w}`, (await keyDialog.error()).startsWith("키 형식이 아닙니다") && await ev(errorShown));
    await ev(`document.querySelector("#key-dialog").scrollTop = 0`); nexon.mode = "OPENAPI00005"; await keyDialog.submit(KEY); ok(`새로 넣은 키가 거절된 까닭이 창 안에 보임 ${w}`, await until(`document.querySelector("#dialog-key-error").textContent.includes("올바르지")`) && await ev(errorShown)); nexon.mode = "ok";
    await ev(`void document.documentElement.style.removeProperty("text-size-adjust")`); await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen} && ${ALL}`);
}
await size(1200, 800);
await rejectStored(); await keyDialog.close(); await click("#open-enhancement"); await click(toolKey("enhancement")); nexon.failing = "list"; await keyDialog.submit(KEY); ok("거절된 뒤 도구에서 넣은 키로 목록을 받지 못해도 까닭과 추가한 캐릭터가 남음", await until(`!${keyDialog.isOpen} && ${screen} === "enhancement"`) && (await text("#library-error")).includes("HTTP 500") && await ev(ADDED_BACK), `${await text("#library-error")} ${await behind()}`); nexon.failing = undefined; await click("#sync"); await until(ALL); await settled();
await rejectStored(); nexon.failing = "list"; await keyDialog.submit(KEY); ok("새 키로 목록을 받지 못하면 까닭과 다시 받기", await until(`!${keyDialog.isOpen} && ${screen} === "list-failed" && document.querySelector("#list-failed button").checkVisibility()`) && await ev(`document.activeElement !== document.body && document.activeElement.checkVisibility()`), await behind()); ok("목록을 받기 전에는 기억하지 않음", await ev(`localStorage["api-key"] === undefined`)); nexon.failing = undefined; await click("#list-failed button"); ok("다시 받으면 계정의 캐릭터", await until(`${screen} === "picker" && ${ALL}`), await behind()); ok("그때 키를 기억함", await until(REMEMBERED)); await forget();
// 저장한 키가 열자마자 거절됐다. 추가한 캐릭터를 다시 놓는 것이 끝나기 전에 그 창에서 새 키를 넣는다.
const LOOKUPS = { urlPattern: `${BASE}/nexon/*` }; await lookUp("시험1"); await until(at("overview", "시험1")); await settled();
for (const isClosing of [false, true]) {
    await click("#enter-key"); await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen} && ${ALL}`); await until(at("overview", "시험1")); await settled();
    nexon.mode = "OPENAPI00005"; held.length = 0; await cdp("Fetch.enable", { patterns: [LOOKUPS, { urlPattern: "*/fragments/characters" }] }); await ev("void (window.old = true)"); await cdp("Page.reload"); const isRejected = await until(`!window.old && ${REJECTED}`); for (let n = 0; n < 200 && held.length === 0; n++) await sleep(50);
    const isPlacing = held.length === 1 && !await ev(ADDED_BACK); if (isClosing) nexon.answers = { list: { wait: 800 } }; await keyDialog.submit(KEY); await release(); await cdp("Fetch.enable", { patterns: [LOOKUPS] });
    if (!isClosing) await until(`document.querySelector("#dialog-key-error").textContent !== ""`); await keyDialog.close(); nexon.answers = {}; nexon.mode = "ok";
    ok(`열자마자 거절된 뒤 바로 넣은 키${isClosing ? "를 확인하는 중에 닫아도" : "도 거절되면"} 추가한 캐릭터로 돌아감`, isRejected && isPlacing && await until(`${FIRST} && !${keyDialog.isOpen} && ${ADDED_BACK}`), `${isRejected} ${isPlacing} ${await behind()}`); await click("#switcher"); await click('.shown .card[data-name="시험1"] .pick'); await until(at("overview", "시험1")); await settled();
}
// 추가한 캐릭터를 놓지 못한 화면에서 키를 넣다가 닫는다.
answering = ["Fetch.fulfillRequest", { responseCode: 500 }]; await cdp("Fetch.enable", { patterns: [LOOKUPS, { urlPattern: "*/fragments/characters" }] }); await visit(); const isNotPlaced = await until(`${screen} === "list-failed"`); await click("#enter-key"); nexon.answers = { list: { wait: 800 } }; await keyDialog.submit(KEY); await until(`document.querySelector("#save-dialog-key").textContent === "확인하는 중"`); await keyDialog.close(); answering = undefined; await cdp("Fetch.enable", { patterns: [LOOKUPS] });
await click("#list-failed button"); ok("놓지 못한 화면에서 키를 확인하는 중에 닫아도 다시 받기가 눌림", isNotPlaced && await until(`!${keyDialog.isOpen} && ${ADDED_BACK} && ${screen} !== "list-failed"`), `${isNotPlaced} ${await behind()}`); nexon.answers = {};
await forget();
// 찾는 중에 창을 띄우면 뒤에서 캐릭터가 열려, 누른 버튼이 사라진다.
nexon.answers = { id: { wait: 800 } }; await ev(`(() => { const form = document.querySelector("#lookup-form"); form.elements[0].value = "시험2"; form.requestSubmit(); })()`); await sleep(100); await click("#open-key"); const openedWhileFinding = await ev(`${keyDialog.isOpen} && ${screen} === "key-setup"`); await until(at("overview", "시험2")); nexon.answers = {}; ok("찾는 중에 띄운 창은 캐릭터가 열려도 남음", openedWhileFinding && await ev(keyDialog.isOpen)); await press("Escape", "Escape", 27); ok("닫으면 초점은 보이는 버튼에", await until(`!${keyDialog.isOpen} && document.activeElement.id === "enter-key" && document.activeElement.checkVisibility()`), await ev(`document.activeElement.id`)); await settled(); await click("#forget-key"); await click("#remove-key"); await until(FIRST);

await click("#open-listing"); await until(atListing); await click("#enter-key"); const openedAtTool = await ev(keyDialog.isOpen); await ev("history.back()"); ok("도구에서 창을 띄운 채 첫 화면으로 돌아가면 초점은 보이는 버튼에", openedAtTool && await until(`${FIRST} && !${keyDialog.isOpen} && document.activeElement.id === "open-key"`), await ev("document.activeElement.id || document.activeElement.tagName"));

// 캐릭터를 하나도 열지 않고 도구부터 누른다. 모듈과 character.css 를 받기 전이다.
await forget(); await load(); await until(FIRST); await click("#open-weekly-boss"); ok("캐릭터가 없어도 주간 보스에는 주간 보스의 안내", await until(isToolLocked("weekly-boss")) && await ev(`!document.querySelector("#weekly-boss .weekly-fetch").checkVisibility() && document.activeElement.id === "weekly-boss-title" && ![...document.styleSheets].some(x => x.href.includes("/character."))`), await behind()); await loaded(); await shot("locked-first-weekly-boss-1200");
await ev("void (window.old = true)"); await cdp("Page.reload"); ok("F5 도 그 안내", await until(`!window.old && ${isToolLocked("weekly-boss")}`));
await click(toolKey("weekly-boss")); let lockedNames = await lookedUp(async () => { await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen} && ${ALL}`); await settled(); }); ok("그 안내에서 키를 넣으면 주간 보스", lockedNames === "바로 list" && await ev(`${screen} === "weekly-boss" && !document.querySelector("#weekly-boss > .guide").checkVisibility() && document.querySelector("#weekly-boss .tool-body").checkVisibility()`), `${lockedNames} ${await behind()}`); await forget();
await click("#open-enhancement"); await until(isToolLocked("enhancement")); await click("#enter-key"); await keyDialog.submit(KEY); ok("위의 버튼으로 넣어도 보던 강화 통계가 열림", await until(`!${keyDialog.isOpen} && ${ALL} && ${screen} === "enhancement" && document.querySelector("#enhancement .tool-body").checkVisibility()`), await behind()); await settled();
await click("#open-listing"); await until(atListing); await forget(); await until(FIRST); await ev("history.back()"); ok("키를 지운 뒤 뒤로 가다 강화 통계에 닿으면 안내", await until(isToolLocked("enhancement")), await behind()); await click("#open-listing"); await ev("history.back()"); await forget();

// 키 없는 소식
const newsKey = `document.querySelector("#news-key").checkVisibility()`, NEWS_NAMES = "notice,notice-event,notice-update"; await until(FIRST);
lookupAge = 540; const nineAgo = () => ev(`(x => (x.getMonth() + 1) + "월 " + x.getDate() + "일 " + [x.getHours(), x.getMinutes()].map(n => String(n).padStart(2, "0")).join(":") + " 조회")(new Date(Date.now() - 540000))`), timesBefore = await nineAgo();
let newsNames = await lookedUp(news.open); lookupAge = 0; ok("키 없이 소식은 우리 서버로 세 건", newsNames === NEWS_NAMES && await news.cards() === "6|10|4" && await news.notice() === "", `${newsNames} ${await news.cards()}`); ok("서버가 저장해 둔 소식은 서버가 받은 때를 적음", [timesBefore, await nineAgo()].includes(await text("#news-time")), await text("#news-time")); await loaded(); await shot("lookup-news-1200");
newsNames = await lookedUp(async () => { await click("#open-listing"); await news.open(); await news.refresh(); }); ok("바로 다시 열거나 새로고침해도 부르지 않음", newsNames === "" && await news.notice() === "받은 지 10분이 안 돼 다시 부르지 않았습니다." && !await ev(newsKey), `${newsNames} ${await news.notice()}`);
await later(11); lookupRefusal = [429, "SHARED_LIMIT", "키 없이 보는 사람들이 함께 쓰는 한 시간 몫을 다 썼습니다. 한 시간 안에 다시 풀립니다. 바로 보려면 내 API 키를 넣어 주세요."]; await news.refresh(); ok("소식이 한도에 걸리면 까닭 옆에 키를 넣는 버튼", (await news.notice()).startsWith("키 없이 보는 사람들이") && await ev(newsKey) && await news.cards() === "6|10|4", await news.notice());
for (const [w, h] of [[1200, 800], [360, 740], [320, 640]]) { await size(w, h); ok(`소식의 한도 알림 ${w}`, await noScroll() && (w > 700 || await smallTargets("#news-box") === ""), await smallTargets("#news-box")); await shot(`lookup-news-limit-${w}`); } await size(1200, 800);
await click("#news-key"); ok("그 버튼도 키 창", await ev(keyDialog.isOpen)); await keyDialog.close(); lookupRefusal = [502, "LOOKUP_FAILED", "넥슨에서 받지 못했습니다."]; await news.refresh(); ok("키를 넣으라는 글이 아니면 소식에도 버튼이 없음", await news.notice() === "넥슨에서 받지 못했습니다." && !await ev(newsKey), await news.notice());
lookupRefusal = [429, "SHARED_LIMIT", "함께 쓰는 몫을 다 썼습니다."]; await news.refresh(); await click("#enter-key"); newsNames = await lookedUp(async () => { await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen} && ${ALL}`); await news.done(); }); lookupRefusal = undefined; ok("한도에 걸린 소식을 보다 위의 버튼으로 키를 넣으면 내 키로 받음", newsNames === "바로 list,바로 notice,바로 notice-event,바로 notice-update" && await ev(`${screen} === "news"`) && await news.notice() === "" && !await ev(newsKey), `${newsNames} ${await news.notice()}`); await forget();

// 만료를 먼저 연다.
await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); lockedNames = await lookedUp(async () => { await click("#tab-expiration"); await settled(); }); ok("장비보다 만료를 먼저 열면 세 건", lockedNames === "cashitem-equipment,item-equipment,pet-equipment" && await ev(at("expiration", "시험1")), lockedNames);

// 안내만 보이는 탭에서 키를 넣다 만다.
const lockedAt = page => `${screen} === "character" && ${PAGE_LOCKED} && document.querySelector("#tab-${page}").ariaSelected === "true"`; await click("#tab-skills"); await until(lockedAt("skills"));
await click(PAGE_KEY); nexon.mode = "OPENAPI00005"; await keyDialog.submit(KEY); await until(`document.querySelector("#dialog-key-error").textContent !== ""`); nexon.mode = "ok"; await keyDialog.close(); ok("넣은 키가 거절된 뒤 닫으면 안내 그대로", await ev(`${lockedAt("skills")} && ${REFRESH_OFF} && document.activeElement === document.querySelector("${PAGE_KEY}")`), await behind());
nexon.answers = { stat: { wait: 700 }, basic: { wait: 700 }, list: { wait: 1000 } }; await click("#tab-overview"); await later(11); await click("#refresh"); await click("#tab-skills"); await click(PAGE_KEY); await keyDialog.submit(KEY); await sleep(150); await keyDialog.close(); await sleep(1500); nexon.answers = {}; ok("확인하는 중에 닫으면 받던 것이 끝나도 안내 그대로", await ev(`${lockedAt("skills")} && ${REFRESH_OFF} && sessionStorage["api-key"] === undefined && localStorage["api-key"] === undefined`), await behind());
for (const selector of ["#enter-key", PAGE_KEY]) { await click("#tab-skills"); await until(lockedAt("skills")); nexon.failing = "list"; await click(selector); await keyDialog.submit(KEY); ok(`목록을 받지 못해도 안내는 사라지고 새로고침이 눌림 ${selector === PAGE_KEY ? "안내의 버튼" : "위의 버튼"}`, await until(`!${keyDialog.isOpen} && !${PAGE_LOCKED} && !(${REFRESH_OFF})`), await behind()); nexon.failing = undefined; await settled(); await forget(); await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); }
// 키를 지운 뒤 뒤로 가기로 온 지난 하루.
await ev(`history.replaceState({ ...history.state, day: "2026-12-29" }, ""); void (window.old = true)`); const dayBefore = lookups.length; await cdp("Page.reload"); ok("지난 하루의 자리는 최신 값으로 엶", await until(`!window.old && ${at("overview", "시험1")} && document.querySelector("#day-bar").hidden && history.state.day === undefined`) && (await settled(), !lookups.slice(dayBefore).some(({ path }) => path.includes("date="))), await behind());
await click("#switcher"); await addCharacter("시험2"); await until(at("overview", "시험2")); await settled(); await click("#switcher"); await click(".shown .card:nth-last-child(2) .hide"); ok("맨 끝 캐릭터를 숨기면 초점은 모두 보기 카드가 아니라 앞의 카드에", await ev(`document.activeElement === document.querySelector(".shown .card .hide")`), await ev("document.activeElement.className")); await forget();

// 닉네임을 넣는 동안 코드를 받아 두고, 찾은 뒤에는 기본 정보와 스탯, 목록과 개요를 저마다 함께 받는다.
const NAME_INPUT = `document.querySelector("#lookup-form input")`, filesSince = from => ours.slice(from).map(({ url }) => new URL(url).pathname.split("/").pop()).filter(name => /\.js$|^character\./.test(name)), fragmentsSince = (from, name) => ours.slice(from).filter(({ url }) => url.endsWith(`/fragments/${name}`)).length;
const typeName = name => ev(`(() => { const input = ${NAME_INPUT}; input.value = ${JSON.stringify(name)}; input.dispatchEvent(new Event("input", { bubbles: true })); })()`);
/** 네트워크에서 다 온 것만 센다. 받아 둔 것을 읽은 것은 transferSize 가 0 이다. */
const receivedFiles = () => ev(`performance.getEntriesByType("resource").filter(x => x.responseEnd && x.transferSize > 0 && x.responseStatus === 200 && /[.]js([?]|$)|[/]character[.]/.test(x.name)).length`);
// 창 없는 Chrome 은 창에 초점이 없어, 정해 주지 않으면 초점이 갔다는 것을 알리지 않는다.
await cdp("Emulation.setFocusEmulationEnabled", { enabled: true }); await click("#open-dummy-damage"); await settled(); await cdp("Network.clearBrowserCache"); await ev("void (window.old = true)"); let sentBefore = ours.length; await cdp("Page.reload");
const isFocusedByItself = await until(`!window.old && ${FIRST} && document.activeElement === ${NAME_INPUT}`); await sleep(300); const filesAtFirst = await receivedFiles();
ok("열면서 저절로 초점이 간 닉네임 칸에서는 받지 않음", isFocusedByItself && !filesSince(sentBefore).some(name => /^(character|library|looks)\./.test(name)), filesSince(sentBefore).join());
sentBefore = ours.length; await typeName("시"); for (let n = 0; n < 100 && await receivedFiles() < filesAtFirst + 16; n++) await sleep(50); await typeName("시험2"); const filesAhead = await receivedFiles();
ok("글자를 넣으면 캐릭터의 모듈과 모양을 한 번씩 받음", filesAhead === filesAtFirst + 17 && filesSince(sentBefore).length === 17 && new Set(filesSince(sentBefore)).size === 17, filesSince(sentBefore).join());
sentBefore = ours.length; const typedNames = await lookedUp(async () => { await lookUp("시험2"); await until(at("overview", "시험2")); await settled(); }); const filesLater = await receivedFiles(); ok("찾기를 누른 뒤에는 모듈을 받지 않음", filesLater === filesAhead, `${filesAhead} ${filesLater}`); ok("찾아서 개요까지 넥슨 세 건, 조각 두 건", typedNames === "basic,id,stat" && fragmentsSince(sentBefore, "characters") === 1 && fragmentsSince(sentBefore, "overview") === 1, typedNames); await forget();
await cdp("Network.clearBrowserCache"); await load(); sentBefore = ours.length; await ev(`${NAME_INPUT}.focus()`); await sleep(300); ok("칸에 초점이 가도 받음", filesSince(sentBefore).length === 17, filesSince(sentBefore).join()); await cdp("Emulation.setFocusEmulationEnabled", { enabled: false });
for (const files of [["character-loader.js"], ["character.js", "tabs.js", "character.*.css"]]) {
    await cdp("Network.clearBrowserCache"); await load(); answering = ["Fetch.failRequest", { errorReason: "ConnectionFailed" }]; answered.length = 0; await cdp("Fetch.enable", { patterns: [LOOKUPS, ...files.map(file => ({ urlPattern: `*/${file}*` }))] }); await typeName("시험2"); for (let n = 0; n < 100 && answered.length < files.length; n++) await sleep(20); await sleep(300); const failed = answered.length; answering = undefined; await cdp("Fetch.enable", { patterns: [LOOKUPS] });
    await lookUp("시험2"); ok(`미리 받지 못한 ${files[0]} 은 찾을 때 다시 받음`, failed === files.length && await until(at("overview", "시험2")), `${failed} ${await text(lookupError)}`); await settled(); await forget();
}
// 받지 못한 주소를 기억하는 브라우저 대신, Chrome 도 기억하는 문법이 틀린 모듈로 본다.
await cdp("Network.clearBrowserCache"); await load(); answering = ["Fetch.fulfillRequest", { responseCode: 200, responseHeaders: [{ name: "Content-Type", value: "text/javascript" }], body: Buffer.from("(").toString("base64") }]; answered.length = 0; await cdp("Fetch.enable", { patterns: [LOOKUPS, { urlPattern: "*/character-loader.js*" }] }); await typeName("시험2"); for (let n = 0; n < 100 && answered.length === 0; n++) await sleep(20); await sleep(300); const brokenLoaders = answered.length; answering = undefined; await cdp("Fetch.enable", { patterns: [LOOKUPS] });
await lookUp("시험2"); ok("실패한 주소를 기억하는 브라우저에서도 찾을 때 다시 받음", brokenLoaders === 1 && await until(at("overview", "시험2")), `${brokenLoaders} ${await text(lookupError)}`); await settled(); await forget();

const submitName = (name, form = "#lookup-form") => ev(`(() => { const form = document.querySelector("${form}"); form.elements[0].value = ${JSON.stringify(name)}; form.requestSubmit(); })()`);
const hasAsked = async (from, name) => { for (let n = 0; n < 100 && !lookups.slice(from).some(({ path }) => path.startsWith(`character/${name}`)); n++) await sleep(20); return lookups.slice(from).some(({ path }) => path.startsWith(`character/${name}`)); };
/** 목록의 조각이 가지 못하게 붙잡고 찾는다. */
const findHeld = async (name, form) => { held.length = 0; await cdp("Fetch.enable", { patterns: [LOOKUPS, { urlPattern: "*/fragments/characters" }] }); await submitName(name, form); for (let n = 0; n < 100 && held.length === 0; n++) await sleep(20); await sleep(200); return held.length === 1; };
/** release 처럼 Fetch.disable 을 거치면 그사이 넥슨에 부른 것이 우리 서버로 새어 실패한다. */
const letGo = async () => { for (const requestId of held.splice(0)) await cdp("Fetch.continueRequest", { requestId }); await cdp("Fetch.enable", { patterns: [LOOKUPS] }); };
/** 저장한 것과 고르기에 놓인 것이 그 이름들인가. */
const isListed = (...names) => until(`(([saved, placed]) => saved === placed && saved === ${JSON.stringify(names.sort().join())})([JSON.parse(localStorage.added ?? "[]").map(x => x.character_name), [...document.querySelectorAll("#picker .card")].map(x => x.dataset.name)].map(x => x.sort().join()))`, 3000);
const openCard = name => lookedUp(async () => { if (!await ev(`${screen} === "picker"`)) await click("#switcher"); await click(`#picker .card[data-name="${name}"] .pick`); await until(at("overview", name)); await settled(); });
const lookupsBefore = lookups.length; nexon.answers = { basic: { wait: 1000 } }; await submitName("시험1"); const isStatAsked = await hasAsked(lookupsBefore, "stat"); ok("스탯은 기본 정보의 답을 기다리지 않고 나감", isStatAsked && await ev(`${FIRST} && localStorage.added === undefined`)); await until(at("overview", "시험1")); nexon.answers = {}; await settled(); await forget();
sentBefore = ours.length; let isListHeld = await findHeld("시험1"); for (let n = 0; n < 100 && !fragmentsSince(sentBefore, "overview"); n++) await sleep(20); ok("목록의 조각이 늦어도 개요는 그동안 그림", isListHeld && fragmentsSince(sentBefore, "overview") === 1 && await ev(FIRST)); await letGo(); ok("목록이 놓이면 그려 둔 개요가 열림", await until(at("overview", "시험1")) && await isListed("시험1")); await settled(); ok("개요를 두 번 그리지 않음", fragmentsSince(sentBefore, "overview") === 1, fragmentsSince(sentBefore, "overview")); await forget();

// 목록을 그리는 동안 다른 일을 한다.
isListHeld = await findHeld("시험1"); await click("#open-listing"); await letGo(); const isAway = await until(atListing); ok("다른 화면으로 갔으면 목록에만 더함", isListHeld && isAway && await isListed("시험1") && (await sleep(200), await ev(atListing)), `${isListHeld} ${isAway} ${await behind()}`); await sleep(200); let laterNames = await openCard("시험1"); ok("나중에 열면 찾으면서 받은 것을 씀", laterNames === "", laterNames);
await click("#switcher"); isListHeld = await findHeld("시험2", ".add-character"); await click('#picker .card[data-name="시험1"] .pick'); await letGo(); ok("다른 캐릭터를 골랐으면 그 캐릭터가 남음", isListHeld && await isListed("시험1", "시험2") && await until(at("overview", "시험1")) && await text("#switcher strong") === "시험1"); laterNames = await openCard("시험2"); ok("그때 찾은 것도 이어 씀", laterNames === "", laterNames);
await click("#switcher"); const addedCalls = await lookedUp(async () => { for (const name of ["시험5", "시험6"]) { if (!await ev(`${screen} === "picker"`)) await click("#switcher"); await addCharacter(name); } await until(at("overview", "시험6")); await settled(); }); ok("연달아 더해도 한 명에 세 건씩이고 나중 것이 열림", ["basic,basic,id,id,stat,stat"].includes(addedCalls) && await ev(at("overview", "시험6")) && await isListed("시험1", "시험2", "시험5", "시험6"), addedCalls); laterNames = await openCard("시험5"); ok("앞의 것도 다시 부르지 않음", laterNames === "", laterNames); await forget();
isListHeld = await findHeld("시험1"); await ev("void (window.old = true)"); await cdp("Page.reload"); await cdp("Fetch.enable", { patterns: [LOOKUPS] }); ok("그리는 중에 새로고침하면 목록에 놓여 있음", isListHeld && await until("!window.old") && await isListed("시험1") && await until(`${screen} === "picker"`), await behind()); await forget();
isListHeld = await findHeld("시험1"); await forget(); await letGo(); await sleep(300); ok("그리는 중에 지우면 남지 않음", isListHeld && await ev(`${FIRST} && localStorage.added === undefined && !document.querySelector("#picker .card") && document.querySelector("#lookup-form button").textContent === "보기"`), await behind());
isListHeld = await findHeld("시험1"); await click("#open-key"); await keyDialog.submit(KEY); await sleep(300); await letGo(); ok("그리는 중에 키를 넣으면 계정의 캐릭터가 놓임", isListHeld && await until(`!${keyDialog.isOpen} && ${ALL}`) && await until(`document.querySelectorAll('#picker .card[data-name="시험1"]').length === 1`), await behind()); await settled(); await forget();

// 하나를 받지 못한다. 스탯이 아직 차례를 기다리던 것이면 부르지 않고 그만둔다.
nexon.answers = { stat: { status: 500, body: "<html>" } }; const withoutStat = await lookedUp(async () => { await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); }); ok("스탯을 받지 못해도 개요를 그리고 알리며 다시 부르지 않음", withoutStat === "basic,id,stat" && await ev(at("overview", "시험1")) && (await notice()).includes("HTTP 500") && await isListed("시험1"), `${withoutStat} ${await notice()}`); await forget();
isListHeld = await findHeld("시험1"); await click("#open-listing"); await letGo(); await isListed("시험1"); await sleep(200); nexon.answers = {}; laterNames = await openCard("시험1"); ok("열지 않은 캐릭터의 스탯을 받지 못했으면 열 때 다시 부름", isListHeld && laterNames === "stat" && await notice() === "", `${laterNames} ${await notice()}`); await forget();
nexon.refused["SECRET-OCID-1"] = "OPENAPI00004"; const withoutBasic = await lookedUp(() => lookUp("시험1")); ok("기본 정보를 받지 못하면 더하지 않고 알림", ["basic,id", "basic,id,stat"].includes(withoutBasic) && await ev(`${FIRST} && localStorage.added === undefined`) && await text(lookupError) === "캐릭터를 찾지 못했습니다.", `${withoutBasic} ${await text(lookupError)}`); delete nexon.refused["SECRET-OCID-1"];
laterNames = await lookedUp(async () => { await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); }); ok("다시 찾아도 스탯은 한 번만 부름", `${withoutBasic},${laterNames}`.split(",").sort().join() === "basic,basic,id,id,stat", `${withoutBasic} / ${laterNames}`); await forget();
answering = ["Fetch.fulfillRequest", { responseCode: 500 }]; await cdp("Fetch.enable", { patterns: [LOOKUPS, { urlPattern: "*/fragments/characters" }] }); const withoutList = await lookedUp(() => lookUp("시험1")); ok("목록을 그리지 못하면 열지 않고 알림", await ev(FIRST) && (await text(lookupError)).startsWith("화면을 그리지 못했습니다"), await text(lookupError)); answering = undefined; await cdp("Fetch.enable", { patterns: [LOOKUPS] });
laterNames = await lookedUp(async () => { await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); }); ok("그 뒤에 다시 찾으면 열리고 목록과 맞음", `${withoutList},${laterNames}`.split(",").sort().join() === "basic,basic,id,id,stat" && await isListed("시험1"), `${withoutList} / ${laterNames}`); await forget();
answering = ["Fetch.fulfillRequest", { responseCode: 500 }]; await cdp("Fetch.enable", { patterns: [LOOKUPS, { urlPattern: "*/fragments/overview" }] }); await lookUp("시험1"); ok("개요만 그리지 못하면 캐릭터 화면에서 알림", await until(`${screen} === "character" && !document.querySelector("#notice").hidden`) && (await notice()).startsWith("화면을 그리지 못했습니다") && await isListed("시험1"), await notice()); answering = undefined; await cdp("Fetch.enable", { patterns: [LOOKUPS] }); laterNames = await lookedUp(async () => { await click("#tab-overview"); await until(at("overview", "시험1")); await settled(); }); ok("다시 열면 부르지 않고 그림", laterNames === "" && await ev(at("overview", "시험1")), laterNames); await forget();

// 내 키로 고르기에서 더할 때도 같다.
nexon.list = characters.slice(0, 3); await click("#open-key"); await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen} && ${screen} === "picker" && document.querySelectorAll("#picker .card").length === 3`); nexon.answers = { basic: { wait: 1000 } }; const ownCalls = nexon.calls.length;
const ownNames = await lookedUp(async () => { await submitName("시험30", ".add-character"); await until(at("overview", "시험30")); await settled(); }), [ownBasic, ownStat] = ["basic", "stat"].map(name => nexon.calls.slice(ownCalls).find(call => call.name === name)?.at); nexon.answers = {};
ok("내 키로 더하면 장비까지 네 건이고 스탯은 기본 정보와 함께 나감", ownNames === "바로 basic,바로 id,바로 item-equipment,바로 stat" && ownStat - ownBasic < 500, `${ownNames} ${ownStat - ownBasic}`);
await click("#tab-scheduler"); await until(at("scheduler", "시험30")); await settled(); await click("#switcher"); sentBefore = ours.length; let isScheduleAhead; const fromSchedule = await lookedUp(async () => { isListHeld = await findHeld("시험5", ".add-character"); for (let n = 0; n < 100 && !fragmentsSince(sentBefore, "scheduler"); n++) await sleep(20); isScheduleAhead = fragmentsSince(sentBefore, "scheduler") === 1 && await ev(`${screen} === "picker"`); await letGo(); await until(at("scheduler", "시험5")); await settled(); });
ok("일정을 보다 더하면 목록을 기다리는 동안 일정을 그림", isListHeld && isScheduleAhead); ok("그려 둔 일정이 열리고, 다시 그리거나 개요를 헛되이 그리지 않음", fromSchedule === "바로 basic,바로 id,바로 stat" && await ev(at("scheduler", "시험5")) && fragmentsSince(sentBefore, "scheduler") === 1 && fragmentsSince(sentBefore, "overview") === 0, `${fromSchedule} ${fragmentsSince(sentBefore, "scheduler")} ${fragmentsSince(sentBefore, "overview")}`); nexon.list = characters; await forget();

// 저장한 것 지우기
await lookUp("시험3"); await lookUp("시험5"); await until(at("overview", "시험5")); await settled(); await click("#switcher"); await click(".shown .card [data-action=favorite]"); await click("#open-settings"); await click("#forget-key"); ok("무엇을 지우는지 물음", (await text("#forget-question")).startsWith("이 브라우저에 저장한 것을 모두 지울까요?") && await text("#remove-key") === "모두 지우기"); await shot("lookup-forget-1200");
await click("#remove-key"); await sleep(300); ok("모두 지우고 첫 화면", await ev(`${FIRST} && Object.keys(localStorage).join() === "" && Object.keys(sessionStorage).join() === ""`), await ev(`JSON.stringify([Object.keys(localStorage), Object.keys(sessionStorage)])`));
await lookUp("시험5"); await until(at("overview", "시험5")); await settled(); await ev(`new BroadcastChannel("removed-keys").postMessage(undefined)`); ok("다른 창에서 지우면 따라 지움", await until(`${FIRST} && document.querySelector("${lookupError}").textContent === "다른 창에서 저장한 것을 지웠습니다." && localStorage.added === undefined`));
await click("#open-key"); const openedBeforeRemoval = await ev(keyDialog.isOpen); await ev(`new BroadcastChannel("removed-keys").postMessage(undefined)`); ok("키 창을 띄운 채 다른 창에서 지우면 창을 닫고 까닭을 알림", openedBeforeRemoval && await until(`${FIRST} && !${keyDialog.isOpen} && document.querySelector("${lookupError}").textContent === "다른 창에서 저장한 것을 지웠습니다." && document.activeElement === document.querySelector("#lookup-form input")`));
await lookUp("시험5"); await until(at("overview", "시험5")); await settled(); await ev("history.back()"); ok("뒤로 가면 고르기", await until(`${screen} === "picker"`)); await click('.shown .card [data-action=hide]'); ok("마지막 하나를 빼면 닉네임 칸", await until(`${FIRST} && document.activeElement === document.querySelector("#lookup-form input")`));
// 비교에서 키 없이 상대를 찾는다.
await lookUp("시험5"); await until(at("overview", "시험5")); await settled(); ok("키 없는 점검에는 나머지 받기가 없음", await ev(`!document.querySelector("#fetch-rest").checkVisibility()`) && (await text("#panel-overview .diagnostics")).includes("아직 받지 않은 자료")); await click("#open-compare"); ok("캐릭터가 하나면 상대의 닉네임을 넣으라고 함", await until(`document.querySelector("#compare [data-part=status]").textContent !== ""`) && await comparing.status() === "캐릭터가 둘 있어야 합니다. 상대의 닉네임을 넣어 주세요.", await comparing.status());
lookupRefusal = [429, "VISITOR_LIMIT", "하루 몫을 다 썼습니다."]; await comparing.find("시험6"); lookupRefusal = undefined; ok("서버의 찾기 제한을 그대로 알림", (await comparing.finder()).endsWith("|하루 몫을 다 썼습니다."), await comparing.finder());
laterNames = await lookedUp(() => comparing.find("시험6")); ok("키 없이도 찾아 오른쪽에 둠", laterNames === "basic,id" && await comparing.picked() === "시험5,시험6" && await comparing.button() === "비교하기 · 호출 5건", `${laterNames} ${await comparing.picked()} ${await comparing.button()}`); await click("#compare form > button"); ok("키 없이 견줌", await until(comparing.isDrawn), await comparing.status()); await shot("lookup-compare-1200"); await forget();
const blockedLookup = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `for (const name of ["localStorage", "sessionStorage"]) Object.defineProperty(window, name, { get() { throw new DOMException("막힘", "SecurityError"); } });` });
await load(); await lookUp("시험6"); ok("저장소가 막혀도 키 없이 봄", await until(at("overview", "시험6"))); await settled(); await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier: blockedLookup.identifier });

ok("키 없이 부른 것에 키의 헤더도 막힌 경로도 없음", lookups.length > 0 && lookups.every(({ path, headers }) => !Object.keys(headers).some(name => name.toLowerCase() === "x-nxopen-api-key") && /^((id\?character_name=|character\/(basic|stat|item-equipment|symbol-equipment|hexamatrix|hexamatrix-stat|pet-equipment|cashitem-equipment|hyper-stat|ability|set-effect)\?ocid=sealed\.e2e0\.)[^&]*|notice(-event|-update)?)$/.test(path)), [...new Set(lookups.map(({ path }) => path.replace(/\?.*/, "")))].join());
ok("봉한 ocid 를 넥슨에 보내지 않고, 방문자의 키로 받은 ocid 를 우리 서버에 보내지 않음", !sentOcids.some(ocid => ocid.startsWith(SEALED)) && sentOcids.length > 0 && !JSON.stringify(ours).includes("SECRET"));
ok("키 없이 보는 동안 오류·CSP 위반 없음", problems.length === 0, [...new Set(problems)].slice(0, 6).join("\n"));
await cdp("Fetch.disable"); await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier: lookupScript.identifier });

console.log(failures ? `${checks}건 가운데 ${failures}건 실패` : `${checks}건 모두 통과`);
process.exit(failures ? 1 : 0);
