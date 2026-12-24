// 창 없는 Chrome 으로 웹을 처음부터 끝까지 써 본다. 넥슨 Open API 는 이 파일의 가짜 서버로 돌린다.
// 쓰는 법: node e2e.mjs [웹 주소] [스크린샷을 남길 폴더]
import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import fs from "node:fs";
import https from "node:https";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { crc32, deflateSync } from "node:zlib";

const BASE = new URL(process.argv[2] ?? "http://localhost:5000").origin;
const CHROME = process.env.CHROME ?? "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
const FIXTURES = new URL("../../windows/MapleDock.Tests/Fixtures/", import.meta.url);
const KEY = "fake-key-for-e2e";
const TEMP = fs.mkdtempSync(join(tmpdir(), "maple-dock-e2e-"));
const PROFILE = join(TEMP, "chrome");
const SHOTS = process.argv[3] ?? join(TEMP, "shots");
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
fs.mkdirSync(SHOTS, { recursive: true });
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
// 넥슨이 그림을 만들지 못했을 때 200 으로 주는 것.
const NO_IMAGE = png(256, 256, [[0, 0, 256, 256, 0xccccccff]]);
const LOOK = png(300, 300, [[109, 169, 118, 173, 0xb4b4c8ff], [118, 164, 127, 169, 0xb4b4c8ff], [127, 159, 137, 164, 0xb4b4c8ff], [130, 116, 170, 131, 0x5a3c78ff], [134, 131, 166, 151, 0xecbe96ff], [140, 138, 146, 144, 0x1e1e32ff], [154, 138, 160, 144, 0x1e1e32ff], [136, 151, 164, 185, 0xc84650ff], [138, 185, 147, 200, 0x3c3c5aff], [153, 185, 162, 200, 0x3c3c5aff]]);

const JOBS = ["나이트로드", "비숍", "히어로", "메르세데스", "은월", "제논", "아크메이지(불,독)", "레테", "호영", "엔젤릭버스터", "팔라딘"];
const HTML_NAME = "<b>굵게</b><img src=x onerror=alert(1)>", LONG_NAME = "아주길고긴이름을가진시험용캐릭터입니다";
const characters = Array.from({ length: 45 }, (_, i) => ({
    ocid: `SECRET-OCID-${i}`,
    character_name: i === 3 ? LONG_NAME : i === 4 ? HTML_NAME : `시험${i}`,
    world_name: i < 25 ? "스카니아" : i < 37 ? "루나" : i < 42 ? "크로아" : "엘리시움",
    character_class: i === 5 ? "모르는직업" : i === 44 ? "키네시스" : JOBS[i % JOBS.length],
    character_level: 290 - i * 2,
}));

/** 0~2번은 시험 자료 그대로, 3번은 한계에 가까운 장비, 4번은 적용 중인 프리셋을 모르는 응답. */
function gearOf(index) {
    const body = JSON.parse(fixture("item-equipment").replaceAll("https://example.com/icon", "https://open.api.nexon.com/static/maplestory/item/icon/A"));
    if (index === 4) return { preset_no: null };
    if (index !== 3) return body;
    const all = value => Object.fromEntries(["str", "dex", "int", "luk", "all_stat", "max_hp", "max_mp", "max_hp_rate", "max_mp_rate", "attack_power", "magic_power", "armor", "speed", "jump", "boss_damage", "ignore_monster_armor", "damage"].map(name => [name, String(/rate|all_stat|damage|ignore/.test(name) ? 100 : value)]));
    const one = body.item_equipment_preset_1, weapon = one.find(item => item.item_equipment_slot === "무기");
    Object.assign(weapon, { item_name: LONG_NAME, starforce: "30", date_expire: "expired", item_total_option: all(9999), item_base_option: all(5000), item_add_option: all(1175), item_etc_option: all(1105), item_starforce_option: all(1255),
        soul_name: "아주 긴 이름을 가진 위대한 시험용 소울 적용", soul_option: "공격 시 100% 확률로 시험용 스킬 발동, 보스 몬스터 공격 시 데미지 +7%" });
    one.find(item => item.item_equipment_slot === "모자").item_name = HTML_NAME;
    const two = structuredClone(one).filter(item => item.item_equipment_slot !== "망토"), hat = two.find(item => item.item_equipment_slot === "모자");
    hat.item_add_option.str = "77"; hat.item_total_option.str = "77";
    two.find(item => item.item_equipment_slot === "장갑").starforce = "22";
    two.push({ ...structuredClone(weapon), item_equipment_slot: "새로 생긴 자리", item_name: "모르는 자리의 장비" });
    return { ...body, item_equipment_preset_2: two, item_equipment_preset_3: structuredClone(one) };
}

/** 가짜 넥슨의 상태. */
const nexon = { mode: "ok", failing: undefined, calls: [], delays: {}, cors: true, list: characters, looks: [], noImage: undefined };
const [keyFile, certFile] = ["key.pem", "cert.pem"].map(name => join(TEMP, name));
execFileSync("openssl", ["req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1", "-subj", "/CN=open.api.nexon.com", "-keyout", keyFile, "-out", certFile], { stdio: "pipe" });
const server = https.createServer({ key: fs.readFileSync(keyFile), cert: fs.readFileSync(certFile) }, (request, response) => {
    const url = new URL(request.url, "https://x");
    if (HOMEPAGES.includes(request.headers.host)) return response.writeHead(200, { "content-type": "image/png" }).end(ITEM);
    const cors = { "access-control-allow-origin": "*", "access-control-allow-headers": "x-nxopen-api-key" };
    if (request.method === "OPTIONS") return response.writeHead(204, cors).end();
    if (url.pathname.startsWith("/static/maplestory/item")) return response.writeHead(200, { "content-type": "image/png" }).end(ITEM);
    if (url.pathname.startsWith("/static/")) {
        const index = Number(url.pathname.split("/").pop());
        nexon.looks.push(index);
        return response.writeHead(200, { "content-type": "image/png", ...(nexon.cors ? cors : {}) }).end(index === nexon.noImage ? NO_IMAGE : LOOK);
    }
    if (!url.pathname.startsWith("/maplestory/v1/")) return response.writeHead(404).end();
    const ocid = url.searchParams.get("ocid"), path = url.pathname.slice("/maplestory/v1/".length);
    nexon.calls.push({ at: Date.now(), path, ocid, key: request.headers["x-nxopen-api-key"] });
    if (nexon.mode === "cut") return request.socket.destroy();
    const send = (status, body) => setTimeout(() => response.writeHead(status, { ...cors, "content-type": "application/json" }).end(body), nexon.delays[ocid ?? path] ?? 0);
    if (nexon.mode === "500" || path.endsWith(`/${nexon.failing}`)) return send(500, "<html>");
    if (nexon.mode !== "ok") return send(400, JSON.stringify({ error: { name: nexon.mode, message: "m" } }));
    if (path === "character/list") return send(200, JSON.stringify({ account_list: [{ account_id: "SECRET-ACCOUNT", character_list: nexon.list }] }));
    const chosen = characters.find(character => character.ocid === ocid);
    const body = JSON.parse(fixture(path.split("/").pop()));
    if (path.endsWith("basic")) Object.assign(body, chosen, { ocid: undefined, character_image: `https://open.api.nexon.com/static/maplestory/character/look/${ocid.split("-").pop()}` });
    if (path.endsWith("item-equipment")) Object.assign(body, gearOf(Number(ocid.split("-").pop())));
    send(200, JSON.stringify(body));
}).listen(0, "127.0.0.1");
await once(server, "listening");

chrome = spawn(CHROME, [
    "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${PROFILE}`, "--no-first-run", "--disable-component-update",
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
socket.onmessage = ({ data }) => {
    const { id: answered, result, error, method, params } = JSON.parse(data);
    if (answered) return waiting.get(answered)(result ?? error);
    if (method === "Network.requestWillBeSent" && params.request.url.startsWith(BASE)) { ours.push(params.request); urls.set(params.requestId, params.request.url); }
    if (method === "Network.loadingFinished" && urls.has(params.requestId)) transferred += params.encodedDataLength;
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
    return false;
};
const ok = (name, passed, detail = "") => { checks++; if (passed !== true) failures++; console.log(`${passed === true ? "ok  " : "FAIL"} ${name}${passed === true ? "" : ` ${detail || JSON.stringify(passed)}`}`); };
const size = async (width, height) => { await cdp("Emulation.setDeviceMetricsOverride", { width, height, deviceScaleFactor: 1, mobile: width < 700 }); await sleep(150); };
const shot = async (name, full = false) => fs.writeFileSync(join(SHOTS, `${name}.png`), Buffer.from((await cdp("Page.captureScreenshot", { captureBeyondViewport: full })).data, "base64"));
const load = async () => { await cdp("Page.navigate", { url: `${BASE}/` }); await until("document.readyState === 'complete' && document.fonts.size === 1"); };
const press = async (key, code = key, keyCode = 0, text) => { await cdp("Input.dispatchKeyEvent", { type: "keyDown", key, code, windowsVirtualKeyCode: keyCode, text }); await cdp("Input.dispatchKeyEvent", { type: "keyUp", key, code, windowsVirtualKeyCode: keyCode }); };
const click = selector => ev(`document.querySelector(${JSON.stringify(selector)}).click()`);
const submit = key => ev(`(() => { const input = document.querySelector("#key"); input.value = ${JSON.stringify(key)}; input.dispatchEvent(new Event("input", { bubbles: true })); document.querySelector("#save-key").click(); })()`);
const text = selector => ev(`document.querySelector(${JSON.stringify(selector)})?.textContent.trim()`);
const screen = "document.body.dataset.screen";
const noScroll = () => ev("document.documentElement.scrollWidth <= innerWidth && [...document.querySelectorAll('.scroll, #worlds, main')].every(x => x.clientWidth === 0 || x.scrollWidth <= x.clientWidth)");
const card = index => `.card[data-character="${index}"]`;
const position = () => ev("document.querySelector('#picker .scroll').scrollTop + scrollY");
const isActive = index => ev(`document.querySelector('${card(index)}').getAttribute("aria-current") === "true" && document.querySelectorAll(".card[aria-current]").length === 1`);
const names = selector => ev(`[...document.querySelectorAll("${selector} > .card")].map(x => x.dataset.name).join("|")`);
const loaded = () => until("[...document.images].filter(x => x.checkVisibility() && x.getBoundingClientRect().top < innerHeight && x.getBoundingClientRect().bottom > 0).every(x => x.complete && x.naturalWidth) && document.fonts.status === 'loaded'", 10000);
const overlaps = () => ev(`(() => {
    const box = x => x.getBoundingClientRect(), hit = (a, b) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
    const banner = document.querySelector(".page:not([hidden]) .banner"), look = banner.querySelector(".look");
    if (!look || look.hidden) return true;
    const b = box(look), body = { left: b.left + 208, right: b.left + 340, top: b.top + 230, bottom: b.top + 400 };
    return ![...banner.querySelectorAll("h2, .affiliation-text, .power")].some(x => { const r = document.createRange(); r.selectNodeContents(x); return hit(r.getBoundingClientRect(), body); });
})()`);
const smallTargets = () => ev(`[...document.querySelectorAll("button, a.button, a, input")].filter(x => x.checkVisibility()).map(x => { const r = x.getBoundingClientRect(), a = getComputedStyle(x, "::after"); const extra = a.content !== "none" && a.top.startsWith("-") ? -2 * parseFloat(a.top) : 0; return [x.textContent.trim().slice(0, 12), Math.round(r.width + extra), Math.round(r.height + extra)]; }).filter(([, w, h]) => w < 32 || h < 32).map(String).join(" / ")`);

for (const domain of ["Page", "Network", "Runtime", "Log"]) await cdp(`${domain}.enable`);
// 17.4 전의 Safari 에는 AbortSignal.any 가 없다.
await cdp("Page.addScriptToEvaluateOnNewDocument", { source: "delete AbortSignal.any; window.shifts = 0; new PerformanceObserver(list => { for (const e of list.getEntries()) if (!e.hadRecentInput) window.shifts += e.value; }).observe({ type: 'layout-shift', buffered: true });" });

// 첫 화면
await size(1200, 800); await load(); await sleep(500);
const first = [...urls.values()].map(url => url.slice(BASE.length)); const fonts = first.filter(url => url.includes(".ttf"));
const fontBytes = await ev("performance.getEntriesByType('resource').filter(x => x.name.includes('.ttf')).reduce((n, x) => n + x.transferSize, 0)");
console.log(`     첫 화면 ${first.length}건, 서체 빼고 ${Math.round((transferred - fontBytes) / 102.4) / 10}KB, 서체 ${Math.round(fontBytes / 1024)}KB`);
ok("같은 파일을 두 번 받지 않음", new Set(first).size === first.length, first.join(" "));
ok("서체 한 번", fonts.length === 1, fonts.join());
ok("첫 화면은 키 입력", await ev(`${screen} === "key-setup" && document.querySelector("#save-key").disabled`));
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740]]) { await size(w, h); ok(`키 화면 ${w} 가로 스크롤 없음`, await noScroll()); await shot(`key-${w}`, w === 360); }
const small = await smallTargets(); ok("360 누르는 곳 32px", small === "", small);
await size(1200, 800);
await submit("키 키"); ok("형식 오류", (await text("#key-error")).startsWith("키 형식이 아닙니다"));
await submit(`  ${KEY}\n`);
ok("대표가 없으면 고르기", await until(`${screen} === "picker"`));
ok("앞뒤 공백을 뗀 키", nexon.calls[0].key === KEY);

// 고르기
const rows = () => ev(`[...document.querySelectorAll("#worlds li:not([hidden]) .row")].map(x => x.querySelector(".row-title").textContent + x.querySelector(".count").textContent + (x.hasAttribute("aria-current") ? "*" : "")).join(" ")`);
ok("월드 순서와 첫 월드", await rows() === "전체45* 스카니아25 루나12 크로아5 엘리시움3", await rows());
ok("아직 연 캐릭터가 없으면 첫 캐릭터", await text("#switcher strong") === "시험0" && await isActive(0));
ok("카드 45", await ev(`document.querySelectorAll(".shown .card").length === 45`));
ok("HTML 이름은 글자", await ev(`document.querySelector('${card(4)} strong').textContent === ${JSON.stringify(HTML_NAME)} && !document.querySelector("b")`));
ok("모르는 직업은 그림 없음", (await text(`${card(5)} span.job`)) === "그림 없음");
ok("그림을 안 불렀음", nexon.calls.length === 1);
await loaded(); await shot("picker-1200");
ok("그림은 보일 때 받음", await ev(`[...document.querySelectorAll(".card img[src]")].every(x => x.loading === "lazy")`));
await click('#worlds [data-world="루나"]');
ok("루나 12명", await text("#world-title") === "루나" && await text(".world-count") === "12명");
await click(`${card(30)} [data-action=main]`);
ok("대표가 맨 앞", (await names(".shown")).startsWith("시험30|시험25"));
await click(`${card(26)} [data-action=hide]`); await click(`${card(27)} [data-action=hide]`);
ok("숨기면 수가 줄고 줄이 생김", await text(".world-count") === "10명" && await text(".hidden-toggle") === "숨긴 캐릭터 2명 펼치기");
ok("숨긴 뒤 초점", await ev(`document.activeElement === document.querySelector('${card(28)} .hide')`));
ok("숨기기 버튼에 이름이 읽힘", await ev(`document.activeElement.ariaLabel`) === "시험28 숨기기");
await click(".hidden-toggle"); ok("펼치기", await text(".hidden-toggle") === "숨긴 캐릭터 2명 접기" && await names(".hidden-cards") === "시험26|시험27" && await ev(`document.querySelector(".hidden-cards").checkVisibility()`));
await loaded(); await shot("picker-hidden-1200");
await click(`${card(26)} [data-action=hide]`); ok("다시 보이기", await text(".world-count") === "11명");
ok("키보드로도 숨기기가 보임", await ev(`(() => { document.querySelector('${card(25)} .hide').focus(); return getComputedStyle(document.querySelector('${card(25)} .hide')).opacity === "1"; })()`));
const stored = await ev("JSON.stringify(localStorage)"); ok("저장에 ocid·키 없음", !stored.includes("SECRET") && !stored.includes(KEY) && /[0-9a-f]{64}/.test(stored));
ok("우리 서버 재호출 없음", ours.filter(request => request.method === "POST").length === 1);

// 캐릭터
nexon.calls.length = 0;
await click(`${card(30)} .pick`);
ok("받는 동안 안내", await ev(`!document.querySelector("#page-loading").hidden`));
ok("개요가 뜸", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30" && !document.querySelector("#panel-overview").hidden`));
ok("개요에 드는 호출만", nexon.calls.map(call => call.path.split("/").pop()).sort().join() === "basic,stat");
await loaded(); await sleep(200); await shot("overview-1200");
ok("내 캐릭터가 섬", await ev(`!document.querySelector("#panel-overview .look").hidden`)); ok("글자를 가리지 않음", await overlaps());
ok("조회 시각", /^\d+월 \d+일 \d\d:\d\d 조회$/.test(await text("#panel-overview p.fetched")));
ok("사이드바 캐릭터", await text("#switcher strong") === "시험30" && await text(".switcher-subtitle") === "루나 · Lv.230" && await ev(`!document.querySelector("#switcher .star").hidden`));
ok("고른 월드 표시 없음", !(await rows()).includes("*"));
await ev(`navigator.clipboard.writeText = async value => { window.copied = value; }`); await click("[data-summary]");
const before = await ev("window.copied"); ok("요약 복사", before.includes("시험30") && await text("[data-summary]") === "요약 복사됨");
ok("복사 글자 되돌아옴", await until(`document.querySelector("[data-summary]").textContent === "요약 복사"`, 2500));
await ev(`document.querySelector("#tab-overview").focus()`); await press("ArrowRight", "ArrowRight", 39);
ok("화살표로 탭 이동", await ev(`document.activeElement.id === "tab-equipment" && !document.querySelector("#panel-overview").hidden`));
await press("Enter", "Enter", 13, "\r");
ok("장비가 뜸", await until(`document.querySelectorAll("#panel-equipment .preset:not([hidden]) .slot").length === 25`));
ok("장비만 더 받음", nexon.calls.map(call => call.path.split("/").pop()).join().endsWith("item-equipment") && nexon.calls.length === 3);
await loaded(); await sleep(200); await shot("equipment-1200");
await click("#tab-overview"); await ev(`navigator.clipboard.writeText = async value => { window.copied = value; }`); await click("[data-summary]");
ok("장비를 받으면 요약이 자세해짐", await ev("window.copied") !== before && (await ev("window.copied")).includes("스타포스"), await ev("window.copied"));
await click("#tab-equipment"); ok("오가도 다시 부르지 않음", nexon.calls.length === 3);
ok("End·Home", await (async () => { await ev(`document.querySelector("#tab-equipment").focus()`); await press("Home", "Home", 36); return ev(`document.activeElement.id === "tab-overview"`); })());
await click("#refresh"); ok("새로고침 글자", await text("#refresh") === "불러오는 중");
ok("새로고침은 그 탭의 것", await until(`document.querySelector("#refresh").textContent.trim() === "새로고침"`) && nexon.calls.slice(3).map(call => call.path.split("/").pop()).sort().join() === "basic,item-equipment");
await click("#switcher"); ok("전환 버튼은 그 월드의 고르기", await text("#world-title") === "루나" && await ev(`document.querySelector('${card(30)}').getAttribute("aria-current") === "true" && !document.querySelector('${card(30)} .look').hidden`));
await loaded(); await shot("picker-active-1200");
const spot = await ev(`(() => { const r = document.querySelector('${card(25)}').getBoundingClientRect(); return { x: r.left + 60, y: r.top + 80 }; })()`);
await cdp("Input.dispatchMouseEvent", { type: "mouseMoved", ...spot }); await sleep(150); ok("마우스를 올리면 숨기기가 보임", await ev(`getComputedStyle(document.querySelector('${card(25)} .hide')).opacity === "1" && getComputedStyle(document.querySelector('${card(28)} .hide')).opacity === "0"`)); await shot("picker-hover-1200");
await click(`${card(30)} [data-action=main]`); await click(`${card(30)} [data-action=hide]`); ok("보던 캐릭터를 숨기면 첫 캐릭터로", await text("#switcher strong") === "시험0" && await ev(`!document.querySelector(".card[aria-current]")`));
await click(`${card(30)} [data-action=hide]`); await click(`${card(30)} [data-action=main]`); ok("다시 보이면 보던 캐릭터로", await text("#switcher strong") === "시험30" && await isActive(30));
await ev(`(() => { const other = window.open("/notices"), saved = JSON.parse(localStorage.choices); window.before = localStorage.choices; other.localStorage.setItem("choices", JSON.stringify({ ...saved, world: "크로아", hidden: [...saved.hidden, "0".repeat(64)] })); other.close(); })()`);
await sleep(200); await click('#worlds [data-world="루나"]'); ok("다른 탭에서 숨긴 것이 지워지지 않음", await ev(`localStorage.choices.includes("0".repeat(64))`) && await text("#world-title") === "루나"); await ev(`localStorage.setItem("choices", window.before)`);
const called = nexon.calls.length; await click(`${card(30)} .pick`); await sleep(400);
ok("보던 캐릭터로 돌아오면 그대로", nexon.calls.length === called && await text("#panel-equipment h2") === "시험30" && await ev(`!document.querySelector("#panel-equipment").hidden`)); await click("#switcher");

// 폭마다
for (const [w, h] of [[1200, 800], [1040, 680], [768, 1024], [360, 740], [320, 640]]) {
    await size(w, h); await click('#worlds [data-world=""]'); await loaded();
    ok(`고르기 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`picker-${w}`);
    if (w === 1200 || w === 360) {
        await click(`${card(2)} [data-action=hide]`); ok(`숨겨도 밀리지 않음 ${w}`, await position() === 0, await position()); await click(`${card(2)} [data-action=hide]`);
        await ev(`document.querySelector('${card(35)}').scrollIntoView({ block: "center" })`); const at = await position();
        await click(`${card(35)} [data-action=hide]`); await sleep(100); ok(`아래에서 숨겨도 밀리지 않음 ${w}`, at > 0 && await position() === at, `${at} ${await position()}`); await click(`${card(35)} [data-action=hide]`);
        await click(`${card(35)} [data-action=main]`); await sleep(100); ok(`대표로 정해도 밀리지 않음 ${w}`, await position() === at, `${at} ${await position()}`); await click(`${card(30)} [data-action=main]`); await click('#worlds [data-world=""]');
    }
    if (w < 700) { const tiny = await smallTargets(); ok(`고르기 ${w} 누르는 곳 32px`, tiny === "", tiny); ok(`카드 두 칸 ${w}`, await ev(`getComputedStyle(document.querySelector(".cards")).gridTemplateColumns.split(" ").length >= 2`)); }
    for (const i of [1, 3, 4, 5]) {
        await click(`${card(i)} .pick`); await until(`!document.querySelector("#panel-overview").hidden`); await loaded(); await sleep(150);
        ok(`개요 ${w} #${i} 가로 스크롤 없음`, await noScroll()); ok(`개요 ${w} #${i} 글자를 가리지 않음`, await overlaps());
        if (w > 320) await shot(`overview-${i}-${w}`, w === 360);
        if (i === 1) { if (w < 700) { const tiny = await smallTargets(); ok(`개요 ${w} 누르는 곳 32px`, tiny === "", tiny); } await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); await loaded(); await sleep(150); ok(`장비 ${w} 가로 스크롤 없음`, await noScroll()); if (w > 320) await shot(`equipment-${w}`); }
        await click("#switcher");
    }
}
await size(1200, 800);
for (const w of [1500, 1300, 1100, 1000, 900, 820, 760, 720, 660, 560, 480, 420]) { await size(w, 800); await click(`${card(1)} .pick`); await until(`!document.querySelector("#panel-overview").hidden`); await loaded(); await sleep(100); ok(`배너 ${w}`, await overlaps() === true && await noScroll() === true); await click("#switcher"); }
await size(1200, 800);

// 터치 기기. 새로 열어 화면 밖 그림을 미리 받지 않는지도 본다.
await cdp("Emulation.setEmulatedMedia", { features: [{ name: "hover", value: "none" }, { name: "pointer", value: "coarse" }] }); await cdp("Emulation.setTouchEmulationEnabled", { enabled: true });
await size(360, 740); await ev(`localStorage.setItem("kept", localStorage.choices); localStorage.removeItem("choices")`); await cdp("Network.clearBrowserCache"); await cdp("Page.reload"); await until(`document.querySelectorAll(".shown .card").length === 45`); await loaded();
ok("터치 기기로 보임", await ev(`matchMedia("(hover: none)").matches`));
ok("터치에서는 숨기기가 늘 보임", await ev(`[...document.querySelectorAll(".hide")].every(x => getComputedStyle(x).opacity === "1")`));
ok("버튼과 월드 아이콘이 겹치지 않음", await ev(`[...document.querySelectorAll(".card")].every(x => { const [i, h, s] = [".world-icon", ".hide", ".star"].map(y => x.querySelector(y).getBoundingClientRect()); return i.right <= h.left && h.right <= s.left + 1; })`));
ok("화면 밖 그림은 받지 않음", await ev(`!document.querySelector('${card(44)} img.job').complete`)); await shot("picker-touch-360");
await ev(`localStorage.setItem("choices", localStorage.kept); localStorage.removeItem("kept")`); await cdp("Emulation.setEmulatedMedia", { features: [] }); await cdp("Emulation.setTouchEmulationEnabled", { enabled: false });
await size(1200, 800); await cdp("Page.reload"); await until(`${screen} === "character"`); await click("#switcher"); await click('#worlds [data-world=""]');

// 장비 탭
const gear = {
    slot: name => `[...document.querySelectorAll(".preset:not([hidden]) .slot")].find(x => x.ariaLabel.split(":")[0] === ${JSON.stringify(name)})`,
    pick: name => ev(`${gear.slot(name)}.click()`),
    preset: number => click(`.choice[data-preset="${number}"]`),
    detail: () => ev(`[...document.querySelectorAll(".detail")].filter(x => x.checkVisibility()).map(x => x.querySelector("h3").textContent).join("|")`),
    chosen: () => ev(`[...document.querySelectorAll(".slot[aria-checked=true]")].filter(x => x.checkVisibility()).map(x => x.ariaLabel.split(":")[0]).join("|")`),
    rows: () => ev(`[...document.querySelectorAll(".comparison:not([hidden]) li")].map(x => [...x.children].map(y => y.textContent).join(",")).join("|")`),
    empty: () => ev(`[...document.querySelectorAll(".comparison > p")].filter(x => x.checkVisibility()).map(x => x.textContent).join("|")`),
    open: async i => { await click(`${card(i)} .pick`); await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); },
};
await gear.open(1); const posts = ours.length, nexonCalls = nexon.calls.length;
ok("처음에는 적용 중인 프리셋의 무기", await gear.detail() === "시험용 무기 1" && await gear.chosen() === "무기" && await text(".choice[aria-pressed=true]") === "프리셋 1 적용 중");
ok("칸에 이름이 뜸", await ev(`${gear.slot("모자")}.title`) === "모자: 시험용 모자 1");
ok("비교 세 줄", await gear.rows() === "1 적용 중,시험용 무기 1,★8,유니크|2,시험용 무기 2,★13,레어|3,시험용 무기 3,★4,에픽" || await gear.rows());
await loaded(); ok("숨은 프리셋의 그림은 아직 받지 않음", await ev(`[...document.querySelectorAll(".preset[hidden] img")].length > 40 && [...document.querySelectorAll(".preset[hidden] img")].every(x => !x.complete)`));
await gear.pick("모자"); ok("칸을 누르면 상세가 바뀜", await gear.detail() === "시험용 모자 1" && await gear.chosen() === "모자");
ok("기간은 보는 곳의 시각", (await text(".detail:not([hidden]) .expiry")) === await ev(`(() => { const t = new Date("2030-01-02T23:59+09:00"), two = n => String(n).padStart(2, "0"); return \`${"${t.getFullYear()}년 ${t.getMonth() + 1}월 ${t.getDate()}일 ${two(t.getHours())}:${two(t.getMinutes())}까지"}\`; })()`), await text(".detail:not([hidden]) .expiry"));
await gear.preset(2); ok("프리셋을 바꿔도 자리가 남음", await gear.detail() === "시험용 모자 2" && await gear.chosen() === "모자" && await text(".preset:not([hidden]) .difference") === "프리셋 1과 다른 자리 25곳을 점으로 표시했습니다." || await text(".preset:not([hidden]) .difference"));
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
await gear.preset(3); await click("#refresh"); await until(`document.querySelector("#refresh").textContent.trim() === "새로고침"`); ok("새로 받으면 데스크톱처럼 처음부터", await gear.detail() === "시험용 무기 1");
await click("#switcher"); await gear.open(3);
ok("만료, 별 30개, 소울", await ev(`(() => { const d = document.querySelector(".detail:not([hidden])"); return d.querySelector(".expiry").textContent === "기간 만료" && d.querySelectorAll(".stars > .star").length === 6 && d.querySelectorAll(".options tbody tr").length === 17 && d.querySelector(".soul h4").textContent.startsWith("아주 긴"); })()`));
await gear.pick("모자"); ok("HTML 이름은 글자", await gear.detail() === HTML_NAME && await ev(`!document.querySelector("#panel-equipment b")`));
await gear.preset(2); ok("이름이 같아도 옵션이 다르면 다른 상세", await ev(`document.querySelector(".detail:not([hidden]) .options tbody tr").textContent`) === "STR+77" + "77" || await ev(`document.querySelector(".detail:not([hidden]) .options tbody tr").textContent`));
ok("달라진 자리만 점", await ev(`[...document.querySelectorAll(".preset:not([hidden]) .slot:has(.differs)")].map(x => x.ariaLabel.split(":")[0]).join()`) === "장갑,망토,새로 생긴 자리");
await gear.pick("망토"); ok("빈 자리", await gear.empty() === "망토 자리가 비어 있습니다." && await gear.detail() === "" && (await gear.rows()).includes("2,비어 있음,,"));
await loaded(); await shot("equipment-empty-1200");
await gear.pick("새로 생긴 자리"); ok("모르는 자리도 나옴", await gear.detail() === "모르는 자리의 장비"); await gear.preset(3);
ok("칸이 없는 자리를 고른 채 프리셋을 바꿈", await gear.empty() === "새로 생긴 자리 자리가 비어 있습니다." && await gear.chosen() === "" && await ev(`${gear.slot("반지4")}.tabIndex === 0`)); ok("같은 프리셋", await text(".preset:not([hidden]) .difference") === "프리셋 1과 같습니다.");
await click("#switcher"); await gear.open(4); ok("적용 중인 프리셋을 모르면 1번부터", await text(".choice[aria-pressed=true]") === "프리셋 1" && await gear.detail() === "시험용 무기 1"); await gear.preset(2); ok("그때는 늘 같은 문구", await text(".preset:not([hidden]) .difference") === "지금 적용 중인 장비입니다."); await click("#switcher");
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
await sleep(1200); nexon.calls.length = 0; await cdp("Page.reload"); await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`);
ok("목록, 기본 정보, 스탯을 띄우지 않고 부름", nexon.calls.map(call => call.path.split("/").pop()).sort().join() === "basic,list,stat" && nexon.calls[2].at - nexon.calls[1].at < 150, JSON.stringify(nexon.calls.map(({ at, path }) => [at - nexon.calls[0].at, path])));
ok("저장한 시각에 ocid 없음", await ev(`/^[\\[\\d,\\]]+$/.test(sessionStorage.sent) && sessionStorage.length === 2`));

// 본 캐릭터를 남겨 두기
const go = async (i, name = `시험${i}`) => { await click("#switcher"); await click('#worlds [data-world=""]'); await click(`${card(i)} .pick`); return until(`[...document.querySelectorAll(".page:not([hidden]) h2")].some(x => x.checkVisibility() && x.textContent === "${name}")`); };
const posted = () => ours.filter(request => request.method === "POST");
/** 넥슨과 우리 서버를 몇 번 불렀는지. */
const spent = async action => { const [calls, posts] = [nexon.calls.length, posted().length]; await action(); return `${nexon.calls.length - calls} ${posted().length - posts}`; };
const nextFrame = () => ev("new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve(true))))");
const placed = () => ev(`(() => { const banner = document.querySelector(".page:not([hidden]) .banner"); return banner.getAttribute("style") + banner.querySelector(".illustration").getAttribute("style"); })()`);
await go(15); await loaded(); await size(1200, 500); await ev(`document.querySelector("#panel-overview .scroll").scrollTop = 120`); await nextFrame();
await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); await gear.preset(2); await gear.pick("모자");
await ev(`document.querySelectorAll("#panel-equipment .scroll").forEach((x, i) => x.scrollTop = 60 + i)`); await nextFrame();
await go(16); await size(900, 500); let cost = await spent(async () => { await go(15); await nextFrame(); });
ok("돌아오면 아무것도 부르지 않고 보임", cost === "0 0", cost);
ok("보던 탭, 고른 장비, 스크롤", await ev(`document.querySelector("#tab-equipment").ariaSelected === "true" && [...document.querySelectorAll("#panel-equipment .scroll")].map(x => x.scrollTop).join() === "60,61"`) && await gear.detail() === "시험용 모자 2", await ev(`[...document.querySelectorAll("#panel-equipment .scroll")].map(x => x.scrollTop).join()`));
const returned = await placed(); await size(910, 500); await size(900, 500); await nextFrame(); ok("그사이 바뀐 폭에 배너를 맞춤", returned === await placed(), returned);
await click("#tab-overview"); ok("다른 탭의 스크롤도 남음", await ev(`document.querySelector("#panel-overview .scroll").scrollTop`) === 120); await size(1200, 800);
for (const i of [17, 18, 19, 20]) await go(i);
cost = await spent(() => go(15)); ok("마지막에 본 다섯 명은 남음", cost === "0 0", cost); cost = await spent(() => go(16)); ok("그보다 먼저 본 캐릭터는 다시 받음", cost === "2 1", cost); await go(20);
nexon.list = characters.filter((_, i) => i !== 16); await click("#sync"); await until(`!document.querySelector("#sync").disabled`); nexon.list = characters; await click("#sync"); await until(`!document.querySelector("#sync").disabled && document.querySelector('#worlds [data-world=""] .count').textContent === "44"`);
cost = await spent(() => go(16)); ok("목록에서 사라졌던 캐릭터는 다시 받음", cost === "2 1", cost); cost = await spent(() => go(20)); ok("나머지는 남음", cost === "0 0", cost);
// 15번은 앞서 본 캐릭터, 20번은 보고 있던 캐릭터다.
for (const i of [15, 20]) Object.assign(characters[i], { character_name: `새이름${i}`, character_level: 299 });
await click("#sync"); await until(`!document.querySelector("#sync").disabled`);
for (const i of [15, 20]) { cost = await spent(() => go(i, `새이름${i}`)); ok(`목록에서 달라진 ${i}번은 다시 받아 사이드바와 같음`, cost === "2 1" && await text("#switcher strong") === `새이름${i}` && await text("#panel-overview .experience strong") === "Lv. 299", cost); }
cost = await spent(() => go(16)); ok("달라지지 않은 캐릭터는 남음", cost === "0 0", cost);
for (const i of [15, 20]) Object.assign(characters[i], { character_name: `시험${i}`, character_level: 290 - i * 2 });
await click("#sync"); await until(`!document.querySelector("#sync").disabled`); await go(20);
nexon.list = characters.filter((_, i) => i !== 20); await click("#sync"); ok("보던 캐릭터가 사라지면 비우고 고르기로", await until(`${screen} === "picker" && !document.querySelector(".banner")`)); nexon.list = characters; await click("#sync"); await until(`!document.querySelector("#sync").disabled && document.querySelector('#worlds [data-world=""] .count').textContent === "44"`);
nexon.delays["SECRET-OCID-21"] = 600; await click(`${card(21)} .pick`); await sleep(200); await go(22); cost = await spent(() => go(21)); ok("받다 만 캐릭터는 새로 받음", cost === "2 1" && await ev(`document.querySelector("#notice").hidden`), cost); delete nexon.delays["SECRET-OCID-21"];
await size(360, 740); await go(17); await ev("scrollTo(0, 200)"); await nextFrame(); await go(18); ok("새로 연 화면은 맨 위", await ev("scrollY") === 0); await go(17); ok("휴대폰에서도 보던 자리", await ev("scrollY") === 200, await ev("scrollY")); await size(1200, 800);
await click("#forget-key"); await submit(KEY); await until(`${screen} === "character"`); cost = await spent(() => go(17)); ok("키를 지우면 남기지 않음", cost === "2 1", cost);

// 캐릭터 그림
nexon.looks.length = 0; await go(23); await until(`document.querySelector("#panel-overview .look").naturalWidth === 300`); await click("#switcher"); await loaded(); await sleep(200);
ok("그림은 배너와 카드가 한 번만 받음", nexon.looks.join() === "23" && await ev(`(() => { const look = document.querySelector('${card(23)} .look'); return !look.hidden && look.naturalWidth === 300; })()`), nexon.looks.join());
nexon.noImage = 24; await click(`${card(24)} .pick`); await until(`document.querySelector("#panel-overview .look")?.naturalWidth === 256`); await nextFrame(); ok("그림 없음 표시는 배너에 두지 않음", await ev(`document.querySelector("#panel-overview .look").hidden`)); await shot("no-image-1200");
await click("#switcher"); ok("카드는 직업 그림 그대로", await ev(`document.querySelector('${card(24)} .look').hidden && !document.querySelector('${card(24)} .job').hidden`)); nexon.noImage = undefined;

// 오래 떠나 있다 돌아오면 서버를 깨운다
await ev(`window.leaveFor = minutes => { const { now } = Date, turn = hidden => { Object.defineProperty(document, "hidden", { configurable: true, value: hidden }); document.dispatchEvent(new Event("visibilitychange")); }; turn(true); Date.now = () => now() + minutes * 60000; turn(false); Date.now = now; }`);
const woken = async minutes => { const posts = posted().length; await ev(`leaveFor(${minutes})`); await sleep(300); return posted().slice(posts).map(request => request.url.slice(BASE.length) + request.postData).join(); };
ok("잠깐이면 부르지 않음", await woken(4) === ""); ok("오래면 빈 목록 한 번", await woken(6) === '/fragments/characters{"account_list":[]}'); ok("깨워도 화면 그대로", await ev(`${screen} === "picker" && document.querySelectorAll(".shown .card").length === 25`));

// 첫 목록을 받지 못했을 때
for (const [mode, expected] of [["OPENAPI00010", "넥슨 점검 중입니다."], ["OPENAPI00007", "넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요."], ["500", "넥슨 서버 오류입니다(HTTP 500)."]]) {
    nexon.mode = mode; await cdp("Page.reload"); await sleep(100); ok(`첫 목록 ${mode}`, await until(`${screen} === "list-failed" && document.querySelector("#list-failed p").textContent === "${expected}" && document.querySelector("#library-error").textContent === ""`), await ev(screen));
}
await loaded(); await shot("list-failed-1200"); nexon.mode = "ok"; await click("#list-failed button"); ok("다시 받으면 열림", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`));
await click("#switcher"); await click('#worlds [data-world=""]'); await click(`${card(13)} .pick`);

// 오류와 다시 시도
await click("#switcher"); nexon.mode = "cut"; await click(`${card(14)} .pick`);
ok("끊기면 오프라인 안내", await until(`!document.querySelector("#page-offline").hidden && document.querySelector("#notice").textContent === "네트워크에 연결하지 못했습니다."`)); await loaded(); await shot("offline-1200");
nexon.mode = "ok"; await click("#page-offline button"); ok("다시 받기", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험14" && document.querySelector("#notice").hidden`));
for (const [mode, expected] of [["OPENAPI00007", "호출량"], ["OPENAPI00010", "점검"], ["500", "HTTP 500"]]) {
    nexon.mode = mode; await click("#refresh"); ok(`${mode} 에도 보던 것이 남음`, await until(`document.querySelector("#notice").textContent.includes("${expected}") && !document.querySelector("#panel-overview").hidden`));
}
await shot("notice-1200");
nexon.mode = "ok"; await click("#tab-equipment"); await until(`!document.querySelector("#panel-equipment").hidden`); await click("#tab-overview");
Object.assign(characters[14], { character_name: "새이름", character_level: 300 }); await click("#refresh"); await until(`document.querySelector("#panel-overview h2").textContent === "새이름"`);
ok("새 레벨이 사이드바, 카드, 장비 탭에도", await text("#switcher strong") === "새이름" && await text(".switcher-subtitle") === "스카니아 · Lv.300" && await text("#panel-equipment h2") === "새이름" && await text("#panel-equipment .experience strong") === "Lv. 300" && await text(`${card(14)} .card-text .number`) === "Lv. 300" && await ev(`document.querySelector(".shown .card").dataset.character`) === "14", await text("#switcher"));
Object.assign(characters[14], { character_name: "시험14", character_level: 262 }); await click("#refresh"); await until(`document.querySelector("#switcher strong").textContent === "시험14"`);
nexon.failing = "stat"; nexon.delays["SECRET-OCID-14"] = 300; await click("#refresh"); await click("#tab-equipment"); await until(`document.querySelector("#refresh").textContent.trim() === "새로고침"`);
ok("개요의 오류가 장비 위에 남지 않음", await ev(`document.querySelector("#notice").hidden && !document.querySelector("#panel-equipment").hidden`)); nexon.failing = undefined; delete nexon.delays["SECRET-OCID-14"]; await click("#tab-overview");
nexon.mode = "500"; await click("#sync"); ok("불러오기 오류는 아래에", await until(`document.querySelector("#library-error").textContent.includes("HTTP 500")`)); ok("보던 화면 그대로", await ev(`${screen} === "character"`));
nexon.mode = "ok"; nexon.list = characters.slice(0, 40); await click("#sync"); ok("다시 불러오기", await until(`document.querySelector('#worlds [data-world=""] .count').textContent === "39" && !document.querySelector("#sync").disabled`));
ok("보던 화면과 대표 유지", await ev(`${screen} === "character"`) && await text("#switcher strong") === "시험14"); nexon.list = characters;

// F5, 대표, 키
await cdp("Page.reload"); ok("F5 뒤 키가 남고 대표가 열림", await until(`document.querySelector("#panel-overview h2")?.textContent === "시험30"`));
await loaded(); console.log(`     대표를 여는 동안 레이아웃 밀림 ${await ev("window.shifts.toFixed(4)")}`);
nexon.mode = "OPENAPI00005"; await click("#refresh");
ok("거절된 키는 지우고 입력으로", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.includes("올바르지") && sessionStorage.length === 0 && !document.querySelector(".card")`)); await shot("key-rejected-1200");
nexon.mode = "ok"; await submit(KEY); await until(`${screen} === "character"`); await click("#forget-key");
ok("키 지우기는 대표를 남김", await ev(`sessionStorage.length === 0 && localStorage.length === 1 && document.querySelector("#tools").hidden && !document.querySelector(".banner")`));
nexon.list = []; await submit(KEY); ok("캐릭터가 없음", await until(`${screen} === "no-characters" && !document.querySelector("#worlds li")`)); await loaded(); await shot("empty-1200");
nexon.list = characters.slice(0, 5); await click("#no-characters button"); ok("한 월드면 전체 줄 없음", await until(`document.querySelectorAll("#worlds li:not([hidden])").length === 1`));
for (let i = 0; i < 5; i++) await click(`${card(i)} [data-action=hide]`);
ok("모두 숨기면 전체만", await rows() === "전체0*" && await text(".hidden-toggle") === "숨긴 캐릭터 5명 펼치기" && await ev(`document.querySelector("#switcher").hidden`), await rows());
await size(360, 740); await click(".hidden-toggle"); await click(`${card(1)} .pick`); await until(`!document.querySelector("#panel-overview").hidden`);
ok("숨긴 캐릭터를 열어도 돌아갈 길이 있음", await ev(`document.querySelector("#switcher").checkVisibility()`) && await text("#switcher strong") === "시험1"); await click("#switcher"); ok("고르기로 돌아옴", await ev(`${screen} === "picker" && document.querySelector("#switcher").hidden`));
await size(1200, 800); nexon.list = characters;

// 저장소가 깨졌거나 막힌 브라우저
for (const broken of ["{", "null", "[]", '{"world":1,"hidden":5,"main":{}}']) { await ev(`localStorage.setItem("choices", ${JSON.stringify(broken)})`); await cdp("Page.reload"); await sleep(200); ok(`깨진 저장 ${broken}`, await until(`document.querySelectorAll(".shown .card").length === 45`)); }
const { identifier } = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `Object.defineProperty(window, "localStorage", { get() { throw new DOMException("막힘", "SecurityError"); } });` });
await cdp("Page.reload"); ok("localStorage 가 막혀도 됨", await until(`document.querySelectorAll(".shown .card").length === 45`)); await click(`${card(2)} [data-action=main]`); ok("그동안은 대표가 바뀜", (await names(".shown")).startsWith("시험2|"));
await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier });
const blocked = await cdp("Page.addScriptToEvaluateOnNewDocument", { source: `for (const name of ["localStorage", "sessionStorage"]) Object.defineProperty(window, name, { get() { throw new DOMException("막힘", "SecurityError"); } });` });
await load(); await submit(KEY); ok("저장소가 모두 막히면 까닭을 알림", await until(`${screen} === "key-setup" && document.querySelector("#key-error").textContent.startsWith("브라우저가 저장을 막아")`)); await shot("key-blocked-1200");
await cdp("Page.removeScriptToEvaluateOnNewDocument", { identifier: blocked.identifier });
// 그림을 CORS 로 내주지 않을 때
nexon.cors = false; await cdp("Page.reload"); await until(`${screen} === "picker"`); await click(`${card(1)} .pick`);
ok("CORS 가 없어도 캐릭터가 섬", await until(`document.querySelector("#panel-overview .look")?.naturalWidth === 300 && !document.querySelector("#panel-overview .look").hidden`)); await loaded(); await shot("no-cors-1200"); nexon.cors = true;
const nexonProblems = problems.filter(problem => /CORS/.test(problem)); problems.splice(0, problems.length, ...problems.filter(problem => !/CORS/.test(problem)));
ok("CORS 말고 오류·CSP 위반 없음", problems.length === 0, [...new Set(problems)].slice(0, 6).join("\n")); console.log(`     CORS 알림 ${nexonProblems.length}건(위에서 일부러 막은 것)`);

// 스크립트가 꺼진 브라우저
await ev("sessionStorage.clear()"); await cdp("Emulation.setScriptExecutionDisabled", { value: true }); await cdp("Page.reload"); await sleep(700);
const count = ours.length; const { root } = await cdp("DOM.getDocument"); const { nodeId } = await cdp("DOM.querySelector", { nodeId: root.nodeId, selector: "#key" });
await cdp("DOM.focus", { nodeId }); await cdp("Input.insertText", { text: KEY }); await press("Enter", "Enter", 13, "\r"); await sleep(400);
ok("스크립트 없이 제출해도 요청 없음", ours.length === count); await cdp("Emulation.setScriptExecutionDisabled", { value: false });

const sent = JSON.stringify(ours); ok(`우리 서버로 간 ${ours.length}건에 키·ocid·계정 없음`, !sent.includes(KEY) && !sent.includes("SECRET"));
ok("본문까지 확인함", ours.some(request => request.postData?.includes("character_list")) && ours.some(request => request.postData?.includes('"basic"')));

console.log(failures ? `${checks}건 가운데 ${failures}건 실패` : `${checks}건 모두 통과`);
process.exit(failures ? 1 : 0);
