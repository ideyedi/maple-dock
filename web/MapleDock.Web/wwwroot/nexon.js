// 방문자의 키와 넥슨 Open API 호출. 키는 이 파일 밖으로 나가지 않는다. 키가 없으면 우리 서버가 제 키로 대신 부른다.
import { labelOf } from "./choices.js";

const NEXON = "https://open.api.nexon.com/maplestory/v1/";
/** 키 없는 방문자의 호출을 대신하는 우리 서버의 길. 뒤에 붙는 경로와 쿼리는 넥슨의 것과 같고, 대신 부르는 것은 LookupAddress.cs 에 있다. */
const LOOKUP = "/nexon/";
/** 우리 서버가 기본 키로 받아 봉한 ocid 의 앞 글자. 그 뒤에 봉한 키의 이름이 온다(OcidSeal.cs). */
const SEALED = "sealed.";
const STORED_KEY = "api-key";
/** 넣고 아직 확인하지 않은 키라는 표시. 확인하기 전에 새로고침해도 남게 키와 함께 이 창에 둔다. */
const NEW_KEY = "new-key";
const STORED_SENT = "sent";
const STORED_CALLS = "calls";
// 개발 단계 키의 한도는 초당 5건이다. 가는 시간이 조금 달라도 1초에 여섯 건이 닿지 않게 150ms 를 더해 센다.
const LIMIT = 5;
const WINDOW = 1000 + 150;
const CALL_INTERVAL = WINDOW / LIMIT;
// 한동안 부르지 않았으면 여기까지는 띄우지 않고 보낸다. 처음 여는 데 드는 목록, 기본 정보, 스탯이다.
const BURST = 3;
// 초당 한도는 1초 단위로 풀린다.
const COOLDOWN = 1000;
// 호출량 초과로 거절된 뒤 몰아 보내지 않는 시간.
const CALM = 5000;
// 보낸 뒤 이만큼 기다린다. 데스크톱의 HttpTransport 와 같다.
const TIMEOUT = 15_000;
// 뒤에서 하는 호출을 다시 부르기 전에 기다리는 시간. 데스크톱의 RetryWaits 와 같다.
const RETRY_WAITS = [2000, 10_000];
// 개발 단계 키의 하루 한도에서 새로고침에 쓸 30건을 남긴다. 데스크톱의 CallLimiter 와 같다.
const BACKGROUND_PER_DAY = 1000 - 30;

const REJECTED_KEY = "OPENAPI00005";
const OVER_LIMIT = "OPENAPI00007";
const UNKNOWN_ID = "OPENAPI00003";
/** 부른 자료만 없는 오류. 다른 자료는 이어서 받을 수 있다. */
const LIMITED = ["OPENAPI00004", "OPENAPI00009"];
/** 우리 서버의 답 가운데 글이 내 API 키를 넣으라고 하는 것(Lookup.cs). */
const KEY_ADVISED = ["VISITOR_LIMIT", "SHARED_LIMIT", "LOOKUP_UNAVAILABLE", "LOOKUP_NOT_ALLOWED"];
const NEXON_ERRORS = {
    [UNKNOWN_ID]: "캐릭터를 찾지 못했습니다.",
    OPENAPI00004: "캐릭터를 찾지 못했습니다.",
    [REJECTED_KEY]: "API 키가 올바르지 않습니다. 키를 다시 복사해 붙여 넣어 주세요.",
    [OVER_LIMIT]: "넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요.",
    OPENAPI00009: "데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요.",
    OPENAPI00010: "넥슨 점검 중입니다.",
    OPENAPI00011: "넥슨 점검 중입니다.",
};
/** 최근에 보낸 시각(performance.now). 뒤가 가장 최근이다. */
let sent = readSent();
/** 오늘 부른 횟수 { date, counts: { 키의 이름표: 횟수 } }. 넥슨의 한도가 키마다라 따로 센다. */
let calls;
/** 지금 키와 그 이름표. */
let labeled = {};
/** 호출량 초과로 마지막에 거절된 시각. */
let refusedAt = -Infinity;
/** 차례를 기다리는 호출. 차례는 takeTurn 이 정한다. */
const waiting = [];
let timer;
/** 가린 창에서도 제때 알리는 타이머(alarm.js). 처음 기다릴 때 띄운다. */
let alarm;
let lastTicket = 0;

/** 화면에 그대로 보여도 되는 문구만 담는다. isLimited 는 그 자료만의 오류, isAbsent 는 그 가운데 자료가 없는 것, isDailyLimit 은 우리가 세어 멈춘 것, isTransient 는 곧 풀릴 수 있는 것, isUnknownId 는 넥슨이 모르는 캐릭터, isOutdated 는 새로고침해야 풀리는 것, isKeyAdvised 는 글이 내 API 키를 넣으라고 하는 것이다. */
export class Failure extends Error {
    constructor(message, { isOffline = false, isKeyRejected = false, isOverLimit = false, isLimited = false, isAbsent = false, isDailyLimit = false, isTransient = false, isUnknownId = false, isOutdated = false, isKeyAdvised = false } = {}) {
        super(message);
        this.isOffline = isOffline;
        this.isKeyRejected = isKeyRejected;
        this.isOverLimit = isOverLimit;
        this.isLimited = isLimited;
        this.isAbsent = isAbsent;
        this.isDailyLimit = isDailyLimit;
        this.isTransient = isTransient;
        this.isUnknownId = isUnknownId;
        this.isOutdated = isOutdated;
        this.isKeyAdvised = isKeyAdvised;
    }
}

export const unreadable = () => new Failure("응답을 해석하지 못했습니다.", { isLimited: true });

/** 창을 열어 둔 사이에 배포해, 이 창의 것과 서버의 것이 맞지 않는다. */
export const outdated = () => new Failure("새 버전이 나왔습니다. 페이지를 새로고침해 주세요.", { isOutdated: true });

/** 나중에 받는 모듈을 쓰지 못했다. 배포 앞뒤의 모듈이 섞이면 SyntaxError 다. */
export const notLoaded = error => error instanceof SyntaxError ? outdated() : new Failure("화면을 불러오지 못했습니다. 네트워크를 확인하고 새로고침해 주세요.");

/** 화면에 보일 문구. 원래 오류 내용은 보이지 않는다. */
export const messageOf = error => error instanceof Failure ? error.message : "처리하지 못했습니다.";

/** 저장소가 막혀 읽지 못하면 키가 없는 것이다. */
function readKey() {
    try {
        return sessionStorage.getItem(STORED_KEY);
    } catch {
        return null;
    }
}

export const hasKey = () => readKey() !== null;

/** 우리 서버에 기본 키가 있어 키 없이도 닉네임으로 볼 수 있는가. 서버가 첫 화면에 적어 둔다. */
export const canLookUp = () => "lookup" in document.body.dataset;

/** 지금 넥슨을 부르는 길. 내 키로 바로(own), 키 없이 우리 서버를 거쳐(lookup), 부를 수 없음(none). 키는 다른 창에서도 바뀌므로 부를 때마다 본다. */
export const callRoute = () => hasKey() ? "own" : canLookUp() ? "lookup" : "none";

/** 지금 부를 수 있는 ocid 인가. 봉한 것은 그것을 준 우리 서버만, 나머지는 넥슨만 안다. 방문자의 키로 받은 ocid 에는 그 키의 뒷부분이 들어 있을 수 있어 우리 서버로 보내지 않는다. */
export const isUsable = ocid => hasKey() ? !ocid.startsWith(SEALED) : ocid.startsWith(`${SEALED}${document.body.dataset.lookup}.`);

/** 받은 것을 다시 부르지 않고 두는 시간(분). 서버 데이터는 평균 15분 뒤에 반영돼 그 안에 다시 불러도 같은 값이 온다. 키가 없으면 우리 서버가 받은 것을 두는 시간(Lookup.cs)과 같다. */
export const updateMinutes = () => hasKey() ? 15 : 10;

/** 키 대신 저장하고 다른 창에 알리는 이름표. 키로 되돌릴 수 없다. 키가 없으면 이름표도 없다. */
export async function labelOfKey() {
    const key = readKey();
    if (labeled.key !== key) labeled = { key, label: key === null ? undefined : await labelOf(key) };
    return labeled.label;
}

/** 이 창에 둔 것만 지운다. 기억해 둔 키는 그대로다. */
export function dropKey() {
    labeled = {};
    try {
        sessionStorage.clear();
    } catch {
        // 막힌 저장소에는 둔 적이 없다.
    }
}

/** 이 창에 둔 것과 기억해 둔 키를 지운다. 기억해 둔 키는 다른 창에서 넣은 것일 수 있어 같을 때만 지운다. */
export function removeKey() {
    const key = readKey();
    dropKey();
    try {
        if (localStorage.getItem(STORED_KEY) === key) localStorage.removeItem(STORED_KEY);
    } catch {
        // 막힌 저장소에는 둔 적이 없다.
    }
}

/** 헤더에 실을 수 없는 키이거나 저장하지 못하면 Failure 를 던진다. 이 창에서만 쓰고, 다음에 여는 창도 쓰게 하는 것은 rememberKey 다. 돌려주는 것은 앞의 키로 되돌리는 함수다. */
export function saveKey(text) {
    const key = text.trim();
    if (!/^[\x21-\x7E]{1,512}$/.test(key)) throw new Failure("키 형식이 아닙니다. 공백이나 한글이 섞였는지 확인해 주세요.");
    try {
        const before = [STORED_KEY, NEW_KEY].map(name => [name, sessionStorage.getItem(name)]);
        sessionStorage.setItem(STORED_KEY, key);
        sessionStorage.setItem(NEW_KEY, "");
        return () => {
            for (const [name, value] of before) value === null ? sessionStorage.removeItem(name) : sessionStorage.setItem(name, value);
        };
    } catch {
        throw new Failure("브라우저가 저장을 막아 키를 둘 수 없습니다. 이 사이트의 쿠키와 사이트 데이터를 허용해 주세요.");
    }
}

/** 새로 넣은 키로 목록을 놓은 뒤에 기억해, 다음에 여는 창이 stored-key.js 에서 이어받게 한다. 먼저 기억하면 틀린 키가 다른 창에서 넣은 키를 덮는다. 이미 기억한 키는 다시 적지 않는다. 다시 적으면 창마다 다른 키를 쓸 때 불러오기를 누를 때마다 그 창의 키로 바뀐다. */
export function rememberKey() {
    try {
        if (sessionStorage.getItem(NEW_KEY) === null) return;
        localStorage.setItem(STORED_KEY, readKey());
        sessionStorage.removeItem(NEW_KEY);
    } catch {
        // 기억하지 못하면 이 창에서만 쓴다.
    }
}

/** performance.now 는 새로고침마다 0부터라 날짜로 바꿔 저장한다. */
function readSent() {
    try {
        const now = performance.now();
        const start = Date.now() - now;
        return JSON.parse(sessionStorage.getItem(STORED_SENT)).filter(Number.isFinite).map(time => Math.min(time - start, now));
    } catch {
        // 저장소가 막혔거나, 처음이거나, 값이 깨졌다.
        return [];
    }
}

/** 한국 날짜. 일정과 하루 한도는 한국 자정에 새로 시작한다. */
export const koreanDay = time => new Date(time.getTime() + 9 * 60 * 60 * 1000).toISOString().slice(0, 10);

/** 다른 창에서 부른 것까지 센다. 저장하지 못하면 이 창의 수가 더 크다. 다른 브라우저의 몫은 모른다. */
function callsToday() {
    const date = koreanDay(new Date());
    let saved;
    try {
        saved = JSON.parse(localStorage.getItem(STORED_CALLS));
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
    }
    const counts = {};
    for (const day of [saved, calls].filter(day => day?.date === date)) {
        // 이름표 없이 count 만 있는 옛 것은 지금 키의 것으로 본다.
        for (const [label, count] of Object.entries(day.counts ?? { [labeled.label]: day.count })) {
            if (Number.isInteger(count)) counts[label] = Math.max(counts[label] ?? 0, count);
        }
    }
    return { date, counts };
}

/** 지금 키로 이 브라우저에서 오늘 부른 수. 이름표를 만든(labelOfKey) 뒤에 맞다. */
export const usedToday = () => callsToday().counts[labeled.label] ?? 0;

/** 뒤에서 하는 호출을 오늘 더 할 수 있는 수. */
export const leftToday = () => Math.max(0, BACKGROUND_PER_DAY - usedToday());

/** days 일을 채우는 데 calls 건, 그 뒤에 이어 받는 것에 later 건이 들 때, 오늘의 몫을 넘으면 상태 뒤에 붙일 글. 넘지 않으면 빈 글자다. */
export function limitText(days, calls, later = 0) {
    const left = leftToday();
    if (calls + later <= left) return "";
    const reached = Math.min(days, Math.floor(days * left / calls));
    return reached > 0 ? ` · 오늘은 약 ${reached}일까지` : " · 오늘 몫은 다 썼습니다";
}

function markSent() {
    const now = performance.now();
    sent = [...sent, now].slice(-LIMIT);
    try {
        const start = Date.now() - now;
        sessionStorage.setItem(STORED_SENT, JSON.stringify(sent.map(time => Math.ceil(time + start))));
    } catch {
        // 새로고침한 뒤에만 쓰는 값이라 없어도 된다.
    }
    const { label } = labeled;
    if (!label) return;
    const { date, counts } = callsToday();
    calls = { date, counts: { ...counts, [label]: (counts[label] ?? 0) + 1 } };
    try {
        localStorage.setItem(STORED_CALLS, JSON.stringify(calls));
    } catch {
        // 이 창에서 부른 것만 센다.
    }
}

/** 다음 호출을 보내도 되는 시각. 띄우든 몰아 보내든 WINDOW 안에 LIMIT 건을 넘지 않는다. */
function nextCall() {
    const before = count => sent.at(-count) ?? -Infinity;
    const spaced = before(1) + CALL_INTERVAL;
    const early = performance.now() < refusedAt + CALM ? spaced : Math.min(spaced, before(BURST) + WINDOW);
    return Math.max(early, before(LIMIT) + WINDOW, refusedAt + COOLDOWN);
}

const abortedOf = ({ signals }) => signals.find(signal => signal?.aborted);

/** 기다리는 호출을 차례로 내보낸다. */
function sendWaiting() {
    clearTimeout(timer);
    // 앞에 선 것이 많아도 멈추기가 늦게 듣지 않게, 버려진 것은 차례가 오기 전에 끝낸다.
    for (const call of waiting.filter(abortedOf)) {
        waiting.splice(waiting.indexOf(call), 1);
        call.reject(abortedOf(call).reason);
    }
    while (waiting.length > 0) {
        const [{ isBackground, resolve, reject }] = waiting;
        const isSpent = isBackground && leftToday() === 0;
        const rest = nextCall() - performance.now();
        if (!isSpent && rest > 0) {
            wakeAfter(rest);
            return;
        }
        waiting.shift();
        if (isSpent) {
            reject(new Failure("새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다.", { isDailyLimit: true }));
        } else {
            markSent();
            resolve();
        }
    }
}

/** 창을 가리면 브라우저가 창의 타이머를 늦춰 Worker 의 것도 함께 건다. 둘 다 울려도 차례가 아니면 보내지 않는다. */
function wakeAfter(milliseconds) {
    timer = setTimeout(sendWaiting, milliseconds);
    try {
        if (!alarm) {
            alarm = new Worker(new URL("./alarm.js", import.meta.url));
            alarm.addEventListener("message", sendWaiting);
        }
        alarm.postMessage(milliseconds);
    } catch {
        // 창의 타이머로 기다린다.
    }
}

/** 보낼 차례가 되면 풀린다. 양보하는 것끼리, 나머지끼리는 번호표가 앞선 것이 먼저라, 다시 부르는 호출은 뒤에 부른 것보다 앞에 선다. */
const takeTurn = (ticket, signals, { isBackground, isYielding }) => new Promise((resolve, reject) => {
    const at = waiting.findIndex(other => other.isYielding === isYielding ? other.ticket > ticket : other.isYielding);
    waiting.splice(at < 0 ? waiting.length : at, 0, { ticket, signals, isBackground, isYielding, resolve, reject });
    sendWaiting();
});

/** 응답의 본문. 언제 받은 것인지도 쓰면 fetchNexon 을 부른다. */
export const callNexon = async (...call) => (await fetchNexon(...call)).body;

/**
 * 넥슨을 불러 본문과 받은 때 { body, time } 를 돌려준다. 우리 서버가 저장해 둔 것을 주었으면 서버가 넥슨에서 받은 때다.
 * 호출량 초과로 거절됐을 때만 한 번 다시 부른다. 하루 한도면 또 거절돼 그대로 알린다.
 * 뒤에서 많이 하는 호출(isBackground)은 잠깐의 오류에도 두 번까지 다시 부르고, 하루 횟수가 차면 멈춘다. 데스크톱의 OpenApiClient 와 같다.
 * 여럿을 한꺼번에 부르는 것은 isYielding 으로 그사이 연 다른 화면의 호출을 먼저 보낸다. 양보하는 것끼리는 부른 차례로 나가 서로를 끝없이 미루지 않는다.
 * signal 은 보낸 것까지 끊고, stopping 은 아직 보내지 않은 것만 그만둔다.
 * 키가 없어도 차례와 간격은 같다. 우리 서버의 키 하나를 모두가 함께 써서 천천히 부르는 편이 낫다.
 */
export async function fetchNexon(path, signal, { stopping, isBackground = false, isYielding = isBackground } = {}) {
    const ticket = ++lastTicket;
    const signals = [signal, stopping];
    // 하루 횟수를 어느 키로 셀지 안 뒤에 줄을 선다.
    await labelOfKey();
    const callInTurn = async () => {
        await takeTurn(ticket, signals, { isBackground, isYielding });
        return callOnce(path, signal);
    };
    // 앞에서 하는 호출은 callOnce 가 다음 차례를 미뤄 두었으므로 여기서 더 기다리지 않는다.
    for (const wait of isBackground ? RETRY_WAITS : [0]) {
        try {
            return await callInTurn();
        } catch (error) {
            if (!(isBackground ? error.isTransient : error.isOverLimit)) throw error;
        }
        if (wait > 0) await pause(wait, signals);
    }
    return callInTurn();
}

/** 그만두면 바로 끝난다. 끊긴 호출도 네트워크 오류로 와서, 이미 그만둔 것인지부터 본다. */
async function pause(milliseconds, signals) {
    const check = () => signals.forEach(signal => signal?.throwIfAborted());
    check();
    await new Promise(resolve => {
        setTimeout(resolve, milliseconds);
        for (const signal of signals) signal?.addEventListener("abort", resolve, { once: true });
    });
    check();
}

/** 받은 적이 없으면(undefined) 거짓이다. 앞선 시계로 받은 것이 시계를 바로잡은 뒤의 새로고침을 막지 않게 양쪽으로 잰다. */
export const isRecent = (time, now = Date.now()) => Math.abs(now - time) < updateMinutes() * 60_000;

/** 받아 둔 것 { time } 둘 가운데 앞의 것이 새것인가. 앞선 시계로 받아 시각이 앞날인 것은 더 오래된 것으로 친다. 없는 것은 새것이 아니다. */
export function isNewer(one, other, now = Date.now()) {
    if (!one || !other) return Boolean(one);
    const [isAhead, isOtherAhead] = [one, other].map(({ time }) => time > now);
    return isAhead === isOtherAhead ? one.time > other.time : isOtherAhead;
}

/** 화면에 적는 조회 시각. */
export const fetchedText = time => `${time.getMonth() + 1}월 ${time.getDate()}일 ${[time.getHours(), time.getMinutes()].map(number => String(number).padStart(2, "0")).join(":")} 조회`;

/**
 * 한꺼번에 부르고(보내는 때는 callNexon 이 정한다) 결과는 names 의 차례로 하나씩 take 에 넘긴다.
 * 그 자료만의 오류면 나머지를 마저 받는다. 계속해도 소용없는 오류면 아직 보내지 않은 것을 그만두고, 보낸 것까지만 받는다.
 * take 가 그런 오류를 내면 남은 결과는 넘기지 않지만, 보낸 것이 모두 올 때까지는 기다린다.
 * take 가 돌려준 것과 오류를 함께 돌려준다.
 */
export async function receiveEach(names, call, take = (name, result) => result) {
    const stopping = new AbortController();
    const received = {};
    let failure;
    const fail = error => {
        // 멈춘 뒤의 오류는 멈춰서 난 것이거나 같은 까닭이다.
        if (stopping.signal.aborted) return;
        if (error.isLimited) {
            failure ??= error;
        } else {
            failure = error;
            stopping.abort();
        }
    };
    // 차례가 오기 전에 난 오류도 바로 나머지를 멈춘다.
    const calls = names.map(name => call(name, stopping.signal).then(result => ({ result }), fail));
    for (const [index, name] of names.entries()) {
        const answer = await calls[index];
        if (!answer) continue;
        try {
            received[name] = await take(name, answer.result);
        } catch (error) {
            fail(error);
            if (error.isLimited) continue;
            await Promise.all(calls);
            break;
        }
    }
    return { received, failure };
}

/** 본문까지 받는다. timeout(ms) 안에 다 오지 않거나 signal 이 멈추면 끊고 오류를 던진다. */
export async function fetchText(address, options, timeout, signal) {
    // 17.4 전의 Safari 에는 AbortSignal.any 가 없어 둘을 손으로 잇는다.
    const cutting = new AbortController();
    const cut = () => cutting.abort();
    const timer = setTimeout(cut, timeout);
    signal?.addEventListener("abort", cut);
    if (signal?.aborted) cut();
    try {
        const response = await fetch(address, { ...options, signal: cutting.signal });
        return { response, body: await response.text() };
    } finally {
        clearTimeout(timer);
        signal?.removeEventListener("abort", cut);
    }
}

/** 어느 길로 부를지는 보내는 순간의 키로 정한다. 키가 있으면 우리 서버를 거치지 않고, 없으면 넥슨에 바로 가지 않는다. */
async function callOnce(path, signal) {
    const key = readKey(), isLookup = key === null, ocid = new URLSearchParams(path.split("?")[1]).get("ocid");
    // 줄 서 있는 사이에 키를 넣거나 지웠을 수 있다. 여는 쪽은 library.js 의 renew 로 미리 바꾼다.
    if (ocid !== null && !isUsable(ocid)) throw new Failure("캐릭터를 다시 찾아야 합니다. 캐릭터를 다시 열어 주세요.");
    let response, body;
    try {
        ({ response, body } = await fetchText((isLookup ? LOOKUP : NEXON) + path, {
            headers: isLookup ? {} : { "x-nxopen-api-key": key },
            // 주소가 같아도 키가 다르면 다른 계정의 응답이다.
            cache: "no-store",
            // 키가 든 헤더가 다른 주소로 따라가지 않게 한다.
            redirect: "error",
        }, TIMEOUT, signal));
    } catch {
        throw new Failure("네트워크에 연결하지 못했습니다.", { isOffline: true, isTransient: true });
    }
    const json = parse(body);
    if (response.ok) {
        // 원문을 그대로 이어 붙여 우리 서버로 보내므로, 깨진 것이 하나라도 들면 요청 전체가 깨진다.
        if (typeof json !== "object" || json === null || Array.isArray(json)) throw unreadable();
        // 오래 접속하지 않은 캐릭터는 모든 값이 null 로 온다. 지난 날의 것은 값이 없는 날로 남기므로 가리지 않는다.
        if (json.character_name === null && /^character\/basic\?(?!.*\bdate=)/.test(path)) throw new Failure("오래 접속하지 않아 넥슨에 정보가 없는 캐릭터입니다.", { isLimited: true });
        const age = isLookup ? Number(response.headers.get("age")) * 1000 : 0;
        return { body, time: new Date(Date.now() - age) };
    }

    const received = json?.error?.name;
    // 우리 서버가 대신 부르지 않은 까닭은 서버가 적은 글을 그대로 보인다. 바로 다시 불러도 같다.
    if (isLookup && received && !received.startsWith("OPENAPI")) throw new Failure(json.error.message, { isKeyAdvised: KEY_ADVISED.includes(received) });
    // 창을 열어 둔 사이에 기본 키를 뺐다. 새로 열면 키 화면이 나온다.
    if (isLookup && response.status === 404 && !received) throw outdated();
    // 아는 코드가 없는 429 도 호출량 초과다.
    const code = !NEXON_ERRORS[received] && response.status === 429 ? OVER_LIMIT : received;
    const isOverLimit = code === OVER_LIMIT;
    // 줄 서 있던 호출을 바로 이어 보내 봐야 또 거절된다. 차례를 기다리는 호출과 다시 부를 호출을 함께 미룬다.
    if (isOverLimit) refusedAt = performance.now();
    // 점검처럼 까닭을 아는 오류는 조금 기다려 풀리지 않는다.
    const isTransient = isOverLimit || response.status >= 500 && !NEXON_ERRORS[code];
    // 코드가 없으면 넥슨까지 가지 못하고 앞단(web/edge)이나 실행 환경이 막은 것이다.
    const isCrowded = isLookup && isOverLimit && !received;
    const message = isCrowded ? "요청이 몰려 받지 못했습니다. 1분 뒤에 다시 시도해 주세요." : NEXON_ERRORS[code] ?? `넥슨 서버 오류입니다(${code ?? `HTTP ${response.status}`}).`;
    throw new Failure(message, { isKeyRejected: code === REJECTED_KEY, isOverLimit, isLimited: LIMITED.includes(code), isAbsent: LIMITED.includes(code), isTransient, isUnknownId: code === UNKNOWN_ID });
}

function parse(body) {
    try {
        return JSON.parse(body);
    } catch {
        return undefined;
    }
}
