// 고르기 카드의 캐릭터 그림. 주소는 기본 정보에만 있어, 열어 보지 않은 캐릭터는 그것만 받는다(한 명에 한 건).
// 데스크톱은 화면을 열면 저절로 받지만(CharacterPickerModel.LoadImagesAsync), 웹은 버튼을 눌렀을 때만 받는다.
import { loadPlain } from "./banner.js";
import { fetchNexon, isRecent, isUsable } from "./nexon.js";

const STORED = "looks";
/** 다른 곳의 그림은 CSP 가 막는다. */
const IMAGES = "https://open.api.nexon.com/";

/** 받은 주소. 이름표로 찾고, 비어 있으면 받지 못한 것이라 다시 부르지 않는다. 새로고침해도 남게 키처럼 이 창에만 둔다. */
let known;
/** 캐릭터를 열기 전에 받은 기본 정보 { body, time }. 이름표로 찾는다. 열 때 다시 부르지 않게 이 창의 메모리에 둔다. */
const basics = new Map();
/** 받는 중이면 있다. 멈추면 아직 보내지 않은 것만 그만두고, 이미 보낸 것은 받아 둔다. */
let filling;
/** 앞의 받기. 멈춰도 보낸 것이 올 때까지 이어져, 다시 눌렀을 때 같은 것을 또 부르지 않게 기다린다. */
let last = Promise.resolve();
/** 키를 지우면 보낸 것까지 끊는다. */
let closing = new AbortController();

function addresses() {
    if (known) return known;
    try {
        known = { ...JSON.parse(sessionStorage.getItem(STORED)) };
    } catch {
        // 저장소가 막혔거나 값이 깨졌다.
        known = {};
    }
    return known;
}

/** 받은 기본 정보의 그림 주소를 적는다. 캐릭터를 열어 받은 것도 적어, 카드 때문에 다시 부르지 않는다. */
export const remember = ({ label }, { character_image: address }) => save(label, typeof address === "string" && address.startsWith(IMAGES) ? address : "");

/** 캐릭터를 열기 전에 받은 기본 정보를 둔다. */
export function keep(character, given) {
    basics.set(character.label, given);
    remember(character, JSON.parse(given.body));
}

/** 같은 캐릭터의 이름표가 from 에서 to 로 바뀌었을 때 그림의 주소를 옮긴다. */
export function move(from, to) {
    if (from in addresses() && !(to in addresses())) save(to, addresses()[from]);
}

/** 두었던 기본 정보. 새로고침하면 다시 부를 만큼 오래됐으면 없다. */
export const basicOf = ({ label }) => isRecent(basics.get(label)?.time) ? basics.get(label) : undefined;

function save(label, address) {
    addresses()[label] = address;
    try {
        sessionStorage.setItem(STORED, JSON.stringify(known));
    } catch {
        // 이 창을 새로고침하기 전까지만 남는다.
    }
}

/** 받던 것을 끊고 잊는다. 저장소는 키를 지울 때 함께 비운다. */
export function forget() {
    stop();
    closing.abort();
    closing = new AbortController();
    known = undefined;
    basics.clear();
}

export function stop() {
    filling?.abort();
    filling = undefined;
}

export const isFilling = () => filling !== undefined;

/**
 * 고르기 화면을 열거나 놓인 카드가 바뀌면 부른다. 이미 아는 그림을 보이고 버튼을 맞춘다. 넥슨은 부르지 않는다.
 * picker 에서는 지금 놓인 카드(placed), 이름과 레벨(setBasic), 그림(lookOf, setLook)만 쓴다.
 */
export function show(picker) {
    const { shown, hidden } = picker.placed();
    for (const character of [...shown, ...hidden]) reveal(picker, character);
    showLeft(picker);
}

/** 버튼에 그림을 모르는 카드의 수를 적는다. 받을 것이 없으면 숨기고, 초점이 있었으면 제목으로 옮긴다. */
function showLeft(picker) {
    const button = document.querySelector("#picker .fill-looks");
    if (!button) return;
    const left = missingOf(picker).length, hadFocus = document.activeElement === button;
    button.hidden = left === 0;
    button.textContent = isFilling() ? `멈추기 · ${left}명 남음` : `캐릭터 그림 채우기 · ${left}명`;
    if (hadFocus && button.hidden) document.querySelector("#picker h2").focus({ preventScroll: true });
}

/** 버튼을 눌렀을 때. 받는 중이면 멈춘다. */
export async function toggle(picker) {
    if (!isFilling()) return fill(picker);
    stop();
    return show(picker);
}

/** 놓인 카드 가운데 그림을 모르는 것을 하나씩 받는다. 숨긴 캐릭터는 받지 않는다. 나머지도 안 될 오류면 멈추고 던진다. */
export async function fill(picker) {
    stop();
    const mine = filling = new AbortController();
    showLeft(picker);
    last = last.then(() => receiveAll(picker, mine.signal, closing.signal));
    const failure = await last;
    // 그사이 멈췄거나 다시 눌렀다.
    if (filling !== mine) return;
    filling = undefined;
    showLeft(picker);
    if (failure) throw failure;
}

/** 오류를 던지지 않고 돌려준다. */
async function receiveAll(picker, stopping, signal) {
    try {
        for (let next; !stopping.aborted && (next = nextOf(picker));) {
            const basic = await receive(next, signal, stopping);
            signal.throwIfAborted();
            if (basic) {
                keep(next, basic);
                // 목록을 받은 지 오래면 이름과 레벨도 달라졌을 수 있다.
                picker.setBasic(next, JSON.parse(basic.body));
            } else remember(next, {});
            reveal(picker, next);
            showLeft(picker);
        }
    } catch (error) {
        return error;
    }
    return undefined;
}

/** 닉네임으로 다시 찾아야 하는 캐릭터(isUsable)는 열 때 받는다. */
const missingOf = picker => picker.placed().shown.filter(({ label, ocid }) => !(label in addresses()) && isUsable(ocid));

/** 다음에 받을 캐릭터. 화면에 보이는 카드가 먼저다. */
function nextOf(picker) {
    const missing = missingOf(picker);
    return missing.find(({ card }) => isInView(card)) ?? missing[0];
}

function isInView(card) {
    const { top, bottom } = card.getBoundingClientRect();
    return bottom > 0 && top < window.innerHeight;
}

/** 그 캐릭터의 기본 정보. 오래 접속하지 않은 캐릭터는 조회되지 않는다. 없는 것으로 치고, 직업 그림을 둔 채 다음 캐릭터로 넘어간다. */
async function receive({ ocid }, signal, stopping) {
    try {
        return await fetchNexon(`character/basic?${new URLSearchParams({ ocid })}`, signal, { stopping, isBackground: true });
    } catch (error) {
        if (error.isLimited || error.isUnknownId) return undefined;
        throw error;
    }
}

/** 그림을 다 받은 뒤에 직업 그림과 바꾼다. 받지 못하면 직업 그림을 두고, 다음에 화면을 열 때 다시 받아 본다. */
async function reveal(picker, character) {
    const address = addresses()[character.label];
    if (!address || picker.lookOf(character) === address) return;
    const { signal } = closing;
    const src = await loadPlain(address);
    // 그사이 키를 지웠거나, 캐릭터를 열어 더 새 그림을 받았을 수 있다.
    if (!src || signal.aborted || addresses()[character.label] !== address) return;
    if (src !== address) save(character.label, src);
    picker.setLook(character, src);
}
