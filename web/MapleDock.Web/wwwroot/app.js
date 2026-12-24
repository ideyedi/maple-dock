const NEXON = "https://open.api.nexon.com/maplestory/v1/";
const STORED_KEY = "api-key";
// 개발 단계 키의 한도는 초당 5건이다. 가는 시간이 조금 달라도 1초에 여섯 건이 닿지 않게 150ms 를 더해 나눈다.
const CALL_INTERVAL = (1000 + 150) / 5;

const REJECTED_KEY = "OPENAPI00005";
const NEXON_ERRORS = {
    OPENAPI00003: "캐릭터를 찾지 못했습니다.",
    OPENAPI00004: "캐릭터를 찾지 못했습니다.",
    [REJECTED_KEY]: "API 키가 올바르지 않습니다. 키를 다시 복사해 붙여 넣어 주세요.",
    OPENAPI00007: "넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요.",
    OPENAPI00009: "데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요.",
    OPENAPI00010: "넥슨 점검 중입니다.",
    OPENAPI00011: "넥슨 점검 중입니다.",
};

/** 화면에 그대로 보여도 되는 문구만 담는다. */
class Failure extends Error {
    constructor(message, code) {
        super(message);
        this.code = code;
    }
}

const element = id => document.getElementById(id);
const setup = element("key-setup");
const actions = element("account-actions");
const input = element("key");
const keyError = element("key-error");
const list = element("characters");
const view = element("character");
const status = element("status");

let ocids = [];
let current;
let nextCall = 0;

/** 붙여 넣을 때 딸려 온 앞뒤 공백은 버린다. 비었거나, 너무 길거나, 헤더에 실을 수 없는 문자가 있으면 null. */
function parseKey(text) {
    const trimmed = text.trim();
    return /^[\x21-\x7E]{1,512}$/.test(trimmed) ? trimmed : null;
}

async function callNexon(path, signal) {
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
        throw new Failure("넥슨에 연결하지 못했습니다. 네트워크를 확인해 주세요.");
    }
    if (response.ok) return body;

    const code = errorCode(body);
    throw new Failure(NEXON_ERRORS[code] ?? (response.status === 429 ? NEXON_ERRORS.OPENAPI00007 : `넥슨 서버 오류입니다(HTTP ${response.status}).`), code);
}

function errorCode(body) {
    try {
        return JSON.parse(body).error.name;
    } catch {
        return undefined;
    }
}

async function render(fragment, json, signal) {
    let response, html;
    try {
        response = await fetch(`/fragments/${fragment}`, { method: "POST", headers: { "Content-Type": "application/json" }, body: json, signal });
        html = await response.text();
    } catch {
        throw new Failure("서버에 연결하지 못했습니다. 네트워크를 확인해 주세요.");
    }
    if (response.ok) return html;
    throw new Failure(response.status < 500 ? "응답을 해석하지 못했습니다." : "화면을 그리지 못했습니다. 잠시 뒤 다시 시도해 주세요.");
}

/** 새로 부르면 앞의 것을 버린다. 늦게 온 응답이 나중에 고른 것을 덮지 않는다. */
async function load(target, work) {
    current?.abort();
    const mine = current = new AbortController();
    target.replaceChildren();
    status.className = "secondary";
    status.textContent = "불러오는 중입니다.";
    try {
        const html = await work(mine.signal);
        if (current !== mine) return;
        target.innerHTML = html;
        status.textContent = "";
        target.querySelector("[tabindex]")?.focus();
    } catch (error) {
        if (current !== mine) return;
        // 셋 가운데 하나가 실패하면 차례를 기다리던 나머지도 보내지 않는다.
        mine.abort();
        if (error.code === REJECTED_KEY) {
            forgetKey(error.message);
            return;
        }
        status.className = "error";
        status.textContent = error instanceof Failure ? error.message : "처리하지 못했습니다.";
    }
}

function loadCharacters() {
    setup.hidden = true;
    actions.hidden = false;
    view.replaceChildren();
    return load(list, async signal => {
        const response = await callNexon("character/list", signal);
        const found = [];
        let numbered;
        try {
            // ocid 에는 키의 뒷부분이 들어 있을 수 있다. 서버에는 번호로 바꿔 보내고 원래 값은 여기에만 둔다. 화면에 쓰지 않는 계정 식별자는 뺀다.
            numbered = JSON.stringify(JSON.parse(response), (name, value) =>
                name === "account_id" ? undefined : name === "ocid" && value ? String(found.push(value) - 1) : value);
        } catch {
            throw new Failure("응답을 해석하지 못했습니다.");
        }
        const html = await render("characters", numbered, signal);
        ocids = found;
        return html;
    });
}

function loadCharacter(button) {
    list.querySelector("[aria-current]")?.removeAttribute("aria-current");
    button.setAttribute("aria-current", "true");
    return load(view, async signal => {
        const query = new URLSearchParams({ ocid: ocids[button.dataset.character] });
        const [basic, stat, gear] = await Promise.all(
            ["basic", "stat", "item-equipment"].map(name => callNexon(`character/${name}?${query}`, signal)));
        return render("character", `{"basic":${basic},"stat":${stat},"itemEquipment":${gear}}`, signal);
    });
}

function forgetKey(reason = "") {
    current?.abort();
    current = undefined;
    sessionStorage.removeItem(STORED_KEY);
    ocids = [];
    list.replaceChildren();
    view.replaceChildren();
    status.textContent = "";
    actions.hidden = true;
    setup.hidden = false;
    keyError.textContent = reason;
    input.focus();
}

element("key-form").addEventListener("submit", event => {
    event.preventDefault();
    const key = parseKey(input.value);
    if (!key) {
        keyError.textContent = "키 형식이 아닙니다. 공백이나 한글이 섞였는지 확인해 주세요.";
        return;
    }
    sessionStorage.setItem(STORED_KEY, key);
    input.value = "";
    keyError.textContent = "";
    loadCharacters();
});
element("reload").addEventListener("click", loadCharacters);
element("forget-key").addEventListener("click", () => forgetKey());
list.addEventListener("click", event => {
    const button = event.target.closest("[data-character]");
    if (button) loadCharacter(button);
});

if (sessionStorage.getItem(STORED_KEY)) loadCharacters();
