// 방문자의 키와 넥슨 Open API 호출. 키는 이 파일 밖으로 나가지 않는다.

const NEXON = "https://open.api.nexon.com/maplestory/v1/";
const STORED_KEY = "api-key";
const STORED_SENT = "sent";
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

const REJECTED_KEY = "OPENAPI00005";
const OVER_LIMIT = "OPENAPI00007";
const NEXON_ERRORS = {
    OPENAPI00003: "캐릭터를 찾지 못했습니다.",
    OPENAPI00004: "캐릭터를 찾지 못했습니다.",
    [REJECTED_KEY]: "API 키가 올바르지 않습니다. 키를 다시 복사해 붙여 넣어 주세요.",
    [OVER_LIMIT]: "넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요.",
    OPENAPI00009: "데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요.",
    OPENAPI00010: "넥슨 점검 중입니다.",
    OPENAPI00011: "넥슨 점검 중입니다.",
};

/** 최근에 보낸 시각(performance.now). 뒤가 가장 최근이다. */
let sent = readSent();
/** 호출량 초과로 마지막에 거절된 시각. */
let refusedAt = -Infinity;
/** 차례를 기다리는 호출. 먼저 부른 것이 앞이다. */
const waiting = [];
let timer;
let lastTicket = 0;

/** 화면에 그대로 보여도 되는 문구만 담는다. */
export class Failure extends Error {
    constructor(message, { isOffline = false, isKeyRejected = false, isOverLimit = false } = {}) {
        super(message);
        this.isOffline = isOffline;
        this.isKeyRejected = isKeyRejected;
        this.isOverLimit = isOverLimit;
    }
}

/** 화면에 보일 문구. 원래 오류 내용은 보이지 않는다. */
export const messageOf = error => error instanceof Failure ? error.message : "처리하지 못했습니다.";

/** 저장소가 막혀 읽지 못하면 키가 없는 것이다. */
export function hasKey() {
    try {
        return sessionStorage.getItem(STORED_KEY) !== null;
    } catch {
        return false;
    }
}

export function removeKey() {
    sessionStorage.removeItem(STORED_KEY);
    sessionStorage.removeItem(STORED_SENT);
}

/** 붙여 넣을 때 딸려 온 앞뒤 공백은 버린다. 비었거나, 너무 길거나, 헤더에 실을 수 없는 문자가 있으면 저장하지 않는다. 저장하지 못하면 Failure 를 던진다. */
export function saveKey(text) {
    const key = text.trim();
    if (!/^[\x21-\x7E]{1,512}$/.test(key)) throw new Failure("키 형식이 아닙니다. 공백이나 한글이 섞였는지 확인해 주세요.");
    try {
        sessionStorage.setItem(STORED_KEY, key);
    } catch {
        throw new Failure("브라우저가 저장을 막아 키를 둘 수 없습니다. 이 사이트의 쿠키와 사이트 데이터를 허용해 주세요.");
    }
}

/** 새로고침하면 메모리의 시각이 사라져 이 창의 저장소에도 둔다. performance.now 는 새로고침마다 0부터라 날짜로 바꿔 적는다. */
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

function markSent() {
    const now = performance.now();
    sent = [...sent, now].slice(-LIMIT);
    try {
        const start = Date.now() - now;
        sessionStorage.setItem(STORED_SENT, JSON.stringify(sent.map(time => Math.ceil(time + start))));
    } catch {
        // 새로고침한 뒤에만 쓰는 값이라 없어도 된다.
    }
}

/** 다음 호출을 보내도 되는 시각. 띄우든 몰아 보내든 WINDOW 안에 LIMIT 건을 넘지 않는다. */
function nextCall() {
    const before = count => sent.at(-count) ?? -Infinity;
    const spaced = before(1) + CALL_INTERVAL;
    const early = performance.now() < refusedAt + CALM ? spaced : Math.min(spaced, before(BURST) + WINDOW);
    return Math.max(early, before(LIMIT) + WINDOW, refusedAt + COOLDOWN);
}

/** 기다리는 호출을 차례로 내보낸다. 기다리다 버려진 호출은 자리를 쓰지 않아 다음 호출을 늦추지 않는다. */
function sendWaiting() {
    clearTimeout(timer);
    while (waiting.length > 0) {
        const [{ signals, resolve, reject }] = waiting;
        const aborted = signals.find(signal => signal?.aborted);
        const rest = nextCall() - performance.now();
        if (!aborted && rest > 0) {
            timer = setTimeout(sendWaiting, rest);
            return;
        }
        waiting.shift();
        if (aborted) {
            reject(aborted.reason);
        } else {
            markSent();
            resolve();
        }
    }
}

/** 보낼 차례가 되면 풀린다. 번호표가 앞선 것이 먼저라, 다시 부르는 호출은 뒤에 부른 것보다 앞에 선다. */
const takeTurn = (ticket, signals) => new Promise((resolve, reject) => {
    const at = waiting.findIndex(other => other.ticket > ticket);
    waiting.splice(at < 0 ? waiting.length : at, 0, { ticket, signals, resolve, reject });
    sendWaiting();
});

/**
 * 호출량 초과로 거절됐을 때만 한 번 다시 부른다. 하루 한도면 또 거절돼 그대로 알린다. 데스크톱의 OpenApiClient 와 같은 규칙이다.
 * signal 은 보낸 것까지 끊고, stopping 은 아직 보내지 않은 것만 그만둔다.
 */
export async function callNexon(path, signal, { stopping } = {}) {
    const ticket = ++lastTicket;
    const callInTurn = async () => {
        await takeTurn(ticket, [signal, stopping]);
        return callOnce(path, signal);
    };
    try {
        return await callInTurn();
    } catch (error) {
        if (!error.isOverLimit) throw error;
    }
    return callInTurn();
}

async function callOnce(path, signal) {
    let response, body;
    try {
        response = await fetch(NEXON + path, {
            headers: { "x-nxopen-api-key": sessionStorage.getItem(STORED_KEY) },
            // 주소가 같아도 키가 다르면 다른 계정의 응답이다.
            cache: "no-store",
            // 키가 든 헤더가 다른 주소로 따라가지 않게 한다.
            redirect: "error",
            signal,
        });
        body = await response.text();
    } catch {
        throw new Failure("네트워크에 연결하지 못했습니다.", { isOffline: true });
    }
    if (response.ok) return body;

    const received = errorCode(body);
    // 아는 코드가 없는 429 도 호출량 초과다.
    const code = !NEXON_ERRORS[received] && response.status === 429 ? OVER_LIMIT : received;
    const isOverLimit = code === OVER_LIMIT;
    // 줄 서 있던 호출을 바로 이어 보내 봐야 또 거절된다. 차례를 기다리는 호출과 다시 부를 호출을 함께 미룬다.
    if (isOverLimit) refusedAt = performance.now();
    const message = NEXON_ERRORS[code] ?? `넥슨 서버 오류입니다(${code ?? `HTTP ${response.status}`}).`;
    throw new Failure(message, { isKeyRejected: code === REJECTED_KEY, isOverLimit });
}

function errorCode(body) {
    try {
        return JSON.parse(body).error.name;
    } catch {
        return undefined;
    }
}
