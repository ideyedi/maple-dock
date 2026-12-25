// 고르기 카드의 캐릭터 그림. 주소는 기본 정보에만 있어, 열어 보지 않은 캐릭터는 그것만 뒤에서 받는다(한 명에 한 건).
// 규칙은 데스크톱의 CharacterPickerModel.LoadImagesAsync 와 같다.
import { loadPlain } from "./banner.js";
import { callNexon, koreanDay } from "./nexon.js";

const STORED = "looks";
/** 다른 곳의 그림은 CSP 가 막는다. */
const IMAGES = "https://open.api.nexon.com/";

/**
 * 오늘 받은 주소 { date, addresses }. 이름표로 찾고, 비어 있으면 받지 못한 것이라 다시 부르지 않는다.
 * 새로고침해도 다시 받지 않게 키처럼 이 창에만 둔다. 옷을 갈아입을 수 있어 날이 바뀌면 새로 받는다.
 */
let known;
/** 받는 중이면 있다. 화면을 떠나면 아직 보내지 않은 것만 그만두고, 이미 보낸 것은 받아 둔다. */
let filling;
/** 앞의 받기. 그만두어도 보낸 것이 올 때까지 이어져, 다시 열었을 때 같은 것을 또 부르지 않게 기다린다. */
let last = Promise.resolve();
/** 키를 지우면 보낸 것까지 끊는다. */
let closing = new AbortController();

function addressesOfToday() {
    const date = koreanDay(new Date());
    if (known?.date !== date) known = { date, addresses: readAddresses(date) };
    return known.addresses;
}

function readAddresses(today) {
    try {
        const { date, addresses } = JSON.parse(sessionStorage.getItem(STORED));
        if (date === today) return { ...addresses };
    } catch {
        // 저장소가 막혔거나, 처음이거나, 값이 깨졌다.
    }
    return {};
}

/** 받은 주소를 적는다. 캐릭터를 열어 본 것도 적어, 카드 때문에 다시 부르지 않는다. */
export function remember({ label }, address) {
    addressesOfToday()[label] = address;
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
}

export function stop() {
    filling?.abort();
    filling = undefined;
}

/**
 * 고르기 화면을 열거나 놓인 카드가 바뀌면 부른다. 아는 그림을 보이고, 모르는 것은 하나씩 받는다.
 * picker 에서는 지금 놓인 카드(placed), 카드에 보이는 그림(lookOf), 그림을 바꾸는 것(setLook)만 쓴다.
 */
export function start(picker) {
    const { shown, hidden } = picker.placed();
    for (const character of [...shown, ...hidden]) reveal(picker, character);
    if (filling) return;
    const mine = filling = new AbortController();
    last = last.then(() => fill(picker, mine));
}

async function fill(picker, mine) {
    const { signal } = closing;
    try {
        mine.signal.throwIfAborted();
        for (let next; next = nextOf(picker);) {
            const address = await addressOf(next, signal, mine.signal);
            if (signal.aborted) return;
            remember(next, address);
            reveal(picker, next);
        }
    } catch {
        // 화면을 떠났거나 호출량을 넘었다. 사용자가 부른 일이 아니라 알리지 않고, 다음에 열 때 남은 것부터 받는다.
    } finally {
        if (filling === mine) filling = undefined;
    }
}

/** 다음에 받을 캐릭터. 화면에 보이는 카드가 먼저다. 숨긴 캐릭터는 받지 않는다. */
function nextOf(picker) {
    const addresses = addressesOfToday();
    const missing = picker.placed().shown.filter(({ label }) => !(label in addresses));
    return missing.find(({ card }) => isInView(card)) ?? missing[0];
}

function isInView(card) {
    const { top, bottom } = card.getBoundingClientRect();
    return bottom > 0 && top < window.innerHeight;
}

/** 그림이 없으면 빈 글자. 오래 접속하지 않은 캐릭터는 조회되지 않는다. 직업 그림을 그대로 두고 다음 캐릭터로 넘어간다. */
async function addressOf({ ocid }, signal, stopping) {
    try {
        const { character_image: address } = JSON.parse(await callNexon(`character/basic?${new URLSearchParams({ ocid })}`, signal, { stopping, isBackground: true }));
        return typeof address === "string" && address.startsWith(IMAGES) ? address : "";
    } catch (error) {
        if (error.isLimited || error.isUnknownId) return "";
        throw error;
    }
}

/** 그림을 다 받은 뒤에 직업 그림과 바꾼다. 받지 못하면 직업 그림을 두고, 다음에 화면을 열 때 다시 받아 본다. */
async function reveal(picker, character) {
    const address = addressesOfToday()[character.label];
    if (!address || picker.lookOf(character) === address) return;
    const { signal } = closing;
    const src = await loadPlain(address);
    if (!src || signal.aborted) return;
    // 그사이 캐릭터를 열어 더 새 그림을 받았을 수 있다.
    if (addressesOfToday()[character.label] !== address) return;
    if (src !== address) remember(character, src);
    picker.setLook(character, { crossOrigin: null, src });
}
