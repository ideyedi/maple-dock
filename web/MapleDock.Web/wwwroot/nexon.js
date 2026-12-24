// 방문자의 키와 넥슨 Open API 호출. 키는 이 파일 밖으로 나가지 않는다.

const NEXON = "https://open.api.nexon.com/maplestory/v1/";
const STORED_KEY = "api-key";
// 개발 단계 키의 한도는 초당 5건이다. 가는 시간이 조금 달라도 1초에 여섯 건이 닿지 않게 150ms 를 더해 나눈다.
const CALL_INTERVAL = (1000 + 150) / 5;
// 초당 한도는 1초 단위로 풀린다.
const COOLDOWN = 1000;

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

let nextCall = 0;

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

export const removeKey = () => sessionStorage.removeItem(STORED_KEY);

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

/** 호출량 초과로 거절됐을 때만 한 번 다시 부른다. 하루 한도면 또 거절돼 그대로 알린다. 데스크톱의 OpenApiClient 와 같은 규칙이다. */
export async function callNexon(path, signal) {
    try {
        return await callOnce(path, signal);
    } catch (error) {
        if (!error.isOverLimit) throw error;
    }
    return callOnce(path, signal);
}

async function callOnce(path, signal) {
    // 차례를 미리 잡지 않는다. 기다리다 버려진 호출이 다음 호출을 늦추지 않는다.
    while (performance.now() < nextCall) {
        await new Promise(resolve => setTimeout(resolve, nextCall - performance.now()));
        signal.throwIfAborted();
    }
    nextCall = performance.now() + CALL_INTERVAL;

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

    const sent = errorCode(body);
    // 아는 코드가 없는 429 도 호출량 초과다.
    const code = !NEXON_ERRORS[sent] && response.status === 429 ? OVER_LIMIT : sent;
    const isOverLimit = code === OVER_LIMIT;
    // 줄 서 있던 호출을 바로 이어 보내 봐야 또 거절된다. 차례를 기다리는 호출과 다시 부를 호출을 함께 미룬다.
    if (isOverLimit) nextCall = Math.max(nextCall, performance.now() + COOLDOWN);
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
